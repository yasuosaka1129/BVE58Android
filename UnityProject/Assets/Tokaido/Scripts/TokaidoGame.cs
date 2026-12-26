using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

// Tokaido Line Kyoto-Kobe driving simulation (Unity, Android).
// Services: local / rapid / special rapid / freight / Miyara depot in & out.
// Tracks: inner, outer and freight lines, auto-corrected to the real
// operating pattern with an on-screen note when a combination is changed.
public sealed class TokaidoGame : MonoBehaviour
{
    private enum Service { Local, Rapid, SpecialRapid, Freight, DepotIn, DepotOut, TorikaiIn, TorikaiOut }
    private enum TrackChoice { Inner, Outer, Freight }
    private enum Phase { Menu, Driving, Paused, Complete }

    private static Color C(float r, float g, float b)
    {
        return TokaidoRoute.C(r, g, b);
    }

    private static readonly string[] ServiceNames =
        { "普通", "快速", "新快速", "貨物列車", "宮原入庫", "宮原出庫",
          "鳥飼へ（大阪貨物ターミナル）", "鳥飼→吹田貨物ターミナル" };
    private static readonly string[] TrackNames =
        { "内側線", "外側線", "貨物線" };
    private static readonly string[] QualityNames =
        { "軽い（影なし）", "標準（影あり）", "きれい（影・遠景）" };
    private static readonly string[] TimeNames = { "昼", "夕方", "夜" };
    private static readonly string[] ViewNames =
        { "運転台", "客室", "外部", "前面展望" };

    // Menu selections
    private int serviceIndex = 2;       // special rapid
    private int trackIndex = 1;         // outer
    private int originIndex = 0;        // Kyoto
    private int destinationIndex = 32;  // Kobe
    private int direction = 1;          // derived from origin/destination
    private int qualityIndex = 2; // Snapdragon 8s Gen 4: high default
    private int timeIndex = 0;

    private Phase phase = Phase.Menu;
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

    // Driving state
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
    private List<int> stopStations = new List<int>();
    private int stopCursor;
    private float targetStopS;
    private bool targetIsFinal;
    private bool stopEvaluated;
    private int score;
    private int stopsDone;
    private float elapsed;
    private float atsOverTimer;
    private float jointDistance;
    private string message = "";
    private float messageTimer;
    private float hudTimer;
    private float fpsEma = 60f;
    private Vector3 camPosSmooth;
    private bool camSmoothInit;
    private float accelKmhPerSec;
    private float prevSpeedKmh;
    private Button viewButton;

    // Audio
    private AudioSource motorSource;
    private AudioSource rollingSource;
    private AudioSource oneShotSource;
    private AudioClip hornClip, chimeClip, bellClip, jointClip, hissClip;
    private AudioClip atsClip;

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
    private VisualElement pickerRoot;
    private Label pickerTitle;
    private bool pickerForOrigin;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        var root = new GameObject("TokaidoGame");
        DontDestroyOnLoad(root);
        root.AddComponent<TokaidoGame>();
    }

    private void Awake()
    {
        Screen.orientation = ScreenOrientation.LandscapeLeft;
        Application.targetFrameRate = 60;
        BuildCameraAndLight();
        world = gameObject.AddComponent<TokaidoWorld>();
        world.Initialize(ViewDistanceForQuality());
        BuildCabInterior();
        BuildAudio();
        BuildUi();
        ApplyQuality();
        ApplyTimeOfDay();
        ShowMenu();
        // Menu backdrop: Osaka station area.
        float osakaS = TokaidoRoute.Stations[16].S;
        world.PrimeAround(osakaS);
        frontS = osakaS;
    }

    private float ViewDistanceForQuality()
    {
        return qualityIndex == 0 ? 700f : (qualityIndex == 1 ? 1150f : 1750f);
    }

    private void BuildCameraAndLight()
    {
        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        camGo.transform.SetParent(transform, false);
        cam = camGo.AddComponent<Camera>();
        cam.fieldOfView = 58f;
        cam.nearClipPlane = 0.12f;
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
        if (world != null) world.SetViewDistance(ViewDistanceForQuality());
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
            sun.intensity = 1.45f;
            cam.backgroundColor = TokaidoRoute.C(0.52f, 0.71f, 0.9f);
            RenderSettings.fogColor = TokaidoRoute.C(0.68f, 0.79f, 0.9f);
            RenderSettings.fogStartDistance = 420f;
            RenderSettings.fogEndDistance = 1900f;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = TokaidoRoute.C(0.42f, 0.46f, 0.52f);
            TokaidoMaterials.SetEmissionScale(0.55f);
        }
        else if (timeIndex == 1)
        {
            sun.transform.rotation = Quaternion.Euler(13f, -74f, 0f);
            sun.color = TokaidoRoute.C(1f, 0.62f, 0.36f);
            sun.intensity = 1.05f;
            cam.backgroundColor = TokaidoRoute.C(0.96f, 0.62f, 0.42f);
            RenderSettings.fogColor = TokaidoRoute.C(0.94f, 0.68f, 0.5f);
            RenderSettings.fogStartDistance = 320f;
            RenderSettings.fogEndDistance = 1500f;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = TokaidoRoute.C(0.5f, 0.42f, 0.4f);
            TokaidoMaterials.SetEmissionScale(1.25f);
        }
        else
        {
            sun.transform.rotation = Quaternion.Euler(38f, 120f, 0f);
            sun.color = TokaidoRoute.C(0.55f, 0.65f, 0.9f);
            sun.intensity = 0.32f;
            cam.backgroundColor = TokaidoRoute.C(0.03f, 0.05f, 0.1f);
            RenderSettings.fogColor = TokaidoRoute.C(0.05f, 0.07f, 0.12f);
            RenderSettings.fogStartDistance = 220f;
            RenderSettings.fogEndDistance = 1100f;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = TokaidoRoute.C(0.16f, 0.19f, 0.26f);
            TokaidoMaterials.SetEmissionScale(2.3f);
        }
    }

    private void BuildCabInterior()
    {
        cabRoot = new GameObject("CabInterior").transform;
        cabRoot.SetParent(transform, false);
        var matte = new TokaidoMeshBuilder();
        var emissive = new TokaidoMeshBuilder();
        var glass = new TokaidoMeshBuilder();
        Color desk = TokaidoRoute.C(0.16f, 0.18f, 0.2f);
        // dashboard, pillars, ceiling, side walls with windows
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
            // mascon / brake handles
            matte.Box(new Vector3(side == 0 ? 0.85f : -0.85f, 2.05f, 1.95f),
                new Vector3(0.34f, 0.5f, 0.9f), 0f, desk);
            emissive.Box(new Vector3(side == 0 ? 0.85f : -0.85f, 2.34f, 1.8f),
                new Vector3(0.2f, 0.12f, 0.5f), 0f,
                side == 0 ? TokaidoRoute.C(0.2f, 0.85f, 0.4f)
                          : TokaidoRoute.C(0.95f, 0.3f, 0.2f));
        }
        matte.Box(new Vector3(0f, 3.28f, 3.0f), new Vector3(0.24f, 0.75f, 0.3f),
            0f, desk);
        // instrument screens
        emissive.Box(new Vector3(-0.55f, 2.28f, 2.82f),
            new Vector3(0.85f, 0.55f, 0.08f), 0f, TokaidoRoute.C(0.15f, 0.5f, 0.75f));
        emissive.Box(new Vector3(0.55f, 2.28f, 2.82f),
            new Vector3(0.85f, 0.55f, 0.08f), 0f, TokaidoRoute.C(0.2f, 0.75f, 0.45f));
        emissive.Box(new Vector3(0f, 3.32f, 2.95f),
            new Vector3(1.3f, 0.34f, 0.08f), 0f, TokaidoRoute.C(1f, 0.66f, 0.2f));
        // speedometer dial + ATS lamp row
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
        // moving speedometer needle and windshield wiper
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
    // Audio (all synthesised; no external files)
    // ------------------------------------------------------------------
    private void BuildAudio()
    {
        motorSource = gameObject.AddComponent<AudioSource>();
        rollingSource = gameObject.AddComponent<AudioSource>();
        oneShotSource = gameObject.AddComponent<AudioSource>();
        motorSource.loop = true;
        rollingSource.loop = true;
        motorSource.playOnAwake = false;
        rollingSource.playOnAwake = false;
        oneShotSource.playOnAwake = false;

        hornClip = MakeClip("Horn", 1.4f, delegate(float t)
        {
            float env = Math.Min(1f, t * 14f) *
                Math.Min(1f, Math.Max(0f, (1.4f - t) * 5f));
            return env * 0.34f * (float)(
                Math.Sin(2 * Math.PI * 370 * t) * 0.6 +
                Math.Sin(2 * Math.PI * 466 * t) * 0.4 +
                Math.Sin(2 * Math.PI * 740 * t) * 0.18);
        });
        chimeClip = MakeClip("DoorChime", 1.1f, delegate(float t)
        {
            float f = t < 0.45f ? 784f : 587f;
            float local = t < 0.45f ? t : t - 0.45f;
            float env = (float)Math.Exp(-local * 4.5);
            return env * 0.32f * (float)Math.Sin(2 * Math.PI * f * t);
        });
        bellClip = MakeClip("DepartureBell", 1.6f, delegate(float t)
        {
            float env = (float)Math.Exp(-(t % 0.4f) * 9.0);
            return env * 0.26f * (float)(
                Math.Sin(2 * Math.PI * 1318 * t) * 0.7 +
                Math.Sin(2 * Math.PI * 1975 * t) * 0.3);
        });
        jointClip = MakeClip("Joint", 0.22f, delegate(float t)
        {
            float env = (float)Math.Exp(-t * 26.0) +
                0.7f * (float)Math.Exp(-Math.Abs(t - 0.09f) * 40.0);
            return env * 0.3f * (float)Math.Sin(2 * Math.PI * 92 * t);
        });
        hissClip = MakeClip("BrakeHiss", 0.7f, delegate(float t)
        {
            float env = (float)Math.Exp(-t * 5.0);
            double n = Math.Sin(t * 91357.0) * Math.Sin(t * 51739.0);
            return env * 0.14f * (float)n;
        });
        atsClip = MakeClip("AtsBell", 0.5f, delegate(float t)
        {
            float env = (float)Math.Exp(-(t % 0.16f) * 16.0);
            return env * 0.24f * (float)Math.Sin(2 * Math.PI * 1568 * t);
        });
        motorSource.clip = MakeClip("Motor", 1f, delegate(float t)
        {
            double ph = 2 * Math.PI * 82 * t;
            return 0.2f * (float)(Math.Sin(ph) * 0.65 +
                Math.Sin(ph * 2) * 0.25 + Math.Sin(ph * 3) * 0.12);
        });
        float noiseState = 0f;
        var rng = new TokaidoRoute.Rng(99);
        rollingSource.clip = MakeClip("Rolling", 2f, delegate(float t)
        {
            float white = rng.Next() * 2f - 1f;
            noiseState += (white - noiseState) * 0.16f;
            return noiseState * 0.55f;
        });
        motorSource.volume = 0f;
        rollingSource.volume = 0f;
        motorSource.Play();
        rollingSource.Play();
    }

    private static AudioClip MakeClip(string name, float seconds,
        Func<float, float> sample)
    {
        int rate = 22050;
        int count = (int)(seconds * rate);
        var data = new float[count];
        for (int i = 0; i < count; i++)
        {
            float v = sample(i / (float)rate);
            data[i] = TokaidoRoute.Clamp(v, -0.95f, 0.95f);
        }
        AudioClip clip = AudioClip.Create(name, count, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private void PlayOne(AudioClip clip, float volume)
    {
        if (clip == null || oneShotSource == null) return;
        oneShotSource.volume = volume;
        oneShotSource.PlayOneShot(clip);
    }

    // ------------------------------------------------------------------
    // UI construction
    // ------------------------------------------------------------------
    private sealed class Target
    {
        public float S;
        public string Label;
        public bool Final;
        public bool PassengerStop;
    }
    private readonly List<Target> targets = new List<Target>();
    private int targetCursor;
    private bool reverseMode;
    private float stoppedTimer;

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
        menuRoot = new VisualElement();
        Absolute(menuRoot, 2f, 2f, 62f, 96f);
        menuRoot.style.backgroundColor = new Color(0.05f, 0.09f, 0.14f, 0.88f);
        menuRoot.style.paddingLeft = 18;
        menuRoot.style.paddingRight = 18;
        menuRoot.style.paddingTop = 14;
        menuRoot.style.paddingBottom = 14;
        menuRoot.style.flexDirection = FlexDirection.Column;
        root.Add(menuRoot);

        Label title = BveRuntimeUiToolkit.CreateLabel(
            "東海道線 京都〜神戸 運転シミュレーション", 34, true);
        menuRoot.Add(title);
        Label sub = BveRuntimeUiToolkit.CreateLabel(
            TokaidoRoute.BuildId + "  Unity版・影あり  距離は圧縮表示", 17);
        menuRoot.Add(sub);

        var scroll = new ScrollView();
        scroll.style.flexGrow = 1;
        menuRoot.Add(scroll);
        VisualElement body = new VisualElement();
        body.style.flexDirection = FlexDirection.Column;
        scroll.Add(body);

        serviceButton = MenuRow(body, "種別・シナリオ", delegate
        {
            serviceIndex = (serviceIndex + 1) % ServiceNames.Length;
            vehicleIndex = RecommendedVehicle((Service)serviceIndex);
            RefreshMenu();
        });
        vehicleButton = MenuRow(body, "車両形式", delegate
        {
            vehicleIndex = (vehicleIndex + 1) % TokaidoWorld.VehicleCount;
            RefreshMenu();
        });
        originButton = MenuRow(body, "発駅", delegate { OpenPicker(true); });
        destinationButton = MenuRow(body, "着駅", delegate { OpenPicker(false); });
        trackButton = MenuRow(body, "使用線", delegate
        {
            trackIndex = (trackIndex + 1) % TrackNames.Length;
            RefreshMenu();
        });
        qualityButton = MenuRow(body, "画質", delegate
        {
            qualityIndex = (qualityIndex + 1) % QualityNames.Length;
            ApplyQuality();
            RefreshMenu();
        });
        timeButton = MenuRow(body, "時間帯", delegate
        {
            timeIndex = (timeIndex + 1) % TimeNames.Length;
            ApplyTimeOfDay();
            RefreshMenu();
        });

        menuSummary = BveRuntimeUiToolkit.CreateLabel("", 19);
        menuSummary.style.whiteSpace = WhiteSpace.Normal;
        body.Add(menuSummary);

        Label how = BveRuntimeUiToolkit.CreateLabel(
            "操作: 右下ブレーキを緩め、左下マスコンで加速。停車駅では" +
            "停止後に「ドア」を開け、発車ベル後に閉めて発車。" +
            "制限速度を超えるとATSが非常ブレーキをかけます。" +
            "視点ボタンで運転台/前面展望/外部/車内を切替。" +
            "貨物・入庫・鳥飼シナリオは指定位置に停車すると完了です。", 18);
        how.style.whiteSpace = WhiteSpace.Normal;
        body.Add(how);
        Label credit = BveRuntimeUiToolkit.CreateLabel(
            "参照: JR西日本公式情報、Googleマップ（建物・河川・高架配置）、" +
            "配線略図.net 東海道本線（米原〜神戸）、OpenStreetMap。" +
            "地図画像の複製はしていません。", 15);
        credit.style.whiteSpace = WhiteSpace.Normal;
        body.Add(credit);

        Button start = BigButton(menuRoot, "▶ 運転開始", StartGame);
        start.style.minHeight = 92;
        start.style.fontSize = 30;
        start.style.backgroundColor = new Color(0.08f, 0.48f, 0.28f, 1f);
    }

    private Button MenuRow(VisualElement parent, string label, Action onClick)
    {
        VisualElement row = new VisualElement();
        row.style.flexDirection = FlexDirection.Row;
        row.style.alignItems = Align.Center;
        parent.Add(row);
        Label l = BveRuntimeUiToolkit.CreateLabel(label, 21, true);
        l.style.width = new Length(30f, LengthUnit.Percent);
        row.Add(l);
        Button b = BveRuntimeUiToolkit.CreateSettingsButton("", onClick);
        b.style.flexGrow = 1;
        b.style.minHeight = 64;
        b.style.fontSize = 23;
        row.Add(b);
        return b;
    }

    private void BuildPicker(VisualElement root)
    {
        pickerRoot = new VisualElement();
        Absolute(pickerRoot, 7f, 4f, 86f, 92f);
        pickerRoot.style.backgroundColor = new Color(0.04f, 0.08f, 0.13f, 0.96f);
        pickerRoot.style.paddingLeft = 16;
        pickerRoot.style.paddingRight = 16;
        pickerRoot.style.paddingTop = 12;
        pickerRoot.style.paddingBottom = 12;
        pickerRoot.style.flexDirection = FlexDirection.Column;
        pickerRoot.style.display = DisplayStyle.None;
        root.Add(pickerRoot);
        pickerTitle = BveRuntimeUiToolkit.CreateLabel("駅を選んでください", 28, true);
        pickerRoot.Add(pickerTitle);
        Label note = BveRuntimeUiToolkit.CreateLabel(
            "●=この種別が停車  ○=通過（発駅・着駅に選ぶと停車扱い）", 17);
        pickerRoot.Add(note);
        var scroll = new ScrollView();
        scroll.name = "PickerScroll";
        scroll.style.flexGrow = 1;
        pickerRoot.Add(scroll);
        Button close = BigButton(pickerRoot, "閉じる", delegate
        {
            pickerRoot.style.display = DisplayStyle.None;
        });
        close.style.minHeight = 64;
    }

    private void OpenPicker(bool forOrigin)
    {
        if (serviceIndex >= (int)Service.DepotIn)
        {
            message = "このシナリオは発着が固定です";
            RefreshMenu();
            return;
        }
        pickerForOrigin = forOrigin;
        pickerTitle.text = forOrigin ? "発駅を選んでください" : "着駅を選んでください";
        ScrollView scroll = pickerRoot.Q<ScrollView>("PickerScroll");
        scroll.Clear();
        for (int i = 0; i < TokaidoRoute.Stations.Length; i++)
        {
            int idx = i;
            TokaidoRoute.Station st = TokaidoRoute.Stations[i];
            string mark = StopsAt((Service)serviceIndex, i) ? "●" : "○";
            string text = mark + " " + st.Name + "  (" +
                st.Km.ToString("0.0") + "km)  " + st.Landmark;
            Button b = BveRuntimeUiToolkit.CreateSettingsButton(text, delegate
            {
                if (pickerForOrigin) originIndex = idx;
                else destinationIndex = idx;
                pickerRoot.style.display = DisplayStyle.None;
                RefreshMenu();
            });
            b.style.minHeight = 62;
            b.style.fontSize = 22;
            scroll.Add(b);
        }
        pickerRoot.style.display = DisplayStyle.Flex;
        pickerRoot.BringToFront();
    }

    private void BuildHud(VisualElement root)
    {
        hudRoot = new VisualElement();
        Absolute(hudRoot, 0f, 0f, 100f, 100f);
        hudRoot.style.display = DisplayStyle.None;
        root.Add(hudRoot);

        VisualElement top = Panel(hudRoot, new Color(0.03f, 0.06f, 0.1f, 0.6f));
        Absolute(top, 1f, 1f, 98f, 10.5f);
        top.style.flexDirection = FlexDirection.Column;
        hudTop = BveRuntimeUiToolkit.CreateLabel("", 25, true);
        top.Add(hudTop);
        hudInfo = BveRuntimeUiToolkit.CreateLabel("", 18);
        top.Add(hudInfo);

        // Centre toast (view name etc.). Hidden while empty: in v1.0 the
        // empty label still drew its dark background as a mystery bar.
        hudMessage = BveRuntimeUiToolkit.CreateLabel("", 30, true);
        Absolute(hudMessage, 30f, 24f, 40f, 9f);
        hudMessage.style.backgroundColor = new Color(0.05f, 0.1f, 0.16f, 0.78f);
        hudMessage.style.unityTextAlign = TextAnchor.MiddleCenter;
        hudMessage.style.display = DisplayStyle.None;
        hudRoot.Add(hudMessage);

        // power cluster (left)
        VisualElement powerBox = Panel(hudRoot,
            new Color(0.03f, 0.08f, 0.06f, 0.68f));
        Absolute(powerBox, 1f, 63f, 20f, 35f);
        powerBox.style.flexDirection = FlexDirection.Column;
        powerLabel = BveRuntimeUiToolkit.CreateLabel("マスコン P0", 25, true);
        powerBox.Add(powerLabel);
        BigButton(powerBox, "P＋ 力行", delegate { ChangePower(1); });
        BigButton(powerBox, "P－ 切", delegate { ChangePower(-1); });
        BigButton(powerBox, "後退 切替", ToggleReverse);

        // brake cluster (right)
        VisualElement brakeBox = Panel(hudRoot,
            new Color(0.1f, 0.04f, 0.04f, 0.68f));
        Absolute(brakeBox, 79f, 60f, 20f, 38f);
        brakeBox.style.flexDirection = FlexDirection.Column;
        brakeLabel = BveRuntimeUiToolkit.CreateLabel("ブレーキ B4", 25, true);
        brakeBox.Add(brakeLabel);
        BigButton(brakeBox, "B＋ 制動", delegate { ChangeBrake(1); });
        BigButton(brakeBox, "B－ 緩め", delegate { ChangeBrake(-1); });
        Button emerg = BigButton(brakeBox, "非常ブレーキ", EmergencyBrake);
        emerg.style.backgroundColor = new Color(0.62f, 0.1f, 0.08f, 1f);

        // centre controls
        VisualElement centre = Panel(hudRoot,
            new Color(0.03f, 0.06f, 0.1f, 0.6f));
        Absolute(centre, 28f, 80f, 44f, 18f);
        centre.style.flexDirection = FlexDirection.Column;
        VisualElement row1 = new VisualElement();
        row1.style.flexDirection = FlexDirection.Row;
        centre.Add(row1);
        BigButton(row1, "ドア 開/閉", ToggleDoors);
        BigButton(row1, "警笛", delegate { PlayOne(hornClip, 0.9f); });
        viewButton = BigButton(row1, "視点: 運転台", CycleView);
        VisualElement row2 = new VisualElement();
        row2.style.flexDirection = FlexDirection.Row;
        centre.Add(row2);
        BigButton(row2, "時間帯", delegate
        {
            timeIndex = (timeIndex + 1) % TimeNames.Length;
            ApplyTimeOfDay();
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
                // Daytime pattern: all stops Kyoto-Takatsuki, then
                // Ibaraki, Shin-Osaka, Osaka, Amagasaki, Nishinomiya,
                // Ashiya, Sumiyoshi, Rokkomichi, Sannomiya, Motomachi, Kobe.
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
            default:
                return false;
        }
    }

    private TrackChoice CorrectedTrack(out string note)
    {
        Service svc = (Service)serviceIndex;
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
            default: return 0;                     // 225
        }
    }

    private void RefreshMenu()
    {
        if (serviceButton == null) return;
        Service svc = (Service)serviceIndex;
        string note;
        TrackChoice corrected = CorrectedTrack(out note);
        serviceButton.text = ServiceNames[serviceIndex] + "  ▸";
        if (vehicleButton != null)
            vehicleButton.text = TokaidoWorld.VehicleNames[vehicleIndex] + "  ▸";
        trackButton.text = TrackNames[(int)corrected] +
            (corrected != (TrackChoice)trackIndex ? "（補正）" : "") + "  ▸";
        qualityButton.text = QualityNames[qualityIndex] + "  ▸";
        timeButton.text = TimeNames[timeIndex] + "  ▸";

        string summary;
        if (svc == Service.DepotIn)
        {
            originButton.text = "吹田（固定）";
            destinationButton.text = "宮原車両所 留置線（固定）";
            summary = "吹田→東淀川停車→宮原操車場へ分岐し、留置線の指定位置に停車。";
        }
        else if (svc == Service.DepotOut)
        {
            originButton.text = "宮原車両所 留置線（固定）";
            destinationButton.text = "新大阪（固定）";
            summary = "宮原操車場から出庫し、内側線へ合流して新大阪に停車。";
        }
        else if (svc == Service.TorikaiIn)
        {
            originButton.text = "吹田貨物ターミナル（固定）";
            destinationButton.text = "大阪貨物ターミナル 荷役3番線（固定）";
            summary = "吹田貨物ターミナルから貨物線を京都方面へ進み、" +
                "千里丘付近で鳥飼への単線支線（高架・防音壁）に分岐。" +
                "安威川と新幹線鳥飼車両基地の間にある貨物駅の荷役線に到着。";
        }
        else if (svc == Service.TorikaiOut)
        {
            originButton.text = "大阪貨物ターミナル 荷役3番線（固定）";
            destinationButton.text = "吹田貨物ターミナル（固定）";
            summary = "鳥飼の大阪貨物ターミナルを発車し、単線支線から" +
                "貨物線へ合流して吹田貨物ターミナルへ。";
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
            summary = TokaidoRoute.Stations[originIndex].Name + " → " +
                TokaidoRoute.Stations[destinationIndex].Name + "（" +
                (direction > 0 ? "神戸方面" : "京都方面") + "）" +
                (svc == Service.Freight
                    ? " 途中停車なし"
                    : " 停車 " + stops + "駅（発着駅は種別に関わらず停車扱い）");
        }
        int recommended = RecommendedVehicle(svc);
        if (vehicleIndex != recommended)
            summary += "\n※選択中の形式はこの種別の通常運用ではありません" +
                "（通常: " + TokaidoWorld.VehicleNames[recommended] +
                "）。そのまま運転できます。";
        if (!string.IsNullOrEmpty(note)) summary += "\n" + note;
        if (!string.IsNullOrEmpty(message)) summary += "\n" + message;
        menuSummary.text = summary;
    }

    private void ShowMenu()
    {
        phase = Phase.Menu;
        message = "";
        if (menuRoot != null) menuRoot.style.display = DisplayStyle.Flex;
        if (hudRoot != null) hudRoot.style.display = DisplayStyle.None;
        if (completeRoot != null) completeRoot.style.display = DisplayStyle.None;
        if (pickerRoot != null) pickerRoot.style.display = DisplayStyle.None;
        cabRoot.gameObject.SetActive(false);
        RefreshMenu();
    }

    // ------------------------------------------------------------------
    // Start / targets
    // ------------------------------------------------------------------
    private void StartGame()
    {
        service = (Service)serviceIndex;
        string note;
        track = CorrectedTrack(out note);
        targets.Clear();
        targetCursor = 0;
        score = 0;
        stopsDone = 0;
        elapsed = 0f;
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

        bool passenger = service == Service.Local ||
            service == Service.Rapid || service == Service.SpecialRapid;
        if (service == Service.DepotIn)
        {
            direction = 1;
            originIndex = 13; // Suita
            frontS = TokaidoRoute.Stations[13].S + 30f;
            AddTarget(TokaidoRoute.Stations[14].S + 30f, "東淀川", false, true);
            AddTarget(TokaidoRoute.YardS + 70f, "宮原車両所 留置線", true, false);
            doorsOpen = true;
        }
        else if (service == Service.DepotOut)
        {
            direction = 1;
            frontS = TokaidoRoute.YardS + 70f;
            AddTarget(TokaidoRoute.Stations[15].S + 30f, "新大阪", true, true);
        }
        else if (service == Service.TorikaiIn)
        {
            direction = -1;
            frontS = TokaidoRoute.SuitaFreightKm * TokaidoRoute.MetresPerKm;
            AddTarget(TokaidoRoute.TorikaiTerminalKm *
                TokaidoRoute.MetresPerKm - 12f,
                "大阪貨物ターミナル 荷役3番線", true, false);
        }
        else if (service == Service.TorikaiOut)
        {
            direction = 1;
            frontS = TokaidoRoute.TorikaiTerminalKm *
                TokaidoRoute.MetresPerKm - 12f;
            AddTarget(TokaidoRoute.SuitaFreightKm *
                TokaidoRoute.MetresPerKm, "吹田貨物ターミナル 着発線",
                true, false);
        }
        else
        {
            if (originIndex == destinationIndex)
                destinationIndex = originIndex > 0 ? originIndex - 1 : 1;
            direction = destinationIndex > originIndex ? 1 : -1;
            frontS = TokaidoRoute.Stations[originIndex].S + direction * 30f;
            int i = originIndex;
            while (i != destinationIndex)
            {
                i += direction;
                bool isDest = i == destinationIndex;
                if (service == Service.Freight && !isDest) continue;
                if (!isDest && !StopsAt(service, i)) continue;
                AddTarget(TokaidoRoute.Stations[i].S + direction * 30f,
                    TokaidoRoute.Stations[i].Name, isDest, passenger);
            }
            doorsOpen = passenger;
        }

        playerKind = vehicleIndex;
        int carCount = TokaidoWorld.IsFreightKind(playerKind) ? 9
            : service == Service.Local || service == Service.DepotIn ||
              service == Service.DepotOut ? 6 : 8;
        if (playerCars != null)
            for (int i = 0; i < playerCars.Count; i++)
                Destroy(playerCars[i].gameObject);
        playerCars = TokaidoWorld.BuildTrain(transform, playerKind, carCount);
        if (interiorRoot != null) Destroy(interiorRoot.gameObject);
        interiorDoors.Clear();
        interiorDoorBaseZ.Clear();
        interiorRoot = TokaidoWorld.BuildInterior(transform, playerKind,
            interiorDoors);
        for (int i = 0; i < interiorDoors.Count; i++)
            interiorDoorBaseZ.Add(interiorDoors[i].localPosition.z);
        doorAnim = doorsOpen ? 1f : 0f;
        PlacePlayerTrain();
        world.PrimeAround(frontS);

        phase = Phase.Driving;
        menuRoot.style.display = DisplayStyle.None;
        completeRoot.style.display = DisplayStyle.None;
        hudRoot.style.display = DisplayStyle.Flex;
        SetMessage(doorsOpen
            ? "ドアが開いています。閉めて発車してください"
            : "ブレーキを緩めて発車してください");
        if (doorsOpen) PlayOne(chimeClip, 0.7f);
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

    private float LateralAt(float s)
    {
        if (service == Service.DepotIn || service == Service.DepotOut)
        {
            float curveStart = 36.8f * 60f;
            float curveEnd = 38.7f * 60f;
            if (s <= curveStart) return TokaidoRoute.DownInner;
            if (s >= curveEnd) return TokaidoRoute.YardLateral + 10.4f;
            float t = (s - curveStart) / (curveEnd - curveStart);
            return TokaidoWorld.DepotLateral(t);
        }
        if (service == Service.TorikaiIn || service == Service.TorikaiOut)
            return TokaidoWorld.TorikaiLateralAt(s,
                service == Service.TorikaiIn);
        float offset;
        if (track == TrackChoice.Inner)
            offset = direction > 0 ? TokaidoRoute.DownInner
                : TokaidoRoute.UpInner;
        else if (track == TrackChoice.Outer)
            offset = direction > 0 ? TokaidoRoute.DownOuter
                : TokaidoRoute.UpOuter;
        else
            offset = (direction > 0 ? TokaidoRoute.FreightDown
                : TokaidoRoute.FreightUp) + TokaidoRoute.FreightBypass(s);
        return offset;
    }

    private float PlayerY(float s)
    {
        float y = TokaidoRoute.Elevation(s);
        float lateral = LateralAt(s);
        if ((service == Service.DepotIn || service == Service.DepotOut) &&
            s > 36.8f * 60f)
        {
            float t = (s - 36.8f * 60f) / (1.9f * 60f);
            y = TokaidoRoute.Lerp(y, 1.1f, TokaidoWorld.Smooth01(t));
        }
        if ((service == Service.TorikaiIn || service == Service.TorikaiOut) &&
            lateral < -40f)
        {
            float t = TokaidoRoute.Clamp01((-lateral - 40f) / 110f);
            y = TokaidoRoute.Lerp(y, 1.2f, TokaidoWorld.Smooth01(t));
        }
        return y;
    }

    private void PlacePlayerTrain()
    {
        if (playerCars == null) return;
        TokaidoWorld.PlaceCars(playerCars, frontS,
            delegate(float s) { return LateralAt(s); }, direction, -1f,
            speedKmh, accelKmhPerSec);
        bool cab = phase == Phase.Driving && viewIndex == 0;
        if (playerCars.Count > 0 &&
            playerCars[0].gameObject.activeSelf == cab)
            playerCars[0].gameObject.SetActive(!cab);
        cabRoot.gameObject.SetActive(cab);
        if (cab)
        {
            float cabS = frontS - direction * 3.4f;
            Vector3 p = TokaidoRoute.Pos(cabS, LateralAt(cabS));
            p.y = PlayerY(cabS);
            cabRoot.position = p;
            cabRoot.rotation = TrackOrientation(cabS);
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
        if (brakeNotch < before) PlayOne(hissClip, 0.55f);
        if (brakeNotch < 8) emergency = false;
    }

    private void EmergencyBrake()
    {
        if (phase != Phase.Driving) return;
        emergency = true;
        powerNotch = 0;
        brakeNotch = 8;
        PlayOne(hissClip, 0.9f);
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
            PlayOne(bellClip, 0.8f);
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
            Math.Abs((target.S - frontS) * direction) < 24f)
        {
            doorsOpen = true;
            dwellTimer = 6f;
            PlayOne(chimeClip, 0.85f);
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
            float osakaS = TokaidoRoute.Stations[16].S;
            world.Tick(dt, osakaS);
            float t = Time.time * 0.05f;
            Vector3 centre = TokaidoRoute.Pos(osakaS, 0f);
            cam.transform.position = new Vector3(
                centre.x + (float)Math.Sin(t) * 55f,
                centre.y + 16f,
                centre.z - 70f + (float)Math.Cos(t) * 18f);
            cam.transform.LookAt(new Vector3(centre.x, centre.y + 3f,
                centre.z + 40f));
            UpdateAudio(dt);
            return;
        }
        if (phase == Phase.Paused)
        {
            UpdateHud(false);
            return;
        }

        elapsed += dt;
        StepPhysics(dt);
        PlacePlayerTrain();
        PlaceInterior(dt);
        world.Tick(dt, frontS);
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
        // Snapdragon 8s Gen 4 target: hold 60fps, scale render resolution
        // down only when frame rate sags (heat / heavy scenery).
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
        if (Input.GetKeyDown(KeyCode.H)) PlayOne(hornClip, 0.9f);
        if (Input.GetKeyDown(KeyCode.D)) ToggleDoors();
        if (Input.GetKeyDown(KeyCode.P)) TogglePause();
        if (Input.GetKeyDown(KeyCode.Space)) EmergencyBrake();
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
            default: limit = 110f; break;
        }
        // curve restriction from heading change ahead
        float yawA = TokaidoRoute.YawAt(frontS, LateralAt(frontS));
        float aheadS = frontS + direction * 130f;
        float yawB = TokaidoRoute.YawAt(aheadS, LateralAt(aheadS));
        float diff = Math.Abs(yawB - yawA);
        if (diff > 24f) limit = Math.Min(limit, 65f);
        else if (diff > 15f) limit = Math.Min(limit, 80f);
        // depot / freight terminal approach
        if (service == Service.DepotIn || service == Service.DepotOut)
        {
            if (frontS > 36.6f * 60f) limit = Math.Min(limit, 35f);
            if (frontS > TokaidoRoute.YardS - 60f)
                limit = Math.Min(limit, 25f);
        }
        if (service == Service.TorikaiIn || service == Service.TorikaiOut)
        {
            float lat = Math.Abs(LateralAt(frontS));
            if (lat > 40f) limit = Math.Min(limit, 45f);
            if (lat > 120f) limit = Math.Min(limit, 25f);
        }
        // approach to the next required stop
        Target target = CurrentTarget;
        if (target != null)
        {
            float dist = (target.S - frontS) * direction;
            if (dist > 0f && dist < 200f)
                limit = Math.Min(limit, Math.Max(28f, dist * 0.62f));
        }
        return limit;
    }

    private void StepPhysics(float dt)
    {
        float limit = SpeedLimit();
        if (dt > 0.001f)
        {
            float rawAccel = (speedKmh - prevSpeedKmh) / dt;
            accelKmhPerSec += (rawAccel - accelKmhPerSec) *
                Math.Min(1f, dt * 3f);
        }
        prevSpeedKmh = speedKmh;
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
                PlayOne(atsClip, 0.9f);
                SetMessage("ATS作動：速度超過のため非常ブレーキ (-300)");
            }
        }
        else atsOverTimer = 0f;

        float accel = 0f;
        if (!doorsOpen && powerNotch > 0 && brakeNotch == 0)
        {
            float taper = Math.Max(0.25f, 1f - absSpeed / 230f);
            accel += powerNotch * 1.45f * taper;
        }
        float brakeDecel = emergency ? 16f : brakeNotch * 1.6f;
        accel -= brakeDecel;
        accel -= 0.22f + absSpeed * 0.004f; // drag
        float dirSign = reverseMode ? -1f : 1f;
        if (speedKmh == 0f && accel <= 0f && powerNotch == 0)
        {
            // held by brakes / drag
        }
        else
        {
            float newSpeed = speedKmh + dirSign * accel * dt;
            if (powerNotch == 0 && brakeNotch > 0)
            {
                // braking brings the train to a stand, never backwards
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

        float move = direction * speedKmh / 3.6f * 0.6f * dt;
        frontS += move;
        jointDistance += Math.Abs(move);
        if (jointDistance > 25f && absSpeed > 8f)
        {
            jointDistance = 0f;
            PlayOne(jointClip, Math.Min(0.8f, absSpeed / 130f));
        }
        frontS = TokaidoRoute.Clamp(frontS, -80f,
            TokaidoRoute.TotalLength + 80f);

        Target target = CurrentTarget;
        if (target != null)
        {
            float dist = (target.S - frontS) * direction;
            if (!stopEvaluated && absSpeed < 0.4f &&
                Math.Abs(dist) < 24f && elapsed > 2f)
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
            else if (!stopEvaluated && dist < -38f)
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
        int points = (int)Math.Max(0f, 1000f - Math.Abs(error) * 42f);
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
        int timeBonus = Math.Max(0, 1500 - (int)elapsed * 2);
        score += timeBonus;
        completeLabel.text = "運転終了！\n" +
            ServiceNames[(int)service] + " / " +
            TokaidoWorld.VehicleNames[playerKind] + "\n" +
            "スコア " + score + " 点（時間ボーナス +" + timeBonus + "）\n" +
            "停車 " + stopsDone + " 回 / 所要 " +
            ((int)elapsed / 60) + "分" + ((int)elapsed % 60) + "秒\n" +
            TokaidoRoute.BuildId;
        completeRoot.style.display = DisplayStyle.Flex;
        completeRoot.BringToFront();
        PlayOne(chimeClip, 0.9f);
    }

    private void UpdateSignals()
    {
        Target target = CurrentTarget;
        int aspect = 2;
        if (target != null)
        {
            float dist = (target.S - frontS) * direction;
            if (dist < 55f) aspect = 0;
            else if (dist < 240f || Math.Abs(speedKmh) > SpeedLimit())
                aspect = 1;
        }
        world.UpdateSignals(frontS, direction, aspect);
    }

    private void PlaceInterior(float dt)
    {
        if (interiorRoot == null || playerCars == null ||
            playerCars.Count < 2)
            return;
        bool show = phase == Phase.Driving && viewIndex == 1;
        if (interiorRoot.gameObject.activeSelf != show)
            interiorRoot.gameObject.SetActive(show);
        // hide the exterior shell of the interior car in passenger view
        if (playerCars[1].gameObject.activeSelf == show)
            playerCars[1].gameObject.SetActive(!show);
        float centreS = frontS - direction *
            (TokaidoWorld.CarLength * 1.5f);
        Vector3 p = TokaidoRoute.Pos(centreS, LateralAt(centreS));
        p.y = PlayerY(centreS);
        interiorRoot.position = p;
        interiorRoot.rotation = TrackOrientation(centreS);
        // sliding doors
        float goal = doorsOpen ? 1f : 0f;
        doorAnim += TokaidoRoute.Clamp(goal - doorAnim, -dt * 1.6f, dt * 1.6f);
        for (int i = 0; i < interiorDoors.Count; i++)
        {
            Vector3 lp = interiorDoors[i].localPosition;
            // leaves were added in pairs: even leaf slides back,
            // odd leaf slides forward
            float slide = (i % 2 == 0 ? -1f : 1f) * doorAnim * 0.58f;
            lp.z = interiorDoorBaseZ[i] + slide;
            interiorDoors[i].localPosition = lp;
        }
        // cab needle + wiper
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

    // Orientation of the train at a route distance: yaw from the path,
    // pitch from the gradient between bogies, roll from cant plus the
    // speed-dependent outward body roll (damped for cameras/interior).
    private Quaternion TrackOrientation(float centreS)
    {
        float bogie = TokaidoWorld.CarLength * 0.36f;
        float fs = centreS + direction * bogie;
        float rs = centreS - direction * bogie;
        Vector3 pf = TokaidoRoute.Pos(fs, LateralAt(fs));
        pf.y = PlayerY(fs);
        Vector3 pr = TokaidoRoute.Pos(rs, LateralAt(rs));
        pr.y = PlayerY(rs);
        Vector3 forward = TokaidoRoute.Normalize(new Vector3(
            pf.x - pr.x, pf.y - pr.y, pf.z - pr.z));
        float curvature;
        float roll = TokaidoWorld.PathCantRollDeg(centreS,
            delegate(float s) { return LateralAt(s); }, -1f, out curvature);
        float v = Math.Abs(speedKmh) / 3.6f * 0.6f;
        float outward = TokaidoRoute.Clamp(
            v * v * Math.Abs(curvature) * 2.4f, 0f, 1.7f);
        roll += (roll < 0f ? outward : -outward) *
            TokaidoRoute.Clamp01(Math.Abs(speedKmh) / 110f);
        Vector3 up = TokaidoRoute.RolledUp(centreS, LateralAt(centreS),
            direction, roll * 0.85f);
        return Quaternion.LookRotation(forward, up);
    }

    private Vector3 CameraUp(float centreS)
    {
        float curvature;
        float roll = TokaidoWorld.PathCantRollDeg(centreS,
            delegate(float s) { return LateralAt(s); }, -1f, out curvature);
        return TokaidoRoute.RolledUp(centreS, LateralAt(centreS), direction,
            roll * 0.7f);
    }

    private void LookCam(Vector3 pos, Vector3 look, float centreS)
    {
        cam.transform.position = pos;
        Vector3 dir = TokaidoRoute.Normalize(new Vector3(
            look.x - pos.x, look.y - pos.y, look.z - pos.z));
        cam.transform.rotation = Quaternion.LookRotation(dir,
            CameraUp(centreS));
    }

    private void UpdateCamera(float dt)
    {
        float shake = Math.Abs(speedKmh) / 130f * 0.04f;
        float shakeY = (float)Math.Sin(Time.time * 23f) * shake;
        Vector3 pos;
        Vector3 look;
        if (viewIndex == 0)
        {
            // cab: driver eye, behind the desk, clear of the pillars
            cam.fieldOfView = 60f;
            float eyeS = frontS - direction * 1.6f;
            pos = TokaidoRoute.Pos(eyeS, LateralAt(eyeS) - direction * 0.55f);
            pos.y = PlayerY(eyeS) + 2.8f + shakeY;
            float lookS = frontS + direction * 90f;
            look = TokaidoRoute.Pos(lookS, LateralAt(lookS));
            look.y = PlayerY(lookS) + 2.1f;
            LookCam(pos, look, eyeS);
        }
        else if (viewIndex == 1)
        {
            // passenger: seated by the window in the second car, looking
            // forward and out so seats, doors and scenery all read clearly
            cam.fieldOfView = 62f;
            float eyeS = frontS - direction *
                (TokaidoWorld.CarLength * 1.5f - 1.4f);
            float side = direction > 0 ? 0.82f : -0.82f;
            pos = TokaidoRoute.Pos(eyeS, LateralAt(eyeS) + side);
            pos.y = PlayerY(eyeS) + 2.2f + shakeY * 0.6f;
            float lookS = eyeS + direction * 42f;
            look = TokaidoRoute.Pos(lookS, LateralAt(lookS) + side * 7f);
            look.y = PlayerY(lookS) + 1.7f;
            LookCam(pos, look, eyeS);
        }
        else if (viewIndex == 2)
        {
            // External chase: the train stays centred. The camera rides
            // behind and above the rear half of the train, offset only
            // slightly to the side, and lifts / pulls in near stations
            // so station buildings and lineside blocks never fill the
            // frame (the v1.0 grey box). Buildings are also set back.
            cam.fieldOfView = 55f;
            float trainLen = (playerCars != null ? playerCars.Count : 8) *
                TokaidoWorld.CarLength;
            float centreS = frontS - direction * trainLen * 0.42f;
            float backS = centreS - direction * 34f;
            float sideOff = direction > 0 ? 15f : -15f;
            // In the depot / freight terminal, view from the main-line
            // side so sheds never sit between camera and train.
            if (LateralAt(centreS) < -30f) sideOff = 15f;
            pos = TokaidoRoute.Pos(backS, LateralAt(backS) + sideOff);
            pos.y = PlayerY(backS) + 12.5f;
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
            float lookS = centreS + direction * 14f;
            look = TokaidoRoute.Pos(lookS, LateralAt(lookS));
            look.y = PlayerY(lookS) + 2.2f;
            LookCam(camPosSmooth, look, centreS);
        }
        else
        {
            // front展望: just above the cab roof, train nose at frame bottom
            cam.fieldOfView = 58f;
            float eyeS = frontS + direction * 2.2f;
            pos = TokaidoRoute.Pos(eyeS, LateralAt(eyeS));
            pos.y = PlayerY(eyeS) + 4.35f + shakeY;
            float lookS = frontS + direction * 110f;
            look = TokaidoRoute.Pos(lookS, LateralAt(lookS));
            look.y = PlayerY(lookS) + 1.7f;
            LookCam(pos, look, eyeS);
        }
    }

    private void UpdateAudio(float dt)
    {
        float absSpeed = Math.Abs(speedKmh);
        bool driving = phase == Phase.Driving;
        motorSource.volume = driving
            ? Math.Min(0.5f, powerNotch * 0.09f + absSpeed / 420f) : 0f;
        motorSource.pitch = 0.55f + absSpeed / 95f + powerNotch * 0.045f;
        rollingSource.volume = driving
            ? Math.Min(0.55f, absSpeed / 210f) : 0f;
        rollingSource.pitch = 0.65f + absSpeed / 150f;
    }

    private void UpdateHud(bool force)
    {
        if (hudTop == null) return;
        Target target = CurrentTarget;
        float limit = SpeedLimit();
        string nextText = target == null ? "運転終了"
            : "次: " + target.Label + " あと " +
              Math.Max(0f, (target.S - frontS) * direction).ToString("0") + "m";
        int nearest = TokaidoRoute.NearestStationIndex(frontS);
        hudTop.text = Math.Abs(speedKmh).ToString("0") + " km/h   制限 " +
            limit.ToString("0") + "   " + nextText +
            (doorsOpen ? "   ドア開" : "");
        if (viewButton != null)
            viewButton.text = "視点: " + ViewNames[viewIndex];
        float grade = TokaidoRoute.GradePermille(frontS) * direction /
            (1000f / TokaidoRoute.MetresPerKm); // real-scale permille
        float radius = TokaidoRoute.CurveRadius(frontS);
        string gradeText = "  勾配 " + (grade >= 0f ? "+" : "") +
            grade.ToString("0") + "‰ カント " +
            TokaidoRoute.CantMm(frontS).ToString("0") + "mm" +
            (radius > 0f ? " R" + radius.ToString("0") : " 直線");
        hudInfo.text = ServiceNames[(int)service] + " / " +
            TokaidoWorld.VehicleNames[playerKind] + " / " +
            TrackNames[(int)track] + " / " + ViewNames[viewIndex] +
            "視点  付近: " + TokaidoRoute.Stations[nearest].Name +
            "（" + TokaidoRoute.Stations[nearest].Landmark + "）" +
            gradeText +
            "  スコア " + score +
            "  FPS " + fpsEma.ToString("0") +
            " 解像度" + (resolutionScale * 100f).ToString("0") + "%" +
            "  " + TokaidoRoute.BuildId;
        powerLabel.text = "マスコン P" + powerNotch +
            (reverseMode ? "（後退）" : "");
        brakeLabel.text = emergency ? "非常ブレーキ" : "ブレーキ B" + brakeNotch;
    }
}
