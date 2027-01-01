using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

// Tokaido Line Kyoto-Kobe driving simulation (Unity, Android).
// v1.2: real station-coordinate centreline, uniform 1/4 scale for the
// whole world (design metres = real metres, world root scaled 0.25),
// gauge-based clearances, and audible motor / brake-release sound with
// a menu sound test. Services: local / rapid / special rapid / freight
// / Miyara depot in & out / Torikai freight terminal in & out.
public sealed class TokaidoGame : MonoBehaviour
{
    private enum Service
    {
        Local, Rapid, SpecialRapid, Freight, DepotIn, DepotOut,
        TorikaiIn, TorikaiOut,
        LoopLocal, YamatojiRapid, KishujiRapid, KansaiAirportRapid,
        ChokutsuRapid
    }
    private enum TrackChoice { Inner, Outer, Freight }
    private enum Phase { Menu, Driving, Paused, Complete }

    private static Color C(float r, float g, float b)
    {
        return TokaidoRoute.C(r, g, b);
    }

    private static readonly string[] ServiceNames =
        { "普通", "快速", "新快速", "貨物列車", "宮原入庫", "宮原出庫",
          "鳥飼へ（大阪貨物ターミナル）", "鳥飼→吹田貨物ターミナル" };
    private static readonly string[] LoopServiceNames =
        { "普通（環状）", "大和路快速", "紀州路快速", "関空快速",
          "直通快速" };
    private static readonly string[] LineNames =
        { "東海道線 京都〜神戸", "大阪環状線" };
    private static readonly string[] ShakeNames =
        { "弱（おすすめ）", "標準", "強" };
    private static readonly float[] ShakeScales = { 0.35f, 0.8f, 1.6f };

    private string[] CurrentServiceNames
    {
        get
        {
            return TokaidoRoute.IsLoop ? LoopServiceNames : ServiceNames;
        }
    }

    private Service ServiceForIndex(int index)
    {
        if (TokaidoRoute.IsLoop)
            return (Service)((int)Service.LoopLocal + index);
        return (Service)index;
    }

    private string CurrentServiceName
    {
        get { return CurrentServiceNames[serviceIndex]; }
    }
    private static readonly string[] TrackNames =
        { "内側線", "外側線", "貨物線" };
    private static readonly string[] QualityNames =
        { "軽い（影なし）", "標準（影あり）", "きれい（影・遠景）" };
    private static readonly string[] TimeNames = { "昼", "夕方", "夜" };
    private static readonly string[] ViewNames =
        { "運転台", "客室", "外部", "前面展望" };
    private static readonly float[] TimeScales = { 1f, 2f, 4f, 8f };
    private static readonly float[] VolumeLevels =
        { 0f, 0.2f, 0.4f, 0.6f, 0.8f, 1f };

    // Menu selections
    private int serviceIndex = 2;       // special rapid
    private int trackIndex = 1;         // outer
    private int originIndex = 0;        // Kyoto
    private int destinationIndex = 32;  // Kobe
    private int direction = 1;
    private int qualityIndex = 2; // Snapdragon 8s Gen 4: high default
    private int timeIndex = 0;
    private int timeScaleIndex = 0;     // 1x default: displayed speed
    // must feel like the displayed speed (v1.4 user feedback: at the
    // old 4x default the scenery passed at 4x the speedometer value)
    private int volumeIndex = 4;        // 80%
    private int lineIndex = 0;          // 0 Tokaido, 1 Osaka Loop
    private int shakeIndex = 0;         // weak by default (v1.5)
    private int loopDirectionIndex = 0; // 0 inner circle, 1 outer

    private float TimeScale { get { return TimeScales[timeScaleIndex]; } }
    private float MasterVolume { get { return VolumeLevels[volumeIndex]; } }

    private Phase phase = Phase.Menu;
    private Transform worldRoot;
    private TokaidoWorld world;
    private Camera cam;
    private Light sun;
    private Transform cabRoot;
    private List<Transform> playerCars;
    private int playerKind = 0;
    private int vehicleIndex = 0;
    private Transform interiorRoot;
    private readonly List<Transform> interiorDoors = new List<Transform>();
    private readonly List<float> interiorDoorBaseZ = new List<float>();
    private float doorAnim;
    private Transform speedNeedle;
    private Transform wiper;
    private float resolutionScale = 1f;
    private float resolutionTimer;

    // Driving state. frontS is design metres along the route (or along
    // the Torikai branch for the Torikai scenarios).
    private Service service;
    private TrackChoice track;
    private float frontS;
    private float speedKmh;
    private int powerNotch;
    private int brakeNotch = 4;
    private bool emergency;
    private bool doorsOpen;
    private float dwellTimer;
    private int viewIndex;
    private int score;
    private int stopsDone;
    private float elapsed;      // simulation seconds
    private float realElapsed;  // wall-clock seconds
    private float atsOverTimer;
    private float jointDistance;
    private string message = "";
    private float messageTimer;
    private float hudTimer;
    private float fpsEma = 60f;
    private Vector3 camPosSmooth;
    private bool camSmoothInit;

    private sealed class Target
    {
        public float S;
        public string Label;
        public bool Final;
        public bool PassengerStop;
    }
    private readonly List<Target> targets = new List<Target>();
    private int targetCursor;
    private bool stopEvaluated;
    private bool reverseMode;
    private float stoppedTimer;

    // Audio
    private AudioSource motorSource;      // fundamental + gear mesh
    private AudioSource carrierSource;    // inverter carrier
    private AudioSource engineSource;     // diesel (DMU/hybrid)
    private AudioSource rollingSource;
    private int motorClipGroup = -1;
    private float engineRpm = 700f;
    private float curCarrierHz;
    private AudioSource oneShotSource;
    private AudioClip hornClip, chimeClip, bellClip, jointClip;
    private AudioClip brakeReleaseClip, brakeApplyClip, atsClip;
    private float soundTestTimer = -1f;
    private bool soundTestReleased;

    // UI
    private VisualElement menuRoot;
    private VisualElement hudRoot;
    private VisualElement completeRoot;
    private Label menuSummary;
    private Label hudTop;
    private Label hudInfo;
    private Label hudMessage;
    private Label powerLabel;
    private Label brakeLabel;
    private Label completeLabel;
    private Button serviceButton, trackButton, originButton, destinationButton;
    private Button qualityButton, timeButton, vehicleButton;
    private Button timeScaleButton, volumeButton, hudTimeScaleButton;
    private Button lineButton, shakeButton;
    private Button startButton;
    private string startError = "";
    private bool worldTickFailed;
    private Label menuTitle;
    private Label menuSub;
    private VisualElement pickerRoot;
    private Label pickerTitle;
    private Label pickerNote;
    private int pickerKind; // 0 origin, 1 destination, 2 vehicle, 3 service

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        var root = new GameObject("TokaidoGame");
        DontDestroyOnLoad(root);
        root.AddComponent<TokaidoGame>();
    }

    private void LoadPrefs()
    {
        lineIndex = PlayerPrefs.GetInt("tk_line", 0);
        serviceIndex = PlayerPrefs.GetInt("tk_service", 2);
        vehicleIndex = PlayerPrefs.GetInt("tk_vehicle", 0);
        originIndex = PlayerPrefs.GetInt("tk_origin", 0);
        destinationIndex = PlayerPrefs.GetInt("tk_dest", 32);
        trackIndex = PlayerPrefs.GetInt("tk_track", 1);
        loopDirectionIndex = PlayerPrefs.GetInt("tk_loopdir", 0);
        qualityIndex = PlayerPrefs.GetInt("tk_quality", 2);
        timeIndex = PlayerPrefs.GetInt("tk_time", 0);
        timeScaleIndex = PlayerPrefs.GetInt("tk_timescale", 0);
        volumeIndex = PlayerPrefs.GetInt("tk_volume", 4);
        shakeIndex = PlayerPrefs.GetInt("tk_shake", 0);
        viewIndex = PlayerPrefs.GetInt("tk_view", 0);
        lineIndex = (int)TokaidoRoute.Clamp(lineIndex, 0, 1);
        TokaidoRoute.SetLine(lineIndex == 1
            ? TokaidoRoute.Line.OsakaLoop : TokaidoRoute.Line.Tokaido);
        serviceIndex = (int)TokaidoRoute.Clamp(serviceIndex, 0,
            CurrentServiceNames.Length - 1);
        vehicleIndex = (int)TokaidoRoute.Clamp(vehicleIndex, 0,
            TokaidoWorld.VehicleCount - 1);
        originIndex = (int)TokaidoRoute.Clamp(originIndex, 0,
            TokaidoRoute.Stations.Length - 1);
        destinationIndex = (int)TokaidoRoute.Clamp(destinationIndex, 0,
            TokaidoRoute.Stations.Length - 1);
        trackIndex = (int)TokaidoRoute.Clamp(trackIndex, 0, 2);
        loopDirectionIndex =
            (int)TokaidoRoute.Clamp(loopDirectionIndex, 0, 1);
        qualityIndex = (int)TokaidoRoute.Clamp(qualityIndex, 0, 2);
        timeIndex = (int)TokaidoRoute.Clamp(timeIndex, 0, 2);
        timeScaleIndex = (int)TokaidoRoute.Clamp(timeScaleIndex, 0,
            TimeScales.Length - 1);
        volumeIndex = (int)TokaidoRoute.Clamp(volumeIndex, 0,
            VolumeLevels.Length - 1);
        shakeIndex = (int)TokaidoRoute.Clamp(shakeIndex, 0, 2);
        viewIndex = (int)TokaidoRoute.Clamp(viewIndex, 0,
            ViewNames.Length - 1);
        TokaidoWorld.ShakeScale = ShakeScales[shakeIndex];
    }

    private void SavePrefs()
    {
        PlayerPrefs.SetInt("tk_line", lineIndex);
        PlayerPrefs.SetInt("tk_service", serviceIndex);
        PlayerPrefs.SetInt("tk_vehicle", vehicleIndex);
        PlayerPrefs.SetInt("tk_origin", originIndex);
        PlayerPrefs.SetInt("tk_dest", destinationIndex);
        PlayerPrefs.SetInt("tk_track", trackIndex);
        PlayerPrefs.SetInt("tk_loopdir", loopDirectionIndex);
        PlayerPrefs.SetInt("tk_quality", qualityIndex);
        PlayerPrefs.SetInt("tk_time", timeIndex);
        PlayerPrefs.SetInt("tk_timescale", timeScaleIndex);
        PlayerPrefs.SetInt("tk_volume", volumeIndex);
        PlayerPrefs.SetInt("tk_shake", shakeIndex);
        PlayerPrefs.SetInt("tk_view", viewIndex);
        PlayerPrefs.Save();
    }

    private void Awake()
    {
        Screen.orientation = ScreenOrientation.LandscapeLeft;
        Application.targetFrameRate = 60;
        LoadPrefs();
        BuildCameraAndLight();
        // Uniform scale: everything in the world is designed in real
        // metres and the root scales it to 1/4.
        var rootGo = new GameObject("TokaidoWorldRoot");
        rootGo.transform.SetParent(transform, false);
        rootGo.transform.localScale = new Vector3(
            TokaidoRoute.WorldScale, TokaidoRoute.WorldScale,
            TokaidoRoute.WorldScale);
        worldRoot = rootGo.transform;
        TokaidoMaterials.ConfigureTextureSize(qualityIndex == 2 ? 2048 : 1024);
        // v1.12: build the menu before the world so a world-build
        // failure can never leave the player without a start screen
        // (v1.11 report: "運転開始ができない"). World initialisation
        // failures are caught and shown on the menu instead.
        BuildUi();
        try
        {
            world = rootGo.AddComponent<TokaidoWorld>();
            world.Initialize(ViewDistanceForQuality());
        }
        catch (Exception e)
        {
            startError = "世界生成エラー: " + e.GetType().Name +
                " " + e.Message;
            Debug.LogError("Tokaido world init failed: " + e);
        }
        BuildCabInterior();
        BuildAudio();
        ApplyQuality();
        ApplyTimeOfDay();
        ShowMenu();
        float osakaS = TokaidoRoute.IsLoop
            ? 0f : TokaidoRoute.Stations[16].S;
        if (world != null)
        {
            try { world.PrimeAround(osakaS); }
            catch (Exception e)
            {
                startError = "景色生成エラー: " + e.GetType().Name +
                    " " + e.Message;
                Debug.LogError("Tokaido prime failed: " + e);
                RefreshMenu();
            }
        }
        frontS = osakaS;
    }

    private float ViewDistanceForQuality()
    {
        // design metres (world units are 1/4 of these)
        return qualityIndex == 0 ? 2800f
            : (qualityIndex == 1 ? 4600f : 7000f);
    }

    private void BuildCameraAndLight()
    {
        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        camGo.transform.SetParent(transform, false);
        cam = camGo.AddComponent<Camera>();
        cam.fieldOfView = 50f;
        cam.nearClipPlane = 0.03f;
        cam.farClipPlane = 2600f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = TokaidoRoute.C(0.55f, 0.72f, 0.9f);
        cam.allowDynamicResolution = true;
        camGo.AddComponent<AudioListener>();

        var sunGo = new GameObject("Sun");
        sunGo.transform.SetParent(transform, false);
        sun = sunGo.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.shadowStrength = 0.94f;
        sun.shadowBias = 0.02f;
        sun.shadowNormalBias = 0.18f;
        sun.shadowNearPlane = 0.3f;
    }

    private void ApplyQuality()
    {
        if (world != null)
        {
            world.SetViewDistance(ViewDistanceForQuality());
            // v1.7: pack-building layer follows quality
            // (high 100 m / medium 60 m / low off on the Tokaido)
            world.SetQuality(qualityIndex);
        }
        if (qualityIndex == 0)
        {
            QualitySettings.shadows = ShadowQuality.Disable;
            QualitySettings.shadowDistance = 0f;
            QualitySettings.antiAliasing = 0;
            if (sun != null) sun.shadows = LightShadows.None;
        }
        else if (qualityIndex == 1)
        {
            QualitySettings.shadows = ShadowQuality.All;
            QualitySettings.shadowResolution = ShadowResolution.Medium;
            QualitySettings.shadowCascades = 2;
            QualitySettings.shadowDistance = 150f;
            QualitySettings.antiAliasing = 2;
            if (sun != null) sun.shadows = LightShadows.Soft;
        }
        else
        {
            QualitySettings.shadows = ShadowQuality.All;
            QualitySettings.shadowResolution = ShadowResolution.VeryHigh;
            QualitySettings.shadowCascades = 4;
            QualitySettings.shadowDistance = 240f;
            QualitySettings.antiAliasing = 4;
            if (sun != null) sun.shadows = LightShadows.Soft;
        }
    }

    private void ApplyTimeOfDay()
    {
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        if (timeIndex == 0)
        {
            sun.transform.rotation = Quaternion.Euler(52f, -38f, 0f);
            sun.color = TokaidoRoute.C(1f, 0.97f, 0.9f);
            sun.intensity = 0.92f; // v1.11 anti-blowout (was 1.12)
            sun.shadowStrength = 0.82f;
            cam.backgroundColor = TokaidoRoute.C(0.52f, 0.71f, 0.9f);
            RenderSettings.fogColor = TokaidoRoute.C(0.68f, 0.79f, 0.9f);
            RenderSettings.fogStartDistance = 420f;
            RenderSettings.fogEndDistance = 1900f;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = TokaidoRoute.C(0.33f, 0.37f, 0.43f);
            Shader.SetGlobalFloat("_TokaidoExposure", 0.92f);
            TokaidoMaterials.SetEmissionScale(0.55f);
            TokaidoTrainModel.SetNightEmission(0.55f, 0f);
        }
        else if (timeIndex == 1)
        {
            sun.transform.rotation = Quaternion.Euler(13f, -74f, 0f);
            sun.color = TokaidoRoute.C(1f, 0.62f, 0.36f);
            sun.intensity = 0.86f; // v1.11 anti-blowout
            sun.shadowStrength = 0.7f;
            cam.backgroundColor = TokaidoRoute.C(0.96f, 0.62f, 0.42f);
            RenderSettings.fogColor = TokaidoRoute.C(0.94f, 0.68f, 0.5f);
            RenderSettings.fogStartDistance = 320f;
            RenderSettings.fogEndDistance = 1500f;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = TokaidoRoute.C(0.4f, 0.34f, 0.33f);
            Shader.SetGlobalFloat("_TokaidoExposure", 0.95f);
            TokaidoMaterials.SetEmissionScale(1.25f);
            TokaidoTrainModel.SetNightEmission(0.9f, 0.35f);
        }
        else
        {
            sun.transform.rotation = Quaternion.Euler(38f, 120f, 0f);
            sun.color = TokaidoRoute.C(0.55f, 0.65f, 0.9f);
            sun.intensity = 0.32f;
            sun.shadowStrength = 0.4f;
            cam.backgroundColor = TokaidoRoute.C(0.03f, 0.05f, 0.1f);
            RenderSettings.fogColor = TokaidoRoute.C(0.05f, 0.07f, 0.12f);
            RenderSettings.fogStartDistance = 220f;
            RenderSettings.fogEndDistance = 1100f;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = TokaidoRoute.C(0.16f, 0.19f, 0.26f);
            Shader.SetGlobalFloat("_TokaidoExposure", 1.0f);
            TokaidoMaterials.SetEmissionScale(2.3f);
            TokaidoTrainModel.SetNightEmission(1.4f, 0.85f);
        }
    }

    private void BuildCabInterior()
    {
        cabRoot = new GameObject("CabInterior").transform;
        cabRoot.SetParent(worldRoot, false);
        var matte = new TokaidoMeshBuilder();
        var emissive = new TokaidoMeshBuilder();
        var glass = new TokaidoMeshBuilder();
        Color desk = TokaidoRoute.C(0.16f, 0.18f, 0.2f);
        matte.Box(new Vector3(0f, 1.55f, 2.5f), new Vector3(2.9f, 1.1f, 1.1f),
            0f, desk);
        matte.Box(new Vector3(0f, 2.18f, 2.35f), new Vector3(2.9f, 0.22f, 1.3f),
            0f, TokaidoRoute.C(0.24f, 0.26f, 0.29f));
        matte.Box(new Vector3(0f, 3.55f, 1.2f), new Vector3(2.95f, 0.35f, 4.4f),
            0f, TokaidoRoute.C(0.78f, 0.79f, 0.8f));
        for (int side = 0; side < 2; side++)
        {
            float x = side == 0 ? 1.42f : -1.42f;
            matte.Box(new Vector3(x, 2.5f, 2.95f),
                new Vector3(0.22f, 2.3f, 0.35f), 0f, desk);
            matte.Box(new Vector3(x, 1.5f, 0.4f),
                new Vector3(0.16f, 1.5f, 4.6f), 0f,
                TokaidoRoute.C(0.82f, 0.83f, 0.84f));
            glass.Box(new Vector3(x, 2.85f, 0.4f),
                new Vector3(0.08f, 1.1f, 4.4f), 0f,
                TokaidoRoute.C(0.5f, 0.65f, 0.78f));
            matte.Box(new Vector3(side == 0 ? 0.85f : -0.85f, 2.05f, 1.95f),
                new Vector3(0.34f, 0.5f, 0.9f), 0f, desk);
            emissive.Box(new Vector3(side == 0 ? 0.85f : -0.85f, 2.34f, 1.8f),
                new Vector3(0.2f, 0.12f, 0.5f), 0f,
                side == 0 ? TokaidoRoute.C(0.2f, 0.85f, 0.4f)
                          : TokaidoRoute.C(0.95f, 0.3f, 0.2f));
        }
        matte.Box(new Vector3(0f, 3.28f, 3.0f), new Vector3(0.24f, 0.75f, 0.3f),
            0f, desk);
        emissive.Box(new Vector3(-0.55f, 2.28f, 2.82f),
            new Vector3(0.85f, 0.55f, 0.08f), 0f, TokaidoRoute.C(0.15f, 0.5f, 0.75f));
        emissive.Box(new Vector3(0.55f, 2.28f, 2.82f),
            new Vector3(0.85f, 0.55f, 0.08f), 0f, TokaidoRoute.C(0.2f, 0.75f, 0.45f));
        emissive.Box(new Vector3(0f, 3.32f, 2.95f),
            new Vector3(1.3f, 0.34f, 0.08f), 0f, TokaidoRoute.C(1f, 0.66f, 0.2f));
        matte.Box(new Vector3(-0.55f, 2.62f, 2.86f),
            new Vector3(0.72f, 0.72f, 0.07f), 0f, C(0.08f, 0.09f, 0.11f));
        emissive.Box(new Vector3(-0.55f, 2.62f, 2.91f),
            new Vector3(0.6f, 0.6f, 0.04f), 0f, C(0.92f, 0.94f, 0.96f));
        for (int i = 0; i < 5; i++)
            emissive.Box(new Vector3(-0.25f + i * 0.16f, 3.02f, 2.9f),
                new Vector3(0.11f, 0.11f, 0.05f), 0f,
                i == 2 ? C(0.2f, 0.9f, 0.35f) : C(0.35f, 0.36f, 0.38f));
        TokaidoMaterials.MeshObject("CabMatte", cabRoot, matte,
            TokaidoMaterials.Matte, false);
        TokaidoMaterials.MeshObject("CabEmissive", cabRoot, emissive,
            TokaidoMaterials.Emissive, false);
        TokaidoMaterials.MeshObject("CabGlass", cabRoot, glass,
            TokaidoMaterials.Glass, false);
        var needleGo = new GameObject("SpeedNeedle");
        needleGo.transform.SetParent(cabRoot, false);
        var nb = new TokaidoMeshBuilder();
        nb.Box(new Vector3(0f, 0.2f, 0f), new Vector3(0.05f, 0.44f, 0.03f),
            0f, C(0.85f, 0.16f, 0.12f));
        TokaidoMaterials.MeshObject("Needle", needleGo.transform, nb,
            TokaidoMaterials.Matte, false);
        needleGo.transform.localPosition = new Vector3(-0.55f, 2.62f, 2.95f);
        speedNeedle = needleGo.transform;
        var wiperGo = new GameObject("Wiper");
        wiperGo.transform.SetParent(cabRoot, false);
        var wb = new TokaidoMeshBuilder();
        wb.Box(new Vector3(0f, 0.55f, 0f), new Vector3(0.06f, 1.15f, 0.05f),
            0f, C(0.12f, 0.12f, 0.14f));
        TokaidoMaterials.MeshObject("WiperArm", wiperGo.transform, wb,
            TokaidoMaterials.Matte, false);
        wiperGo.transform.localPosition = new Vector3(0.45f, 2.25f, 3.12f);
        wiper = wiperGo.transform;
        cabRoot.gameObject.SetActive(false);
    }

    // ------------------------------------------------------------------
    // Audio. v1.1 motor/brake clips were low-frequency and tiny
    // amplitude (peak ~0.13 / ~0.08 after volume), inaudible on a phone
    // speaker. v1.2 clips are peak-normalised with harmonics in the
    // audible band, sources are explicitly 2D (spatialBlend 0), and a
    // menu sound test + HUD audio diagnostics make it checkable.
    // ------------------------------------------------------------------
    private AudioSource MakeSource(bool loop)
    {
        AudioSource src = gameObject.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.loop = loop;
        src.spatialBlend = 0f;
        src.panStereo = 0f;
        src.volume = 0f;
        return src;
    }

    private static AudioClip MakeClip(string name, float[] samples)
    {
        AudioClip clip = AudioClip.Create(name, samples.Length, 1,
            TokaidoAudioSynth.SampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private void BuildAudio()
    {
        motorSource = MakeSource(true);
        carrierSource = MakeSource(true);
        engineSource = MakeSource(true);
        rollingSource = MakeSource(true);
        oneShotSource = MakeSource(false);
        EnsureMotorClips();
        engineSource.clip = MakeClip("Engine",
            TokaidoAudioSynth.EngineSamples());
        rollingSource.clip = MakeClip("Rolling",
            TokaidoAudioSynth.RollingSamples());
        hornClip = MakeClip("Horn", TokaidoAudioSynth.HornSamples());
        chimeClip = MakeClip("DoorChime", TokaidoAudioSynth.ChimeSamples());
        bellClip = MakeClip("DepartureBell", TokaidoAudioSynth.BellSamples());
        jointClip = MakeClip("Joint", TokaidoAudioSynth.JointSamples());
        brakeReleaseClip = MakeClip("BrakeRelease",
            TokaidoAudioSynth.BrakeReleaseSamples());
        brakeApplyClip = MakeClip("BrakeApply",
            TokaidoAudioSynth.BrakeApplySamples());
        atsClip = MakeClip("AtsBell", TokaidoAudioSynth.AtsSamples());
        motorSource.Play();
        carrierSource.Play();
        engineSource.Play();
        rollingSource.Play();
    }

    private void PlayOne(AudioClip clip, float volume)
    {
        if (clip == null || oneShotSource == null) return;
        oneShotSource.PlayOneShot(clip, volume * MasterVolume);
    }

    private void StartSoundTest()
    {
        soundTestTimer = 0f;
        soundTestReleased = false;
        SetMessage("音テスト中: 選択中の形式のモーター音（0→100km/h相当）→ブレーキ緩解音");
    }

    // Lazily (re)build the fundamental/carrier clips for the
    // selected stock's control-gear group (v1.10 real-sound design).
    private void EnsureMotorClips()
    {
        int group = TokaidoAudioSynth.MotorGroupOfKind(playerKind);
        if (group == motorClipGroup && motorSource.clip != null) return;
        motorClipGroup = group;
        motorSource.clip = MakeClip("MotorFund" + group,
            TokaidoAudioSynth.MotorFundSamples(group));
        carrierSource.clip = MakeClip("MotorCarrier" + group,
            TokaidoAudioSynth.MotorCarrierSamples(group));
        if (!motorSource.isPlaying) motorSource.Play();
        if (!carrierSource.isPlaying) carrierSource.Play();
    }

    private static float Smooth(float cur, float target, float dt)
    {
        float k = 1f - (float)Math.Exp(-dt / 0.08f);
        return cur + (target - cur) * k;
    }

    // Drive the four layers from speed / notch / coast / regen.
    // Notch changes volume and carrier mix, never pitch (real f1 is
    // set by speed alone). Volumes are calibrated so the summed RMS
    // stays well below the old single-clip level.
    private void DriveMotorLayers(float v, float load, bool regen,
        float dt)
    {
        EnsureMotorClips();
        int group = motorClipGroup;
        float f1 = TokaidoAudioSynth.MotorF1Coef(group, playerKind) * v;
        float fundPitch = TokaidoRoute.Clamp(f1 / 100f, 0.35f, 1.9f);
        float fundVol = 0.55f * TokaidoRoute.Clamp(v / 25f, 0f, 1f) *
            (load > 0f ? 0.75f + 0.25f * load : 0.45f);
        if (group == 7) fundVol = 0f; // DMU: engine + rolling only
        motorSource.pitch = Smooth(motorSource.pitch, fundPitch, dt);
        motorSource.volume = Smooth(motorSource.volume,
            fundVol * MasterVolume, dt);

        float fc = TokaidoAudioSynth.MotorCarrierFreq(group,
            playerKind, v);
        curCarrierHz = fc;
        float carrierVol = MasterVolume *
            TokaidoAudioSynth.MotorCarrierGain(group) * load *
            (regen ? 0.7f : 1f);
        if (fc > 0f)
            carrierSource.pitch = Smooth(carrierSource.pitch,
                TokaidoRoute.Clamp(fc / 1000f, 0.35f, 2.4f), dt);
        carrierSource.volume = Smooth(carrierSource.volume,
            carrierVol, dt);

        float rollVol = TokaidoRoute.Clamp(0.50f * (float)Math.Pow(10,
            30 * Math.Log10(Math.Max(v, 1f) / 100f) / 20), 0f, 0.65f);
        if ((group == 5 || group == 6) && load > 0f)
            rollVol = Math.Max(rollVol, 0.25f); // loco blower
        rollingSource.pitch = Smooth(rollingSource.pitch,
            0.8f + v / 300f, dt);
        rollingSource.volume = Smooth(rollingSource.volume,
            rollVol * MasterVolume, dt);

        // diesel engine layer (H hydraulic / I hybrid)
        float engineVol = 0f;
        if (group == 7 || group == 8)
        {
            float targetRpm;
            if (group == 7)
            {
                targetRpm = load > 0f ? 900f + 1200f * load : 700f;
                if (v > 105f) targetRpm *= 0.75f;
                else if (v > 75f) targetRpm *= 0.82f;
                else if (v > 45f) targetRpm *= 0.9f;
            }
            else
            {
                targetRpm = load > 0f ? 900f + 900f * load : 0f;
            }
            engineRpm += (targetRpm - engineRpm) *
                (1f - (float)Math.Exp(-dt / 0.8f));
            engineVol = engineRpm < 50f ? 0f
                : 0.18f + 0.5f * load;
            engineSource.pitch = Math.Max(0.3f, engineRpm / 1500f);
        }
        engineSource.volume = Smooth(engineSource.volume,
            engineVol * MasterVolume, dt);
    }

    private void SilenceMotorLayers()
    {
        if (motorSource != null) motorSource.volume = 0f;
        if (carrierSource != null) carrierSource.volume = 0f;
        if (engineSource != null) engineSource.volume = 0f;
        if (rollingSource != null) rollingSource.volume = 0f;
    }

    private void UpdateAudio(float dt)
    {
        if (motorSource == null) return;
        // sound test: sweep 0 -> 100 km/h equivalent for the
        // selected stock, then brake release (any phase, real time)
        if (soundTestTimer >= 0f)
        {
            soundTestTimer += dt;
            float t = soundTestTimer;
            if (t < 6f)
            {
                DriveMotorLayers(t / 6f * 100f, 0.85f, false, dt);
            }
            else
            {
                if (!soundTestReleased)
                {
                    soundTestReleased = true;
                    PlayOne(brakeReleaseClip, 0.8f);
                }
                SilenceMotorLayers();
                if (t > 7.2f)
                {
                    soundTestTimer = -1f;
                    SetMessage("音テスト終了（聞こえない場合は音量を確認）");
                }
            }
            return;
        }
        float absSpeed = Math.Abs(speedKmh);
        if (phase != Phase.Driving)
        {
            SilenceMotorLayers();
            return;
        }
        float load;
        bool regen = false;
        if (powerNotch > 0)
            load = 0.35f + 0.65f * powerNotch / 5f;
        else if (brakeNotch > 0 && absSpeed > 3f)
        {
            load = 0.55f; regen = true;
        }
        else load = 0f; // coasting: carrier off
        DriveMotorLayers(absSpeed, load, regen, dt);
    }

    // v1.11: exposure + model resolution diagnostic for one-screenshot
    // checks of the anti-blowout and per-kind model rebuild.
    private string ExposureDiag()
    {
        float exposure = timeIndex == 0 ? 0.92f
            : timeIndex == 1 ? 0.95f : 1.0f;
        return "露出" + exposure.ToString("0.00") +
            " 解像度" + Math.Round(resolutionScale * 100f) + "% " +
            TokaidoWorld.ModelDiagnostic(playerKind);
    }

    private string AudioDiag()
    {
        int group = TokaidoAudioSynth.MotorGroupOfKind(playerKind);
        return "音:" + TokaidoAudioSynth.MotorGroupName(group) +
            (curCarrierHz > 0f
                ? " fc" + curCarrierHz.ToString("0") + "Hz" : "") +
            " vol" + (motorSource != null
                ? motorSource.volume : 0f).ToString("0.00") +
            "/" + (carrierSource != null
                ? carrierSource.volume : 0f).ToString("0.00");
    }

    // ------------------------------------------------------------------
    // UI helpers
    // ------------------------------------------------------------------
    private static VisualElement Panel(VisualElement parent, Color bg)
    {
        VisualElement panel = BveRuntimeUiToolkit.CreatePanel(bg);
        parent.Add(panel);
        return panel;
    }

    private static void Absolute(VisualElement e, float leftPct, float topPct,
        float widthPct, float heightPct)
    {
        e.style.position = Position.Absolute;
        e.style.left = new Length(leftPct, LengthUnit.Percent);
        e.style.top = new Length(topPct, LengthUnit.Percent);
        e.style.width = new Length(widthPct, LengthUnit.Percent);
        e.style.height = new Length(heightPct, LengthUnit.Percent);
    }

    private Button BigButton(VisualElement parent, string text, Action onClick)
    {
        Button b = BveRuntimeUiToolkit.CreateSettingsButton(text, onClick);
        b.style.flexGrow = 1;
        b.style.minHeight = 78;
        b.style.fontSize = 25;
        parent.Add(b);
        return b;
    }

    private void BuildUi()
    {
        PanelSettings panelSettings;
        UIDocument doc = BveRuntimeUiToolkit.CreateDocument(
            transform, "TokaidoUI", 10, out panelSettings);
        VisualElement root = doc.rootVisualElement;
        BveRuntimeUiToolkit.ConfigureFullScreenRoot(root,
            new Color(0f, 0f, 0f, 0f));
        root.style.paddingLeft = 0;
        root.style.paddingRight = 0;
        root.style.paddingTop = 0;
        root.style.paddingBottom = 0;
        BuildMenu(root);
        BuildHud(root);
        BuildPicker(root);
        BuildComplete(root);
    }

    private void BuildMenu(VisualElement root)
    {
        // v1.5 menu: two columns, big type, every main choice visible
        // without scrolling on a landscape phone. Left = what/where,
        // right = settings + summary + start.
        menuRoot = new VisualElement();
        Absolute(menuRoot, 1.5f, 2f, 97f, 96f);
        menuRoot.style.backgroundColor = new Color(0.04f, 0.08f, 0.13f, 0.92f);
        menuRoot.style.paddingLeft = 20;
        menuRoot.style.paddingRight = 20;
        menuRoot.style.paddingTop = 14;
        menuRoot.style.paddingBottom = 14;
        menuRoot.style.flexDirection = FlexDirection.Column;
        root.Add(menuRoot);

        menuTitle = BveRuntimeUiToolkit.CreateLabel(
            "東海道線 京都〜神戸 運転シミュレーション", 36, true);
        menuTitle.pickingMode = PickingMode.Ignore;
        menuRoot.Add(menuTitle);
        menuSub = BveRuntimeUiToolkit.CreateLabel("", 18);
        menuSub.pickingMode = PickingMode.Ignore;
        menuRoot.Add(menuSub);

        VisualElement columns = new VisualElement();
        columns.style.flexDirection = FlexDirection.Row;
        columns.style.flexGrow = 1;
        // v1.12: reserve the bottom strip for the start button so
        // overflowing menu text can never cover it.
        columns.style.marginBottom = 126;
        columns.pickingMode = PickingMode.Ignore;
        menuRoot.Add(columns);

        VisualElement left = new VisualElement();
        left.style.flexDirection = FlexDirection.Column;
        left.style.width = new Length(54f, LengthUnit.Percent);
        left.style.paddingRight = 14;
        left.pickingMode = PickingMode.Ignore;
        columns.Add(left);
        VisualElement right = new VisualElement();
        right.style.flexDirection = FlexDirection.Column;
        right.style.flexGrow = 1;
        right.pickingMode = PickingMode.Ignore;
        columns.Add(right);

        lineButton = MenuRow(left, "路線", delegate
        {
            SwitchLine(1 - lineIndex);
        });
        serviceButton = MenuRow(left, "種別", delegate { OpenPicker(3); });
        vehicleButton = MenuRow(left, "車両", delegate { OpenPicker(2); });
        originButton = MenuRow(left, "発駅", delegate { OpenPicker(0); });
        destinationButton = MenuRow(left, "着駅", delegate { OpenPicker(1); });
        trackButton = MenuRow(left, "使用線・方向", delegate
        {
            if (TokaidoRoute.IsLoop)
                loopDirectionIndex = 1 - loopDirectionIndex;
            else
                trackIndex = (trackIndex + 1) % TrackNames.Length;
            SavePrefs();
            RefreshMenu();
        });
        Label how = BveRuntimeUiToolkit.CreateLabel(
            "操作: 右下ブレーキを緩め、左下マスコンで加速。停車駅では" +
            "停止後に「ドア」を開け、発車ベル後に閉めて発車。" +
            "制限超過でATSが非常ブレーキ。視点ボタンで" +
            "運転台/客室/外部/前面展望を切替。時間加速は既定1倍。",
            17);
        how.style.whiteSpace = WhiteSpace.Normal;
        how.pickingMode = PickingMode.Ignore;
        left.Add(how);

        timeButton = MenuRow(right, "時間帯", delegate
        {
            timeIndex = (timeIndex + 1) % TimeNames.Length;
            ApplyTimeOfDay();
            SavePrefs();
            RefreshMenu();
        });
        qualityButton = MenuRow(right, "画質", delegate
        {
            qualityIndex = (qualityIndex + 1) % QualityNames.Length;
            ApplyQuality();
            SavePrefs();
            RefreshMenu();
        });
        timeScaleButton = MenuRow(right, "時間加速", delegate
        {
            timeScaleIndex = (timeScaleIndex + 1) % TimeScales.Length;
            SavePrefs();
            RefreshMenu();
        });
        volumeButton = MenuRow(right, "音量", delegate
        {
            volumeIndex = (volumeIndex + 1) % VolumeLevels.Length;
            SavePrefs();
            RefreshMenu();
        });
        shakeButton = MenuRow(right, "揺れ量", delegate
        {
            shakeIndex = (shakeIndex + 1) % ShakeNames.Length;
            TokaidoWorld.ShakeScale = ShakeScales[shakeIndex];
            SavePrefs();
            RefreshMenu();
        });
        Button testButton = MenuRow(right, "音テスト", StartSoundTest);
        testButton.text = "モーター＋ブレーキ緩解音  ▸";

        menuSummary = BveRuntimeUiToolkit.CreateLabel("", 20, true);
        menuSummary.style.whiteSpace = WhiteSpace.Normal;
        menuSummary.style.backgroundColor =
            new Color(0.08f, 0.16f, 0.24f, 0.9f);
        menuSummary.style.paddingLeft = 12;
        menuSummary.style.paddingRight = 12;
        menuSummary.style.paddingTop = 10;
        menuSummary.style.paddingBottom = 10;
        menuSummary.pickingMode = PickingMode.Ignore;
        right.Add(menuSummary);

        Label credit = BveRuntimeUiToolkit.CreateLabel(
            "建物・線形・他路線線路・土地利用・道路・交差・駅構内: © OpenStreetMap contributors (ODbL)、" +
            "駅構造・番線: Wikipedia各駅記事 (CC BY-SA)・公開配線情報。" +
            "標高・構造形式: 出典：国土地理院（地理院タイル）。" +
            "標高: 国土地理院DEM5A。車両・橋梁: サハ209氏" +
            "ストラクチャパック（自由使用可）。駅座標・営業キロ: " +
            "公開情報（Wikipedia CC BY-SA等）。Google Mapsは" +
            "配置の確認のみで、地図タイル・航空写真は複製していません。" +
            "モーター音は実車の制御方式・歯車比等の公開仕様からの再合成で、録音素材は使っていません。",
            14);
        credit.style.whiteSpace = WhiteSpace.Normal;
        credit.pickingMode = PickingMode.Ignore;
        right.Add(credit);

        // v1.12: the start button is pinned to the bottom of the
        // menu and brought to the front. It used to sit in the flex
        // column after the two menu columns, where overflowing
        // summary/credit text could cover it and swallow taps
        // (v1.11 report: "運転開始ができない").
        startButton = BigButton(menuRoot, "▶ 運転開始", StartGame);
        startButton.name = "StartButton";
        startButton.style.position = Position.Absolute;
        startButton.style.left = 20;
        startButton.style.right = 20;
        startButton.style.bottom = 14;
        startButton.style.height = 96;
        startButton.style.minHeight = 96;
        startButton.style.fontSize = 34;
        startButton.style.backgroundColor =
            new Color(0.08f, 0.48f, 0.28f, 1f);
        startButton.BringToFront();
    }

    private void SwitchLine(int newLine)
    {
        lineIndex = newLine;
        TokaidoRoute.SetLine(lineIndex == 1
            ? TokaidoRoute.Line.OsakaLoop : TokaidoRoute.Line.Tokaido);
        if (world != null) world.ResetForLine();
        serviceIndex = TokaidoRoute.IsLoop ? 0 : 2;
        if (TokaidoRoute.IsLoop)
        {
            originIndex = 0;        // Osaka
            destinationIndex = 0;   // same = one full loop
            vehicleIndex = 31;      // 323系
        }
        else
        {
            originIndex = 0;        // Kyoto
            destinationIndex = 32;  // Kobe
            vehicleIndex = 0;       // 225系
        }
        float primeS = TokaidoRoute.IsLoop
            ? 0f : TokaidoRoute.Stations[16].S;
        if (world != null) world.PrimeAround(primeS);
        frontS = primeS;
        SavePrefs();
        RefreshMenu();
    }

    private Button MenuRow(VisualElement parent, string label, Action onClick)
    {
        VisualElement row = new VisualElement();
        row.style.flexDirection = FlexDirection.Row;
        row.style.alignItems = Align.Center;
        row.style.marginBottom = 8;
        row.pickingMode = PickingMode.Ignore;
        parent.Add(row);
        Label l = BveRuntimeUiToolkit.CreateLabel(label, 24, true);
        l.pickingMode = PickingMode.Ignore;
        l.style.width = new Length(32f, LengthUnit.Percent);
        row.Add(l);
        Button b = BveRuntimeUiToolkit.CreateSettingsButton("", onClick);
        b.style.flexGrow = 1;
        b.style.minHeight = 72;
        b.style.fontSize = 26;
        b.style.backgroundColor = new Color(0.1f, 0.22f, 0.36f, 1f);
        row.Add(b);
        return b;
    }

    private void BuildPicker(VisualElement root)
    {
        pickerRoot = new VisualElement();
        Absolute(pickerRoot, 4f, 3f, 92f, 94f);
        pickerRoot.style.backgroundColor = new Color(0.04f, 0.08f, 0.13f, 0.97f);
        pickerRoot.style.paddingLeft = 18;
        pickerRoot.style.paddingRight = 18;
        pickerRoot.style.paddingTop = 14;
        pickerRoot.style.paddingBottom = 14;
        pickerRoot.style.flexDirection = FlexDirection.Column;
        pickerRoot.style.display = DisplayStyle.None;
        root.Add(pickerRoot);
        pickerTitle = BveRuntimeUiToolkit.CreateLabel("", 32, true);
        pickerRoot.Add(pickerTitle);
        pickerNote = BveRuntimeUiToolkit.CreateLabel("", 19);
        pickerRoot.Add(pickerNote);
        var scroll = new ScrollView();
        scroll.name = "PickerScroll";
        scroll.style.flexGrow = 1;
        pickerRoot.Add(scroll);
        Button close = BigButton(pickerRoot, "閉じる", delegate
        {
            pickerRoot.style.display = DisplayStyle.None;
        });
        close.style.minHeight = 72;
        close.style.fontSize = 26;
    }

    private void OpenPicker(int kind)
    {
        if (kind <= 1 && !TokaidoRoute.IsLoop &&
            serviceIndex >= (int)Service.DepotIn)
        {
            message = "このシナリオは発着が固定です";
            RefreshMenu();
            return;
        }
        pickerKind = kind;
        ScrollView scroll = pickerRoot.Q<ScrollView>("PickerScroll");
        scroll.Clear();
        VisualElement grid = new VisualElement();
        grid.style.flexDirection = FlexDirection.Column;
        scroll.Add(grid);
        pickerGrid = grid;
        pickerRow = null;
        pickerRowCount = 0;
        if (kind == 2)
        {
            pickerTitle.text = "車両を選んでください（全" +
                TokaidoWorld.VehicleCount + "形式）";
            pickerNote.text = "★=この種別のおすすめ  現在の選択は緑色";
            int recommended = RecommendedVehicle(
                ServiceForIndex(serviceIndex));
            for (int i = 0; i < TokaidoWorld.VehicleCount; i++)
            {
                int idx = i;
                string text = (i == recommended ? "★ " : "") +
                    TokaidoWorld.VehicleNames[i];
                Button b = PickerButton(grid, text, 31f,
                    i == vehicleIndex, delegate
                    {
                        vehicleIndex = idx;
                        pickerRoot.style.display = DisplayStyle.None;
                        SavePrefs();
                        RefreshMenu();
                    });
                b.style.fontSize = 23;
            }
        }
        else if (kind == 3)
        {
            pickerTitle.text = "種別を選んでください";
            pickerNote.text = TokaidoRoute.LineName;
            for (int i = 0; i < CurrentServiceNames.Length; i++)
            {
                int idx = i;
                PickerButton(grid, CurrentServiceNames[i], 31f,
                    i == serviceIndex, delegate
                    {
                        serviceIndex = idx;
                        vehicleIndex = RecommendedVehicle(
                            ServiceForIndex(idx));
                        pickerRoot.style.display = DisplayStyle.None;
                        SavePrefs();
                        RefreshMenu();
                    });
            }
        }
        else
        {
            pickerTitle.text = kind == 0
                ? "発駅を選んでください" : "着駅を選んでください";
            pickerNote.text = TokaidoRoute.IsLoop
                ? "●=停車  ○=通過  発駅と着駅が同じなら環状1周"
                : "●=この種別が停車  ○=通過（発着駅に選ぶと停車扱い）";
            int current = kind == 0 ? originIndex : destinationIndex;
            for (int i = 0; i < TokaidoRoute.Stations.Length; i++)
            {
                int idx = i;
                TokaidoRoute.Station st = TokaidoRoute.Stations[i];
                string mark = StopsAt(ServiceForIndex(serviceIndex), i)
                    ? "●" : "○";
                string text = mark + " " + st.Name + " " +
                    st.Km.ToString("0.0") + "km";
                PickerButton(grid, text, 23f, i == current, delegate
                {
                    if (pickerKind == 0) originIndex = idx;
                    else destinationIndex = idx;
                    pickerRoot.style.display = DisplayStyle.None;
                    SavePrefs();
                    RefreshMenu();
                });
            }
        }
        pickerRoot.style.display = DisplayStyle.Flex;
        pickerRoot.pickingMode = PickingMode.Position;
        pickerRoot.BringToFront();
    }

    private VisualElement pickerGrid;
    private VisualElement pickerRow;
    private int pickerRowCount;

    private Button PickerButton(VisualElement parent, string text,
        float widthPct, bool selected, Action onClick)
    {
        int columns = widthPct < 25f ? 4 : 3;
        if (pickerRow == null || pickerRowCount >= columns)
        {
            pickerRow = new VisualElement();
            pickerRow.style.flexDirection = FlexDirection.Row;
            pickerGrid.Add(pickerRow);
            pickerRowCount = 0;
        }
        Button b = BveRuntimeUiToolkit.CreateSettingsButton(text, onClick);
        b.style.flexGrow = 1;
        b.style.minHeight = 76;
        b.style.fontSize = 25;
        b.style.marginRight = 8;
        b.style.marginBottom = 8;
        if (selected)
            b.style.backgroundColor = new Color(0.1f, 0.5f, 0.28f, 1f);
        pickerRow.Add(b);
        pickerRowCount++;
        return b;
    }

    private void BuildHud(VisualElement root)
    {
        hudRoot = new VisualElement();
        Absolute(hudRoot, 0f, 0f, 100f, 100f);
        hudRoot.style.display = DisplayStyle.None;
        root.Add(hudRoot);

        VisualElement top = Panel(hudRoot, new Color(0.03f, 0.06f, 0.1f, 0.66f));
        Absolute(top, 1f, 1f, 98f, 12f);
        top.style.flexDirection = FlexDirection.Column;
        hudTop = BveRuntimeUiToolkit.CreateLabel("", 36, true);
        top.Add(hudTop);
        hudInfo = BveRuntimeUiToolkit.CreateLabel("", 18);
        hudInfo.style.whiteSpace = WhiteSpace.Normal;
        top.Add(hudInfo);

        hudMessage = BveRuntimeUiToolkit.CreateLabel("", 30, true);
        Absolute(hudMessage, 30f, 24f, 40f, 9f);
        hudMessage.style.backgroundColor = new Color(0.05f, 0.1f, 0.16f, 0.78f);
        hudMessage.style.unityTextAlign = TextAnchor.MiddleCenter;
        hudMessage.style.display = DisplayStyle.None;
        hudRoot.Add(hudMessage);

        VisualElement powerBox = Panel(hudRoot,
            new Color(0.03f, 0.08f, 0.06f, 0.68f));
        Absolute(powerBox, 1f, 63f, 20f, 35f);
        powerBox.style.flexDirection = FlexDirection.Column;
        powerLabel = BveRuntimeUiToolkit.CreateLabel("マスコン P0", 28, true);
        powerBox.Add(powerLabel);
        BigButton(powerBox, "P＋ 力行", delegate { ChangePower(1); });
        BigButton(powerBox, "P－ 切", delegate { ChangePower(-1); });
        BigButton(powerBox, "後退 切替", ToggleReverse);

        VisualElement brakeBox = Panel(hudRoot,
            new Color(0.1f, 0.04f, 0.04f, 0.68f));
        Absolute(brakeBox, 79f, 60f, 20f, 38f);
        brakeBox.style.flexDirection = FlexDirection.Column;
        brakeLabel = BveRuntimeUiToolkit.CreateLabel("ブレーキ B4", 28, true);
        brakeBox.Add(brakeLabel);
        BigButton(brakeBox, "B＋ 制動", delegate { ChangeBrake(1); });
        BigButton(brakeBox, "B－ 緩め", delegate { ChangeBrake(-1); });
        Button emerg = BigButton(brakeBox, "非常ブレーキ", EmergencyBrake);
        emerg.style.backgroundColor = new Color(0.62f, 0.1f, 0.08f, 1f);

        VisualElement centre = Panel(hudRoot,
            new Color(0.03f, 0.06f, 0.1f, 0.6f));
        Absolute(centre, 28f, 80f, 44f, 18f);
        centre.style.flexDirection = FlexDirection.Column;
        VisualElement row1 = new VisualElement();
        row1.style.flexDirection = FlexDirection.Row;
        centre.Add(row1);
        BigButton(row1, "ドア 開/閉", ToggleDoors);
        BigButton(row1, "警笛", delegate { PlayOne(hornClip, 0.95f); });
        viewButton = BigButton(row1, "視点: 運転台", CycleView);
        VisualElement row2 = new VisualElement();
        row2.style.flexDirection = FlexDirection.Row;
        centre.Add(row2);
        hudTimeScaleButton = BigButton(row2, "時間加速 x1", delegate
        {
            timeScaleIndex = (timeScaleIndex + 1) % TimeScales.Length;
            UpdateHud(true);
        });
        BigButton(row2, "一時停止", TogglePause);
        BigButton(row2, "メニュー", ShowMenu);
    }

    private void BuildComplete(VisualElement root)
    {
        completeRoot = new VisualElement();
        Absolute(completeRoot, 22f, 22f, 56f, 52f);
        completeRoot.style.backgroundColor = new Color(0.04f, 0.1f, 0.08f, 0.95f);
        completeRoot.style.paddingLeft = 20;
        completeRoot.style.paddingRight = 20;
        completeRoot.style.paddingTop = 16;
        completeRoot.style.paddingBottom = 16;
        completeRoot.style.flexDirection = FlexDirection.Column;
        completeRoot.style.display = DisplayStyle.None;
        root.Add(completeRoot);
        completeLabel = BveRuntimeUiToolkit.CreateLabel("", 26, true);
        completeLabel.style.whiteSpace = WhiteSpace.Normal;
        completeRoot.Add(completeLabel);
        BigButton(completeRoot, "もう一度運転", StartGame);
        BigButton(completeRoot, "メニューへ", ShowMenu);
    }

    private Button viewButton;

    // ------------------------------------------------------------------
    // Menu logic / operating pattern
    // ------------------------------------------------------------------
    private static bool StopsAt(Service svc, int stationIndex)
    {
        switch (svc)
        {
            case Service.Local:
                return true;
            case Service.Rapid:
                if (stationIndex <= 7) return true;
                return stationIndex == 10 || stationIndex == 15 ||
                    stationIndex == 16 || stationIndex == 18 ||
                    stationIndex == 21 || stationIndex == 23 ||
                    stationIndex == 26 || stationIndex == 27 ||
                    stationIndex == 30 || stationIndex == 31 ||
                    stationIndex == 32;
            case Service.SpecialRapid:
                return stationIndex == 0 || stationIndex == 7 ||
                    stationIndex == 15 || stationIndex == 16 ||
                    stationIndex == 18 || stationIndex == 23 ||
                    stationIndex == 30 || stationIndex == 32;
            case Service.LoopLocal:
                return true;
            case Service.YamatojiRapid:
            case Service.KishujiRapid:
            case Service.KansaiAirportRapid:
                // Real pattern: pass only Noda, Ashiharabashi and
                // Imamiya inside the loop (Wikipedia stopping table)
                return stationIndex != 2 && stationIndex != 6 &&
                    stationIndex != 7;
            case Service.ChokutsuRapid:
                // Morning outer-circle through rapid: all stops in
                // the loop (runs as a local there)
                return true;
            default:
                return false;
        }
    }

    private TrackChoice CorrectedTrack(out string note)
    {
        Service svc = ServiceForIndex(serviceIndex);
        if (TokaidoRoute.IsLoop)
        {
            note = "";
            return TrackChoice.Inner;
        }
        TrackChoice chosen = (TrackChoice)trackIndex;
        note = "";
        switch (svc)
        {
            case Service.Local:
                if (chosen != TrackChoice.Inner)
                    note = "普通は内側線を走るため使用線を内側線に補正しました。";
                return TrackChoice.Inner;
            case Service.Rapid:
                if (chosen == TrackChoice.Freight)
                {
                    note = "快速は貨物線を走らないため内側線に補正しました。";
                    return TrackChoice.Inner;
                }
                if (chosen == TrackChoice.Outer)
                    note = "朝ラッシュ時の快速（外側線運転）として走ります。" +
                        "停車駅は快速パターンのままです。";
                return chosen;
            case Service.SpecialRapid:
                if (chosen != TrackChoice.Outer)
                    note = "新快速は外側線を走るため使用線を外側線に補正しました。";
                return TrackChoice.Outer;
            case Service.Freight:
                if (chosen != TrackChoice.Freight)
                    note = "貨物列車は貨物線（北方貨物線含む）を走ります。";
                return TrackChoice.Freight;
            case Service.DepotIn:
            case Service.DepotOut:
                note = "宮原入出庫は内側線から宮原操車場へ分岐する固定シナリオです。";
                return TrackChoice.Inner;
            default:
                note = "大阪貨物ターミナル支線（単線）を使う固定シナリオです。";
                return TrackChoice.Freight;
        }
    }

    private static int RecommendedVehicle(Service svc)
    {
        switch (svc)
        {
            case Service.Local: return 1;          // 321
            case Service.Freight:
            case Service.TorikaiIn:
            case Service.TorikaiOut: return 2;     // EF210 + Koki
            case Service.LoopLocal: return 31;     // 323
            case Service.YamatojiRapid: return 5;  // 221
            case Service.KishujiRapid: return 4;   // 223
            case Service.KansaiAirportRapid: return 0; // 225
            case Service.ChokutsuRapid: return 5;  // 221
            default: return 0;                     // 225
        }
    }

    private void RefreshMenu()
    {
        if (serviceButton == null) return;
        Service svc = ServiceForIndex(serviceIndex);
        string note;
        TrackChoice corrected = CorrectedTrack(out note);
        bool loop = TokaidoRoute.IsLoop;
        if (menuTitle != null)
            menuTitle.text = loop
                ? "大阪環状線 運転シミュレーション"
                : "東海道線 京都〜神戸 運転シミュレーション";
        if (menuSub != null)
            menuSub.text = TokaidoRoute.BuildId + "  Unity版・影あり  " +
                TokaidoRoute.ScaleLabel + "（全寸法同一縮尺）  " +
                (loop ? "全19駅・一周21.7km" : "全33駅・京都〜神戸75.9km") +
                "  建物" + TokaidoBuildingData.BuildingCount + "棟（OSM実在）";
        if (lineButton != null)
            lineButton.text = LineNames[lineIndex] + "  ▸";
        serviceButton.text = CurrentServiceName + "  ▸";
        if (vehicleButton != null)
            vehicleButton.text = TokaidoWorld.VehicleNames[vehicleIndex] + "  ▸";
        trackButton.text = loop
            ? (loopDirectionIndex == 0 ? "内回り（天王寺・京橋方面）" : "外回り（西九条・弁天町方面）") + "  ▸"
            : TrackNames[(int)corrected] +
              (corrected != (TrackChoice)trackIndex ? "（補正）" : "") + "  ▸";
        qualityButton.text = QualityNames[qualityIndex] + "  ▸";
        timeButton.text = TimeNames[timeIndex] + "  ▸";
        if (timeScaleButton != null)
            timeScaleButton.text = "x" + TimeScale.ToString("0") +
                "（既定1倍）  ▸";
        if (volumeButton != null)
            volumeButton.text = (MasterVolume * 100f).ToString("0") + "%  ▸";
        if (shakeButton != null)
            shakeButton.text = ShakeNames[shakeIndex] + "  ▸";

        string summary;
        if (loop)
        {
            direction = loopDirectionIndex == 0 ? -1 : 1;
            originButton.text = TokaidoRoute.Stations[originIndex].Name + "  ▸";
            destinationButton.text =
                TokaidoRoute.Stations[destinationIndex].Name +
                (originIndex == destinationIndex ? "（環状1周）" : "") + "  ▸";
            float distKm = LoopDistanceKm(originIndex, destinationIndex,
                direction);
            int stops = 0;
            int i = originIndex;
            for (int guard = 0; guard < 40; guard++)
            {
                i = (i + direction + TokaidoRoute.Stations.Length) %
                    TokaidoRoute.Stations.Length;
                if (StopsAt(svc, i) || i == destinationIndex) stops++;
                if (i == destinationIndex) break;
            }
            summary = TokaidoRoute.Stations[originIndex].Name + " → " +
                TokaidoRoute.Stations[destinationIndex].Name + "（" +
                (direction > 0 ? "外回り" : "内回り") + "、" +
                distKm.ToString("0.0") + "km） 停車 " + stops + "駅";
        }
        else if (svc == Service.DepotIn)
        {
            originButton.text = "吹田（固定）";
            destinationButton.text = "宮原車両所 留置線（固定）";
            summary = "吹田→東淀川停車→宮原操車場へ分岐し、到着線の指定位置に停車。";
        }
        else if (svc == Service.DepotOut)
        {
            originButton.text = "宮原車両所 到着線（固定）";
            destinationButton.text = "新大阪（固定）";
            summary = "宮原操車場から出庫し、内側線へ合流して新大阪に停車。";
        }
        else if (svc == Service.TorikaiIn)
        {
            originButton.text = "吹田貨物ターミナル（固定）";
            destinationButton.text = "大阪貨物ターミナル 荷役3番線（固定）";
            summary = "吹田貨物ターミナルから大阪ターミナル線（単線・高架）を" +
                "東へ進み、大阪貨物ターミナルの荷役3番線に到着。";
        }
        else if (svc == Service.TorikaiOut)
        {
            originButton.text = "大阪貨物ターミナル 荷役3番線（固定）";
            destinationButton.text = "吹田貨物ターミナル（固定）";
            summary = "鳥飼の大阪貨物ターミナルを発車し、大阪ターミナル線を" +
                "西へ進んで吹田貨物ターミナルへ。";
        }
        else
        {
            if (originIndex == destinationIndex)
            {
                destinationIndex = originIndex >=
                    TokaidoRoute.Stations.Length - 1
                    ? originIndex - 1 : originIndex + 1;
                note += " 発駅と着駅が同じため着駅を隣駅に補正しました。";
            }
            direction = destinationIndex > originIndex ? 1 : -1;
            originButton.text = TokaidoRoute.Stations[originIndex].Name + "  ▸";
            destinationButton.text =
                TokaidoRoute.Stations[destinationIndex].Name + "  ▸";
            int stops = 0;
            for (int i = Math.Min(originIndex, destinationIndex);
                 i <= Math.Max(originIndex, destinationIndex); i++)
                if (StopsAt(svc, i) || i == originIndex ||
                    i == destinationIndex)
                    stops++;
            float distKm = Math.Abs(
                TokaidoRoute.Stations[destinationIndex].Km -
                TokaidoRoute.Stations[originIndex].Km);
            summary = TokaidoRoute.Stations[originIndex].Name + " → " +
                TokaidoRoute.Stations[destinationIndex].Name + "（" +
                (direction > 0 ? "神戸方面" : "京都方面") + "、" +
                distKm.ToString("0.0") + "km）" +
                (svc == Service.Freight
                    ? " 途中停車なし"
                    : " 停車 " + stops + "駅");
        }
        int recommended = RecommendedVehicle(svc);
        if (vehicleIndex != recommended)
            summary += "\n※通常運用は " +
                TokaidoWorld.VehicleNames[recommended] +
                " です。そのまま運転できます。";
        if (!string.IsNullOrEmpty(note)) summary += "\n" + note;
        if (!string.IsNullOrEmpty(message)) summary += "\n" + message;
        // v1.12 start diagnostic: one screenshot shows the current
        // selection, whether start is available, and the last
        // start/world failure if any.
        summary += "\n開始可否: OK（下の緑ボタン） 選択: " +
            LineNames[lineIndex] + " / " + CurrentServiceName + " / " +
            TokaidoWorld.VehicleNames[vehicleIndex];
        if (!string.IsNullOrEmpty(startError))
            summary += "\n⚠ " + startError;
        menuSummary.text = summary;
    }

    private static float LoopDistanceKm(int from, int to, int dir)
    {
        float a = TokaidoRoute.Stations[from].Km;
        float b = TokaidoRoute.Stations[to].Km;
        float d = dir > 0 ? b - a : a - b;
        while (d <= 0f) d += TokaidoRoute.LoopLengthKm;
        return d;
    }

    private void ShowMenu()
    {
        phase = Phase.Menu;
        message = "";
        if (menuRoot != null)
        {
            menuRoot.style.display = DisplayStyle.Flex;
            menuRoot.pickingMode = PickingMode.Position;
            menuRoot.BringToFront();
        }
        if (startButton != null) startButton.BringToFront();
        if (hudRoot != null)
        {
            hudRoot.style.display = DisplayStyle.None;
            hudRoot.pickingMode = PickingMode.Ignore;
        }
        if (completeRoot != null)
        {
            completeRoot.style.display = DisplayStyle.None;
            completeRoot.pickingMode = PickingMode.Ignore;
        }
        if (pickerRoot != null)
        {
            pickerRoot.style.display = DisplayStyle.None;
            pickerRoot.pickingMode = PickingMode.Ignore;
        }
        if (cabRoot != null) cabRoot.gameObject.SetActive(false);
        RefreshMenu();
    }

    // ------------------------------------------------------------------
    // Start / targets
    // ------------------------------------------------------------------
    private bool IsTorikai
    {
        get
        {
            return service == Service.TorikaiIn ||
                service == Service.TorikaiOut;
        }
    }

    private float StreamS
    {
        get
        {
            if (IsTorikai) return 32000f;
            return TokaidoRoute.IsLoop
                ? TokaidoRoute.WrapS(frontS) : frontS;
        }
    }

    // v1.12: starting must never dead-end. Any failure in the start
    // path is caught, shown on the menu, and retried once with safe
    // default selections; the menu (and its start button) always
    // comes back instead of leaving an unresponsive screen.
    private void StartGame()
    {
        try
        {
            StartGameCore();
            startError = "";
        }
        catch (Exception e)
        {
            Debug.LogError("Tokaido start failed: " + e);
            startError = "開始エラー: " + e.GetType().Name +
                " " + e.Message + "（既定の選択で再試行します）";
            try
            {
                if (TokaidoRoute.IsLoop)
                {
                    serviceIndex = 0;
                    vehicleIndex = 31;      // 323系
                    originIndex = 0;
                    destinationIndex = 0;
                }
                else
                {
                    serviceIndex = 2;       // 新快速
                    vehicleIndex = 0;       // 225系
                    originIndex = 0;        // 京都
                    destinationIndex = 32;  // 神戸
                    trackIndex = 1;         // 外側線
                }
                StartGameCore();
            }
            catch (Exception e2)
            {
                Debug.LogError("Tokaido start retry failed: " + e2);
                startError = "開始エラー: " + e2.GetType().Name +
                    " " + e2.Message;
                ShowMenu();
            }
        }
    }

    private void StartGameCore()
    {
        // Defensive clamp: a stale or corrupt saved selection must
        // never make starting impossible.
        serviceIndex = (int)TokaidoRoute.Clamp(serviceIndex, 0,
            CurrentServiceNames.Length - 1);
        vehicleIndex = (int)TokaidoRoute.Clamp(vehicleIndex, 0,
            TokaidoWorld.VehicleCount - 1);
        originIndex = (int)TokaidoRoute.Clamp(originIndex, 0,
            TokaidoRoute.Stations.Length - 1);
        destinationIndex = (int)TokaidoRoute.Clamp(destinationIndex, 0,
            TokaidoRoute.Stations.Length - 1);
        trackIndex = (int)TokaidoRoute.Clamp(trackIndex, 0, 2);
        loopDirectionIndex =
            (int)TokaidoRoute.Clamp(loopDirectionIndex, 0, 1);
        service = ServiceForIndex(serviceIndex);
        SavePrefs();
        string note;
        track = CorrectedTrack(out note);
        targets.Clear();
        targetCursor = 0;
        score = 0;
        stopsDone = 0;
        elapsed = 0f;
        realElapsed = 0f;
        speedKmh = 0f;
        powerNotch = 0;
        brakeNotch = 4;
        emergency = false;
        reverseMode = false;
        doorsOpen = false;
        dwellTimer = 0f;
        stopEvaluated = false;
        stoppedTimer = 0f;
        camSmoothInit = false;
        soundTestTimer = -1f;

        playerKind = vehicleIndex;
        int setSize = TokaidoTrainModel.SetSizeForKind(playerKind);
        int carCount;
        if (playerKind == 29 || playerKind == 30 ||
            playerKind == 34 || playerKind == 35)
            carCount = 7;               // EF210 + 14系客車6両
        else if (playerKind >= 25 && playerKind <= 28)
            carCount = 8;               // 103系 4+4
        else if (TokaidoWorld.IsFreightKind(playerKind))
            carCount = 9;
        else if (setSize > 0)
            carCount = service == Service.DepotIn ||
                service == Service.DepotOut ? 4
                : (setSize == 2 ? 6 : 8);
        else if (TokaidoRoute.IsLoop)
            carCount = 8;
        else
            carCount = service == Service.Local ? 7
                : service == Service.DepotIn ||
                  service == Service.DepotOut ? 6 : 8;
        float trainLen = carCount * TokaidoWorld.CarLength;
        float frontOffset = trainLen * 0.5f - 10f;

        bool passenger = service == Service.Local ||
            service == Service.Rapid || service == Service.SpecialRapid ||
            TokaidoRoute.IsLoop;
        if (service == Service.DepotIn)
        {
            direction = 1;
            originIndex = 13; // Suita
            frontS = TokaidoRoute.Stations[13].S + frontOffset;
            AddTarget(TokaidoRoute.Stations[14].S + frontOffset,
                "東淀川", false, true);
            AddTarget(TokaidoRoute.YardS + 170f, "宮原車両所 到着線",
                true, false);
            doorsOpen = true;
        }
        else if (service == Service.DepotOut)
        {
            direction = 1;
            frontS = TokaidoRoute.YardS + 60f;
            AddTarget(TokaidoRoute.Stations[15].S + frontOffset,
                "新大阪", true, true);
        }
        else if (service == Service.TorikaiIn)
        {
            direction = 1; // along the branch toward the terminal
            frontS = 120f;
            AddTarget(TokaidoRoute.TorikaiLength - 140f,
                "大阪貨物ターミナル 荷役3番線", true, false);
        }
        else if (service == Service.TorikaiOut)
        {
            direction = -1; // along the branch back toward Suita FT
            frontS = TokaidoRoute.TorikaiLength - 140f;
            AddTarget(140f, "吹田貨物ターミナル", true, false);
        }
        else if (TokaidoRoute.IsLoop)
        {
            direction = loopDirectionIndex == 0 ? -1 : 1;
            float originS = TokaidoRoute.Stations[originIndex].S;
            frontS = originS + direction * frontOffset;
            int n = TokaidoRoute.Stations.Length;
            int i = originIndex;
            for (int guard = 0; guard < 40; guard++)
            {
                i = (i + direction + n) % n;
                bool isDest = i == destinationIndex;
                if (!isDest && !StopsAt(service, i)) continue;
                float dist = LoopDistanceKm(originIndex, i, direction) *
                    TokaidoRoute.MetresPerKm;
                AddTarget(originS + direction * dist +
                    direction * frontOffset,
                    TokaidoRoute.Stations[i].Name, isDest, true);
                if (isDest) break;
            }
            doorsOpen = true;
        }
        else
        {
            if (originIndex == destinationIndex)
                destinationIndex = originIndex > 0 ? originIndex - 1 : 1;
            direction = destinationIndex > originIndex ? 1 : -1;
            frontS = TokaidoRoute.Stations[originIndex].S +
                direction * frontOffset;
            int i = originIndex;
            while (i != destinationIndex)
            {
                i += direction;
                bool isDest = i == destinationIndex;
                if (service == Service.Freight && !isDest) continue;
                if (!isDest && !StopsAt(service, i)) continue;
                AddTarget(TokaidoRoute.Stations[i].S +
                    direction * frontOffset,
                    TokaidoRoute.Stations[i].Name, isDest, passenger);
            }
            doorsOpen = passenger;
        }

        if (playerCars != null)
            for (int i = 0; i < playerCars.Count; i++)
                Destroy(playerCars[i].gameObject);
        playerCars = TokaidoWorld.BuildTrain(worldRoot, playerKind,
            carCount, true);
        if (interiorRoot != null) Destroy(interiorRoot.gameObject);
        interiorDoors.Clear();
        interiorDoorBaseZ.Clear();
        interiorRoot = TokaidoWorld.BuildInterior(worldRoot, playerKind,
            interiorDoors);
        for (int i = 0; i < interiorDoors.Count; i++)
            interiorDoorBaseZ.Add(interiorDoors[i].localPosition.z);
        doorAnim = doorsOpen ? 1f : 0f;
        PlacePlayerTrain();
        if (world != null) world.PrimeAround(StreamS);

        phase = Phase.Driving;
        menuRoot.style.display = DisplayStyle.None;
        menuRoot.pickingMode = PickingMode.Ignore;
        completeRoot.style.display = DisplayStyle.None;
        completeRoot.pickingMode = PickingMode.Ignore;
        pickerRoot.style.display = DisplayStyle.None;
        pickerRoot.pickingMode = PickingMode.Ignore;
        hudRoot.style.display = DisplayStyle.Flex;
        hudRoot.pickingMode = PickingMode.Position;
        hudRoot.BringToFront();
        SetMessage(doorsOpen
            ? "ドアが開いています。閉めて発車してください"
            : "ブレーキを緩めて発車してください");
        if (doorsOpen) PlayOne(chimeClip, 0.85f);
        UpdateHud(true);
    }

    private void AddTarget(float s, string label, bool final, bool passengerStop)
    {
        targets.Add(new Target
        {
            S = s, Label = label, Final = final, PassengerStop = passengerStop
        });
    }

    private Target CurrentTarget
    {
        get
        {
            return targetCursor < targets.Count ? targets[targetCursor] : null;
        }
    }

    // Track index (into AllTrackOffsets) of the player's line.
    private int PlayerTrackIndex()
    {
        if (TokaidoRoute.IsLoop) return direction > 0 ? 1 : 0;
        if (track == TrackChoice.Inner) return direction > 0 ? 1 : 2;
        if (track == TrackChoice.Outer) return direction > 0 ? 0 : 3;
        return direction > 0 ? 4 : 5;
    }

    // v1.9: at Takatsuki a stopping outer-line train uses the outer
    // platform tracks (6/1番線, lateral +/-20), at Ashiya it diverges
    // into the passing loop (待避線, +/-8.8); through trains stay on
    // the outer through lines. Returns the target lateral or NaN.
    private float StoppingTrackLateral(float s)
    {
        if (TokaidoRoute.IsLoop || track != TrackChoice.Outer)
            return float.NaN;
        int nearest = TokaidoRoute.NearestStationIndex(s);
        var layout = TokaidoRoute.LayoutFor(nearest);
        if (layout == null) return float.NaN;
        float stationS = TokaidoRoute.Stations[nearest].S;
        bool stopsHere = false;
        for (int i = 0; i < targets.Count; i++)
            if (Math.Abs(targets[i].S - stationS) < 1f &&
                targets[i].PassengerStop)
                stopsHere = true;
        if (!stopsHere) return float.NaN;
        float sign = direction > 0 ? 1f : -1f;
        if (layout.Code == "TAKATSUKI")
            return sign * 20f + TokaidoRoute.ShiftAt(stationS);
        if (layout.Code == "ASHIYA")
            return sign * 8.8f + TokaidoRoute.ShiftAt(stationS);
        return float.NaN;
    }

    // Lateral offset of the player's track on the main line.
    private float LateralAt(float s)
    {
        if (TokaidoRoute.IsLoop)
            return TokaidoRoute.TrackLateralAt(PlayerTrackIndex(), s);
        if (service == Service.DepotIn)
        {
            if (s <= 37600f) return TokaidoRoute.DownInner;
            if (s >= 38600f) return TokaidoRoute.YardLateral;
            return TokaidoWorld.DepotLeadLateral(s, true);
        }
        if (service == Service.DepotOut)
        {
            if (s <= 38700f) return TokaidoRoute.YardLateral;
            if (s >= 38980f) return TokaidoRoute.DownInner;
            return TokaidoWorld.DepotLeadLateral(s, false);
        }
        float offset = TokaidoRoute.TrackLateralAt(
            PlayerTrackIndex(), s);
        if (track == TrackChoice.Freight)
            offset += TokaidoRoute.FreightBypass(s);
        float stopLat = StoppingTrackLateral(s);
        if (!float.IsNaN(stopLat))
        {
            int nearest = TokaidoRoute.NearestStationIndex(s);
            float f = TokaidoRoute.StationZoneFactor(s,
                TokaidoRoute.Stations[nearest].S);
            offset = TokaidoRoute.Lerp(offset, stopLat, f);
        }
        return offset;
    }

    private float PlayerY(float s)
    {
        if (service == Service.DepotIn && s > 37600f)
            return TokaidoWorld.DepotLeadY(s, true);
        if (service == Service.DepotOut && s < 38980f)
            return TokaidoWorld.DepotLeadY(s, false);
        return TokaidoRoute.Elevation(s) +
            TokaidoRoute.TrackHeightAt(PlayerTrackIndex(), s);
    }

    // Player position in design metres (main line or Torikai branch).
    private Vector3 PlayerPosAt(float s)
    {
        if (IsTorikai)
        {
            float len = TokaidoRoute.TorikaiLength;
            float t = TokaidoRoute.Clamp01((s - (len - 800f)) / 500f);
            float lat = TokaidoRoute.Lerp(0f,
                TokaidoWorld.TorikaiPlayerLateral,
                TokaidoRoute.Smooth01(t));
            return TokaidoRoute.TorikaiPos(s, lat);
        }
        Vector3 p = TokaidoRoute.Pos(s, LateralAt(s));
        p.y = PlayerY(s);
        return p;
    }

    private float PlayerRollAt(float s)
    {
        if (IsTorikai) return 0f;
        if ((service == Service.DepotIn && s > 37600f) ||
            (service == Service.DepotOut && s < 38980f))
            return 0f;
        return TokaidoRoute.CantRollDeg(s);
    }

    private void PlacePlayerTrain()
    {
        if (playerCars == null) return;
        TokaidoWorld.PlaceCars(playerCars, frontS, PlayerPosAt,
            PlayerRollAt, direction, Math.Abs(speedKmh));
        // v1.5 cab fix: modelled cabs (223/225/521 Blender) show only
        // cab/lever/door/bogie groups from the driver seat so the
        // bodyshell and saloon never fragment across the view; other
        // kinds use the procedural desk with the lead car hidden.
        bool modelledCab = TokaidoTrainModel.HasModelledCab(playerKind);
        bool cab = phase == Phase.Driving && viewIndex == 0 &&
            !modelledCab;
        if (playerCars.Count > 0 &&
            playerCars[0].gameObject.activeSelf == cab)
            playerCars[0].gameObject.SetActive(!cab);
        cabRoot.gameObject.SetActive(cab);
        if (cab)
        {
            float cabS = frontS - direction * 3.4f;
            cabRoot.localPosition = PlayerPosAt(cabS);
            cabRoot.localRotation = TrackOrientation(cabS);
        }
        int mode = viewIndex == 0 ? 0 : viewIndex == 1 ? 1 : 2;
        for (int i = 0; i < playerCars.Count; i++)
        {
            var anim = playerCars[i].gameObject
                .GetComponent<TokaidoTrainCarAnim>();
            if (anim != null) anim.SetViewMode(mode);
        }
    }

    // ------------------------------------------------------------------
    // Controls
    // ------------------------------------------------------------------
    private void ChangePower(int delta)
    {
        if (phase != Phase.Driving) return;
        if (doorsOpen && delta > 0)
        {
            SetMessage("ドアが開いているため発車できません");
            return;
        }
        powerNotch = (int)TokaidoRoute.Clamp(powerNotch + delta, 0, 5);
        if (powerNotch > 0) emergency = false;
    }

    private void ChangeBrake(int delta)
    {
        if (phase != Phase.Driving) return;
        int before = brakeNotch;
        brakeNotch = (int)TokaidoRoute.Clamp(brakeNotch + delta, 0, 8);
        if (brakeNotch < before) PlayOne(brakeReleaseClip, 1f);
        else if (brakeNotch > before) PlayOne(brakeApplyClip, 0.85f);
        if (brakeNotch < 8) emergency = false;
    }

    private void EmergencyBrake()
    {
        if (phase != Phase.Driving) return;
        emergency = true;
        powerNotch = 0;
        brakeNotch = 8;
        PlayOne(brakeReleaseClip, 1f);
        SetMessage("非常ブレーキ");
    }

    private void ToggleReverse()
    {
        if (phase != Phase.Driving) return;
        if (Math.Abs(speedKmh) > 0.5f)
        {
            SetMessage("停止中のみ後退に切り替えできます");
            return;
        }
        reverseMode = !reverseMode;
        SetMessage(reverseMode ? "後退モード（行き過ぎ修正用）" : "前進モード");
    }

    private void ToggleDoors()
    {
        if (phase != Phase.Driving) return;
        if (doorsOpen)
        {
            doorsOpen = false;
            dwellTimer = 0f;
            PlayOne(bellClip, 0.95f);
            PlayOne(brakeReleaseClip, 0.9f);
            SetMessage("発車ベル。ブレーキを緩めて発車");
            Target arrived = CurrentTarget;
            if (stopEvaluated && arrived != null && arrived.PassengerStop &&
                !arrived.Final)
                AdvanceTarget();
            return;
        }
        if (Math.Abs(speedKmh) > 0.5f)
        {
            SetMessage("停止してからドアを開けてください");
            return;
        }
        Target target = CurrentTarget;
        if (target != null && target.PassengerStop &&
            Math.Abs((target.S - frontS) * direction) < 30f)
        {
            doorsOpen = true;
            dwellTimer = 12f;
            PlayOne(chimeClip, 0.95f);
            if (!stopEvaluated) EvaluateStop(target);
            if (target.Final) CompleteRun();
            else SetMessage(target.Label + " 到着。ドアを開けました");
        }
        else
        {
            SetMessage("停車位置ではありません");
        }
    }

    private void CycleView()
    {
        viewIndex = (viewIndex + 1) % ViewNames.Length;
        camSmoothInit = false;
        SavePrefs();
        SetMessage(ViewNames[viewIndex] + "視点");
        PlacePlayerTrain();
    }

    private void TogglePause()
    {
        if (phase == Phase.Driving)
        {
            phase = Phase.Paused;
            SetMessage("一時停止中");
        }
        else if (phase == Phase.Paused)
        {
            phase = Phase.Driving;
            SetMessage("運転再開");
        }
    }

    private void SetMessage(string text)
    {
        message = text;
        messageTimer = 3.2f;
        if (hudMessage != null)
        {
            hudMessage.text = text;
            hudMessage.style.display = string.IsNullOrEmpty(text)
                ? DisplayStyle.None : DisplayStyle.Flex;
        }
    }

    // ------------------------------------------------------------------
    // Main loop
    // ------------------------------------------------------------------
    private void Update()
    {
        float dt = Math.Min(Time.deltaTime, 0.05f);
        if (dt > 0.0001f)
            fpsEma = fpsEma * 0.95f + (1f / dt) * 0.05f;
        UpdateDynamicResolution(dt);
        HandleKeyboard();
        if (messageTimer > 0f)
        {
            messageTimer -= dt;
            if (messageTimer <= 0f && hudMessage != null)
            {
                hudMessage.text = "";
                hudMessage.style.display = DisplayStyle.None;
            }
        }

        if (phase == Phase.Menu || phase == Phase.Complete)
        {
            float osakaS = TokaidoRoute.IsLoop
                ? 0f : TokaidoRoute.Stations[16].S;
            // v1.12: a scenery-streaming failure must not freeze the
            // menu or block the start button; stop ticking the world
            // and surface the error on the menu instead.
            if (world != null && !worldTickFailed)
            {
                try { world.Tick(dt, osakaS); }
                catch (Exception e)
                {
                    worldTickFailed = true;
                    startError = "景色更新エラー: " +
                        e.GetType().Name + " " + e.Message;
                    Debug.LogError("Tokaido menu tick failed: " + e);
                    RefreshMenu();
                }
            }
            float t = Time.time * 0.04f;
            Vector3 centre = TokaidoRoute.Pos(osakaS, 0f);
            Vector3 camDesign = new Vector3(
                centre.x + (float)Math.Sin(t) * 240f,
                centre.y + 70f,
                centre.z + (float)Math.Cos(t) * 240f);
            cam.transform.position = camDesign * TokaidoRoute.WorldScale;
            Vector3 look = TokaidoRoute.Pos(osakaS + 160f, 0f);
            look.y += 6f;
            cam.transform.LookAt(look * TokaidoRoute.WorldScale);
            UpdateAudio(dt);
            return;
        }
        if (phase == Phase.Paused)
        {
            UpdateHud(false);
            return;
        }

        float dtSim = dt * TimeScale;
        elapsed += dtSim;
        realElapsed += dt;
        // fixed substeps: no speed/position jumps at high time
        // acceleration or frame-rate dips
        int subSteps = Math.Max(1, (int)Math.Ceiling(dtSim / 0.02f));
        float subDt = dtSim / subSteps;
        for (int i = 0; i < subSteps; i++) StepPhysics(subDt);
        PlacePlayerTrain();
        PlaceInterior(dtSim);
        if (world != null && !worldTickFailed)
        {
            try { world.Tick(dtSim, StreamS); }
            catch (Exception e)
            {
                worldTickFailed = true;
                startError = "景色更新エラー: " + e.GetType().Name +
                    " " + e.Message;
                Debug.LogError("Tokaido world tick failed: " + e);
                SetMessage("景色の更新でエラーが発生しました");
            }
        }
        UpdateSignals();
        UpdateCamera(dt);
        UpdateAudio(dt);
        hudTimer -= dt;
        if (hudTimer <= 0f)
        {
            hudTimer = 0.12f;
            UpdateHud(false);
        }
    }

    private void UpdateDynamicResolution(float dt)
    {
        resolutionTimer -= dt;
        if (resolutionTimer > 0f) return;
        resolutionTimer = 1.2f;
        float target = resolutionScale;
        if (fpsEma < 47f) target = Math.Max(0.6f, resolutionScale - 0.1f);
        else if (fpsEma > 57f) target = Math.Min(1f, resolutionScale + 0.05f);
        if (Math.Abs(target - resolutionScale) > 0.001f)
        {
            resolutionScale = target;
            ScalableBufferManager.ResizeBuffers(resolutionScale,
                resolutionScale);
        }
    }

    private void HandleKeyboard()
    {
        if (phase != Phase.Driving && phase != Phase.Paused) return;
        if (Input.GetKeyDown(KeyCode.W)) ChangePower(1);
        if (Input.GetKeyDown(KeyCode.S)) ChangePower(-1);
        if (Input.GetKeyDown(KeyCode.Z)) ChangeBrake(1);
        if (Input.GetKeyDown(KeyCode.X)) ChangeBrake(-1);
        if (Input.GetKeyDown(KeyCode.V)) CycleView();
        if (Input.GetKeyDown(KeyCode.H)) PlayOne(hornClip, 0.95f);
        if (Input.GetKeyDown(KeyCode.D)) ToggleDoors();
        if (Input.GetKeyDown(KeyCode.P)) TogglePause();
        if (Input.GetKeyDown(KeyCode.Space)) EmergencyBrake();
        if (Input.GetKeyDown(KeyCode.T))
        {
            timeScaleIndex = (timeScaleIndex + 1) % TimeScales.Length;
            SetMessage("時間加速 x" + TimeScale.ToString("0"));
            UpdateHud(true);
        }
    }

    private float SpeedLimit()
    {
        float limit;
        switch (service)
        {
            case Service.SpecialRapid: limit = 130f; break;
            case Service.Rapid: limit = 120f; break;
            case Service.Freight:
            case Service.TorikaiIn:
            case Service.TorikaiOut: limit = 95f; break;
            case Service.LoopLocal: limit = 95f; break;
            case Service.YamatojiRapid:
            case Service.KishujiRapid:
            case Service.KansaiAirportRapid:
            case Service.ChokutsuRapid: limit = 95f; break;
            default: limit = 110f; break;
        }
        // curve restriction from the real radius ahead
        float radius;
        if (IsTorikai)
        {
            float k = Math.Abs(TokaidoRoute.TorikaiCurvatureAt(
                frontS + direction * 150f));
            radius = k > 0.000001f ? 1f / k : 0f;
            limit = Math.Min(limit, 75f); // branch line speed
            float len = TokaidoRoute.TorikaiLength;
            if (frontS > len - 900f || frontS < 500f)
                limit = Math.Min(limit, 30f);
        }
        else
        {
            radius = TokaidoRoute.CurveRadius(frontS + direction * 150f);
        }
        if (radius > 0f)
        {
            if (TokaidoRoute.IsLoop)
            {
                if (radius < 350f) limit = Math.Min(limit, 55f);
                else if (radius < 500f) limit = Math.Min(limit, 70f);
                else if (radius < 700f) limit = Math.Min(limit, 85f);
            }
            else
            {
                if (radius < 450f) limit = Math.Min(limit, 65f);
                else if (radius < 600f) limit = Math.Min(limit, 80f);
                else if (radius < 800f) limit = Math.Min(limit, 95f);
                else if (radius < 1200f) limit = Math.Min(limit, 110f);
            }
        }
        if (service == Service.DepotIn || service == Service.DepotOut)
        {
            if (frontS > 37400f) limit = Math.Min(limit, 35f);
            if (frontS > TokaidoRoute.YardS - 250f &&
                service == Service.DepotIn)
                limit = Math.Min(limit, 25f);
        }
        // braking-curve approach to the next required stop
        Target target = CurrentTarget;
        if (target != null)
        {
            float dist = (target.S - frontS) * direction;
            if (dist > 0f && dist < 900f)
            {
                float approach = Math.Max(20f,
                    3.6f * (float)Math.Sqrt(1.35 * dist));
                limit = Math.Min(limit, approach);
            }
        }
        return limit;
    }

    private void StepPhysics(float dt)
    {
        float limit = SpeedLimit();
        float absSpeed = Math.Abs(speedKmh);
        if (absSpeed > limit + 12f && !emergency)
        {
            atsOverTimer += dt;
            if (atsOverTimer > 0.8f)
            {
                emergency = true;
                powerNotch = 0;
                brakeNotch = 8;
                score = Math.Max(0, score - 300);
                PlayOne(atsClip, 0.95f);
                SetMessage("ATS作動：速度超過のため非常ブレーキ (-300)");
            }
        }
        else atsOverTimer = 0f;

        float accel = 0f;
        if (!doorsOpen && powerNotch > 0 && brakeNotch == 0)
            accel += TokaidoPhysics.PowerAccelKmhPerSec(
                playerKind, powerNotch, absSpeed);
        accel -= TokaidoPhysics.BrakeDecelKmhPerSec(
            playerKind, brakeNotch, emergency);
        accel -= 0.06f + absSpeed * 0.0012f; // drag
        float dirSign = reverseMode ? -1f : 1f;
        if (!(speedKmh == 0f && accel <= 0f && powerNotch == 0))
        {
            float newSpeed = speedKmh + dirSign * accel * dt;
            if (powerNotch == 0 && brakeNotch > 0)
            {
                if ((speedKmh > 0f && newSpeed < 0f) ||
                    (speedKmh < 0f && newSpeed > 0f))
                    newSpeed = 0f;
            }
            speedKmh = TokaidoRoute.Clamp(newSpeed, -25f, 140f);
        }
        if (doorsOpen) speedKmh = 0f;
        if (dwellTimer > 0f)
        {
            dwellTimer -= dt;
            if (dwellTimer <= 0f && doorsOpen)
                SetMessage("発車時刻です。ドアを閉めてください");
        }

        float move = direction * speedKmh / 3.6f * dt; // design metres
        frontS += move;
        jointDistance += Math.Abs(move);
        if (jointDistance > 25f && absSpeed > 8f)
        {
            jointDistance = 0f;
            PlayOne(jointClip, Math.Min(0.85f, 0.25f + absSpeed / 160f));
        }
        if (!TokaidoRoute.IsLoop)
        {
            float minS = IsTorikai ? 20f : -120f;
            float maxS = IsTorikai ? TokaidoRoute.TorikaiLength + 20f
                : TokaidoRoute.TotalLength + 120f;
            frontS = TokaidoRoute.Clamp(frontS, minS, maxS);
        }

        Target target = CurrentTarget;
        if (target != null)
        {
            float dist = (target.S - frontS) * direction;
            if (!stopEvaluated && absSpeed < 0.4f &&
                Math.Abs(dist) < 30f && elapsed > 2f)
            {
                EvaluateStop(target);
                if (!target.PassengerStop && target.Final)
                {
                    stoppedTimer += dt;
                    if (stoppedTimer > 1.2f) CompleteRun();
                }
                else if (!target.PassengerStop && !target.Final)
                {
                    AdvanceTarget();
                }
                else
                {
                    SetMessage(target.Label +
                        " 停車位置です。ドアを開けてください");
                }
            }
            else if (!stopEvaluated && dist < -45f)
            {
                score = Math.Max(0, score - 250);
                SetMessage(target.Label + " を行き過ぎました (-250)" +
                    " 後退で戻れます");
                if (!target.Final) AdvanceTarget();
                else stopEvaluated = true;
            }
        }
    }

    private void EvaluateStop(Target target)
    {
        stopEvaluated = true;
        float error = (frontS - target.S) * direction;
        int points = (int)Math.Max(0f, 1000f - Math.Abs(error) * 25f);
        score += points;
        stopsDone++;
        string grade = Math.Abs(error) < 3f ? "ピッタリ停車！"
            : Math.Abs(error) < 8f ? "上手な停車"
            : Math.Abs(error) < 16f ? "停車OK" : "停車位置がずれています";
        SetMessage(target.Label + " " + grade + " 誤差 " +
            error.ToString("+0.0;-0.0") + "m (+" + points + ")");
    }

    private void AdvanceTarget()
    {
        targetCursor++;
        stopEvaluated = false;
        stoppedTimer = 0f;
        Target next = CurrentTarget;
        if (next != null)
            SetMessage("次は " + next.Label + " です");
    }

    private void CompleteRun()
    {
        if (phase == Phase.Complete) return;
        phase = Phase.Complete;
        int timeBonus = Math.Max(0, 1500 - (int)elapsed / 4);
        score += timeBonus;
        completeLabel.text = "運転終了！\n" +
            CurrentServiceName + " / " +
            TokaidoWorld.VehicleNames[playerKind] + "\n" +
            "スコア " + score + " 点（時間ボーナス +" + timeBonus + "）\n" +
            "停車 " + stopsDone + " 回 / 運転時間 " +
            ((int)elapsed / 60) + "分" + ((int)elapsed % 60) + "秒" +
            "（実時間 " + ((int)realElapsed / 60) + "分" +
            ((int)realElapsed % 60) + "秒、時間加速x" +
            TimeScale.ToString("0") + "）\n" +
            TokaidoRoute.ScaleLabel + "  " + TokaidoRoute.BuildId;
        completeRoot.style.display = DisplayStyle.Flex;
        completeRoot.pickingMode = PickingMode.Position;
        completeRoot.BringToFront();
        PlayOne(chimeClip, 0.95f);
    }

    private void UpdateSignals()
    {
        Target target = CurrentTarget;
        int aspect = 2;
        if (target != null && !IsTorikai)
        {
            float dist = (target.S - frontS) * direction;
            // v1.6: home/departure aspect from the stopping
            // approach: red only at the stop point itself, yellow
            // (caution, 55 km/h) on the braking approach, else green
            if (dist < 40f) aspect = 0;
            else if (dist < 700f) aspect = 1;
        }
        world.UpdateSignals(StreamS, IsTorikai ? 1 : direction, aspect);
    }

    private void PlaceInterior(float dt)
    {
        if (interiorRoot == null || playerCars == null ||
            playerCars.Count < 2)
            return;
        bool modelledCab = TokaidoTrainModel.HasModelledCab(playerKind);
        bool show = phase == Phase.Driving && viewIndex == 1 &&
            !modelledCab;
        if (interiorRoot.gameObject.activeSelf != show)
            interiorRoot.gameObject.SetActive(show);
        if (playerCars[1].gameObject.activeSelf == show)
            playerCars[1].gameObject.SetActive(!show);
        float centreS = frontS - direction *
            (TokaidoWorld.CarLength * 1.5f);
        interiorRoot.localPosition = PlayerPosAt(centreS);
        interiorRoot.localRotation = TrackOrientation(centreS);
        float goal = doorsOpen ? 1f : 0f;
        doorAnim += TokaidoRoute.Clamp(goal - doorAnim, -dt * 1.6f, dt * 1.6f);
        // Blender-model mechanisms: door leaves slide on every car,
        // pantograph stays raised, cab levers/needles follow controls
        for (int i = 0; i < playerCars.Count; i++)
        {
            var anim = playerCars[i].gameObject.GetComponent<TokaidoTrainCarAnim>();
            if (anim == null) continue;
            anim.SetDoors(doorAnim);
            if (i == 0)
                anim.SetCab(powerNotch, brakeNotch,
                    direction > 0 ? 1f : -1f, speedKmh);
        }
        for (int i = 0; i < interiorDoors.Count; i++)
        {
            Vector3 lp = interiorDoors[i].localPosition;
            float slide = (i % 2 == 0 ? -1f : 1f) * doorAnim * 0.58f;
            lp.z = interiorDoorBaseZ[i] + slide;
            interiorDoors[i].localPosition = lp;
        }
        if (speedNeedle != null)
        {
            float angle = 125f - Math.Abs(speedKmh) / 140f * 250f;
            speedNeedle.localRotation = Quaternion.Euler(0f, 0f, angle);
        }
        if (wiper != null)
        {
            float sweep = (float)Math.Sin(Time.time * 1.7f) * 38f;
            wiper.localRotation = Quaternion.Euler(0f, 0f, sweep);
        }
    }

    private Quaternion TrackOrientation(float centreS)
    {
        float bogie = TokaidoWorld.CarLength * 0.34f;
        Vector3 pf = PlayerPosAt(centreS + direction * bogie);
        Vector3 pr = PlayerPosAt(centreS - direction * bogie);
        Vector3 forward = TokaidoRoute.Normalize(pf - pr);
        float roll = PlayerRollAt(centreS) * 0.85f;
        Vector3 up = Quaternion.AngleAxis(
            direction > 0 ? roll : -roll, forward) * Vector3.up;
        return Quaternion.LookRotation(forward, up);
    }

    private void LookCam(Vector3 posDesign, Vector3 lookDesign,
        float centreS)
    {
        cam.transform.position = posDesign * TokaidoRoute.WorldScale;
        Vector3 dir = TokaidoRoute.Normalize(lookDesign - posDesign);
        float roll = PlayerRollAt(centreS) * 0.7f;
        Vector3 up = Quaternion.AngleAxis(
            direction > 0 ? roll : -roll, dir) * Vector3.up;
        cam.transform.rotation = Quaternion.LookRotation(dir, up);
    }

    // v1.5 shake: the old camera bob was 5 cm at 3.7 Hz from wall
    // time, independent of the carbody vibration, so the cab interior
    // swam against the camera. Now: millimetre-scale, distance-based
    // (25 m rail joints + slow lateral sway), scaled by the shake
    // setting (weak default). Cant roll / grade pitch are untouched.
    public static float ShakeAmplitudeMetres(float speedKmh, int shakeIdx)
    {
        float speedFactor = Math.Min(1f, Math.Abs(speedKmh) / 100f);
        return 0.008f * ShakeScales[
            (int)TokaidoRoute.Clamp(shakeIdx, 0, 2)] * speedFactor;
    }

    private void UpdateCamera(float dt)
    {
        float amp = ShakeAmplitudeMetres(speedKmh, shakeIndex);
        float jointPhase = frontS * (float)(2.0 * Math.PI / 25.0);
        float swayPhase = frontS * (float)(2.0 * Math.PI / 95.0);
        float shakeY = (float)Math.Sin(jointPhase) * amp;
        float shakeLat = (float)Math.Sin(swayPhase) * amp * 1.4f;
        Vector3 pos;
        Vector3 look;
        if (viewIndex == 0 &&
            TokaidoTrainModel.HasModelledCab(playerKind))
        {
            // cab: Blender cab eye, pulled slightly back/up/inboard so
            // the desk, monitors and window pillars frame the view
            // instead of clipping through it (v1.3 screenshot issue)
            cam.fieldOfView = 52f;
            Vector3 eye = TokaidoTrainModel.CabEyeForKind(playerKind);
            // driver eye: keep the modelled seat position, only a
            // small pull-back so pillars frame rather than clip
            eye = new Vector3(eye.x * 0.86f, eye.y + 0.08f,
                eye.z - 0.42f);
            float centreS = frontS - direction *
                (TokaidoWorld.CarLength * 0.5f);
            Quaternion rot = TrackOrientation(centreS);
            pos = PlayerPosAt(centreS) + rot * eye;
            pos.y += shakeY;
            pos += RightAt(centreS) * shakeLat;
            look = pos + rot * new Vector3(0f, -0.85f, 30f);
            LookCam(pos, look, centreS);
        }
        else if (viewIndex == 1 &&
            TokaidoTrainModel.HasModelledCab(playerKind))
        {
            // passenger: eye from the Blender saloon camera, second car
            cam.fieldOfView = 50f;
            Vector3 eye =
                TokaidoTrainModel.PassengerEyeForKind(playerKind);
            float centreS = frontS - direction *
                (TokaidoWorld.CarLength * 1.5f);
            Quaternion rot = TrackOrientation(centreS);
            pos = PlayerPosAt(centreS) + rot * eye;
            pos.y += shakeY * 0.6f;
            look = pos + rot * new Vector3(-eye.x * 0.45f, -0.3f, 24f);
            LookCam(pos, look, centreS);
        }
        else if (viewIndex == 0)
        {
            // cab: driver eye behind the desk, clear of the pillars
            cam.fieldOfView = 52f;
            float eyeS = frontS - direction * 1.9f;
            pos = PlayerPosAt(eyeS);
            pos += RightAt(eyeS) * (-0.62f * direction);
            pos.y += 2.68f + shakeY;
            float lookS = frontS + direction * 160f;
            look = PlayerPosAt(lookS);
            look.y += 1.95f;
            LookCam(pos, look, eyeS);
        }
        else if (viewIndex == 1)
        {
            // passenger: aisle-side seat in the second car, clear of
            // seats, luggage racks and standing passengers
            cam.fieldOfView = 50f;
            float eyeS = frontS - direction *
                (TokaidoWorld.CarLength * 1.5f - 2f);
            float side = direction > 0 ? 0.55f : -0.55f;
            pos = PlayerPosAt(eyeS);
            pos += RightAt(eyeS) * side;
            pos.y += 2.28f + shakeY * 0.6f;
            float lookS = eyeS + direction * 60f;
            look = PlayerPosAt(lookS);
            look += RightAt(lookS) * side * 6f;
            look.y += 1.8f;
            LookCam(pos, look, eyeS);
        }
        else if (viewIndex == 2)
        {
            // external chase: train centred, camera behind/above with
            // enough clearance that buildings (facades >=45 m) and
            // portals never fill the frame
            cam.fieldOfView = 50f;
            float trainLen = (playerCars != null ? playerCars.Count : 8) *
                TokaidoWorld.CarLength;
            float centreS = frontS - direction * trainLen * 0.42f;
            float backS = centreS - direction * 54f;
            float sideOff = direction > 0 ? 17f : -17f;
            if (!IsTorikai && LateralAt(centreS) < -30f) sideOff = 20f;
            pos = PlayerPosAt(backS);
            pos += RightAt(backS) * sideOff;
            pos.y += 16f;
            if (!camSmoothInit)
            {
                camPosSmooth = pos;
                camSmoothInit = true;
            }
            float k = Math.Min(1f, dt * 4.5f);
            camPosSmooth = new Vector3(
                camPosSmooth.x + (pos.x - camPosSmooth.x) * k,
                camPosSmooth.y + (pos.y - camPosSmooth.y) * k,
                camPosSmooth.z + (pos.z - camPosSmooth.z) * k);
            float lookS = centreS + direction * 16f;
            look = PlayerPosAt(lookS);
            look.y += 2.4f;
            LookCam(camPosSmooth, look, centreS);
        }
        else
        {
            // front展望: just above the cab roof
            cam.fieldOfView = 50f;
            float eyeS = frontS + direction * 2.4f;
            pos = PlayerPosAt(eyeS);
            pos.y += 4.5f + shakeY;
            float lookS = frontS + direction * 180f;
            look = PlayerPosAt(lookS);
            look.y += 1.8f;
            LookCam(pos, look, eyeS);
        }
    }

    private Vector3 RightAt(float s)
    {
        Vector3 a = PlayerPosAt(s);
        Vector3 b = PlayerPosAt(s + direction * 10f);
        Vector3 fwd = TokaidoRoute.Normalize(b - a);
        return TokaidoRoute.Normalize(new Vector3(fwd.z, 0f, -fwd.x)) *
            (direction > 0 ? 1f : -1f);
    }

    private void UpdateHud(bool force)
    {
        if (hudTop == null) return;
        Target target = CurrentTarget;
        float limit = SpeedLimit();
        string nextText = target == null ? "運転終了"
            : "次: " + target.Label + " あと " +
              Math.Max(0f, (target.S - frontS) * direction).ToString("0") + "m";
        hudTop.text = Math.Abs(speedKmh).ToString("0") + " km/h   制限 " +
            limit.ToString("0") + "   時間加速x" +
            TimeScale.ToString("0") + "   " + nextText +
            (doorsOpen ? "   ドア開" : "");
        if (viewButton != null)
            viewButton.text = "視点: " + ViewNames[viewIndex];
        if (hudTimeScaleButton != null)
            hudTimeScaleButton.text = "時間加速 x" + TimeScale.ToString("0");

        string placeText;
        string gradeText;
        if (IsTorikai)
        {
            placeText = "大阪ターミナル線（吹田貨物〜大阪貨物 " +
                (frontS / 1000f).ToString("0.0") + "km地点）";
            float k = Math.Abs(TokaidoRoute.TorikaiCurvatureAt(frontS));
            gradeText = k > 0.000001f
                ? "  R" + (1f / k).ToString("0") : "  直線";
        }
        else
        {
            int nearest = TokaidoRoute.NearestStationIndex(frontS);
            var nearLayout = TokaidoRoute.LayoutFor(nearest);
            int trackNo = 0;
            if (nearLayout != null)
            {
                if (TokaidoRoute.IsLoop)
                    // DownNo = inner circle, UpNo = outer circle;
                    // km-increasing travel is the outer circle
                    trackNo = direction > 0 ? nearLayout.UpNo
                        : nearLayout.DownNo;
                else if (track == TrackChoice.Outer)
                    trackNo = direction > 0 ? nearLayout.DownOuterNo
                        : nearLayout.UpOuterNo;
                else
                    trackNo = direction > 0 ? nearLayout.DownNo
                        : nearLayout.UpNo;
            }
            placeText = "付近: " +
                TokaidoRoute.LayoutSummary(nearest) +
                (trackNo > 0 ? " " + trackNo + "番線" : "") +
                "（" + TokaidoRoute.Stations[nearest].Landmark + "）";
            float grade = TokaidoRoute.GradePermille(frontS) * direction;
            float radius = TokaidoRoute.CurveRadius(frontS);
            gradeText = "  標高 " +
                TokaidoRoute.Altitude(frontS).ToString("0") + "m " +
                TokaidoMapData.StructureFormName(frontS) +
                " 他路線" + TokaidoMapData.OtherRailCount + "線区" +
                "  勾配 " + (grade >= 0f ? "+" : "") +
                grade.ToString("0.0") + "‰ カント " +
                TokaidoRoute.CantMm(frontS).ToString("0") + "mm" +
                (radius > 0f ? " R" + radius.ToString("0") : " 直線");
        }
        hudInfo.text = CurrentServiceName + " / " +
            TokaidoWorld.VehicleNames[playerKind] + " / " +
            (IsTorikai ? "貨物支線"
                : TokaidoRoute.IsLoop
                    ? (direction > 0 ? "外回り" : "内回り")
                    : TrackNames[(int)track]) + " / " +
            ViewNames[viewIndex] + "視点  " + placeText + gradeText +
            "  スコア " + score + "  FPS " + fpsEma.ToString("0") +
            "  " + (world != null ? world.PackDiagnostic : "") +
            "  " + ExposureDiag() + "  " + AudioDiag() +
            "  " + TokaidoRoute.BuildId;
        powerLabel.text = "マスコン P" + powerNotch +
            (reverseMode ? "（後退）" : "");
        brakeLabel.text = emergency ? "非常ブレーキ" : "ブレーキ B" + brakeNotch;
    }
}

// Pure speed/physics conversions, shared by the game and the local
// validation test so the numbers the player feels are the numbers
// that are checked. All distances are design metres (= real metres);
// the world root renders them at 1/4, which does not change timing:
// at time acceleration 1x and a displayed 100 km/h the train covers
// 1000 design metres in exactly 36 wall-clock seconds.
public static class TokaidoPhysics
{
    // Design metres travelled in one wall-clock second.
    public static float MetresPerWallSecond(float speedKmh, float timeScale)
    {
        return speedKmh / 3.6f * timeScale;
    }

    // Wall-clock seconds to cover a design distance at a displayed
    // speed and time acceleration.
    public static float WallSecondsFor(float metres, float speedKmh,
        float timeScale)
    {
        float rate = MetresPerWallSecond(speedKmh, timeScale);
        return rate > 0.0001f ? metres / rate : float.MaxValue;
    }

    // Starting acceleration at full power, km/h per second, by kind
    // (223/225/321/207系 about 2.5, 221系 2.1, 521系 2.0, limited
    // express 1.6-2.0, diesel 1.5, freight locos 0.8-1.1).
    public static float StartAccelKmhPerSec(int kind)
    {
        switch (kind)
        {
            case 0: case 1: case 3: case 4: return 2.5f;   // 225/321/207/223
            case 5: return 2.1f;                            // 221
            case 22: case 23: return 2.0f;                  // 521
            case 6: case 7: case 8: case 9: case 10:
            case 11: case 17: case 19: case 21: return 1.8f; // limited exp.
            case 12: return 1.7f;                           // HOT7000
            case 18: return 1.5f;                           // キハ189
            case 20: return 1.6f;                           // M250
            case 2: case 13: case 14: return 0.95f;         // EF210/EF66/EF510
            case 15: case 16: return 1.1f;                  // HD300/DD200
            case 24: return 2.5f;                           // 223-2000
            case 25: case 26: case 27: case 28: return 1.9f; // 103
            case 29: case 30: return 1.0f;                  // EF210+14系
            case 31: return 2.5f;                           // 323
            default: return 2.2f;
        }
    }

    // Power acceleration for a notch (1..5) at a speed: full starting
    // acceleration up to about 55 km/h, then tapering as tractive
    // effort falls, like a real VVVF EMU.
    public static float PowerAccelKmhPerSec(int kind, int notch,
        float absSpeedKmh)
    {
        if (notch <= 0) return 0f;
        float taper = 1f;
        if (absSpeedKmh > 55f)
            taper = Math.Max(0.32f, 1f - (absSpeedKmh - 55f) / 210f);
        return StartAccelKmhPerSec(kind) * (notch / 5f) * taper;
    }

    // Service brake deceleration: B8 is about 3.5 km/h/s on an EMU
    // (real full-service rate), less on a freight train; emergency
    // about 4.5 km/h/s.
    public static float BrakeDecelKmhPerSec(int kind, int brakeNotch,
        bool emergency)
    {
        bool freight = kind == 2 || kind == 13 || kind == 14 ||
            kind == 15 || kind == 16 || kind == 20 ||
            kind == 29 || kind == 30;
        if (emergency) return freight ? 3.2f : 4.5f;
        if (brakeNotch <= 0) return 0f;
        float full = freight ? 2.4f : 3.5f;
        return full * brakeNotch / 8f;
    }
}
