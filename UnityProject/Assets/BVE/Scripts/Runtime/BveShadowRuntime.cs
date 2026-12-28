using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Centralized real-time shadow configuration for the BVE world.
///
/// Scenery receiving is done in the BVE/VertexColorStandard shader by
/// darkening the authored texture colour with the shadow attenuation
/// only; no lighting model is reintroduced, so scenery colours cannot
/// wash out the way they did through the old lit shaders. This class
/// owns the quality mode (off / low / medium / high), the directional
/// light's shadow settings and the global _BveShadowStrength gate the
/// shader multiplies in.
///
/// The sun direction itself comes from BveDayNightLightingRuntime
/// (the user's time-of-day setting): the Hankyu map files carry no
/// AmbientLight / DirectionalLight settings to read (checked across
/// all 608 map text files in the scenario pack), so there is no
/// source-file sun to reference. The diagnostic line states this.
/// </summary>
public static class BveShadowRuntime
{
    public const float DefaultShadowDistance = 120f;
    public const string ModePlayerPrefsKey = "BveGraphics.ShadowMode";

    public enum ShadowMode
    {
        Off = 0,
        Low = 1,
        Medium = 2,
        High = 3
    }

    // Kept for the previous preset-based callers/tests.
    public enum QualityPreset
    {
        Low,
        Medium,
        High
    }

    public static ShadowMode CurrentMode { get; private set; } =
        ShadowMode.Medium;
    public static QualityPreset CurrentPreset
    {
        get
        {
            return CurrentMode == ShadowMode.Low ? QualityPreset.Low :
                (CurrentMode == ShadowMode.High ? QualityPreset.High :
                    QualityPreset.Medium);
        }
    }
    // True while the active background is an authored dark (underground)
    // background; shadows are gated off there so the underground does
    // not get a second, sun-shaped darkening on top of its authored
    // darkness.
    public static bool Underground { get; private set; }

    private static Light activeLight;
    private static bool modeLoaded;

    public static ShadowMode LoadSavedMode()
    {
        if (!modeLoaded)
        {
            modeLoaded = true;
            int saved = PlayerPrefs.GetInt(ModePlayerPrefsKey, -1);
            if (saved >= 0 && saved <= 3)
            {
                CurrentMode = (ShadowMode)saved;
            }
            else
            {
                // Migrate the previous 1-10 shadow quality slider:
                // 1-3 -> low, 4-7 -> medium, 8-10 -> high. The old
                // default (10) would land on high, but shadows were
                // invisible then (unlit shader), so a first run with
                // visible shadows starts at medium instead.
                int legacy = PlayerPrefs.GetInt(
                    "BveGraphics.ShadowQuality", -1);
                CurrentMode = legacy < 0 ? ShadowMode.Medium :
                    (legacy <= 3 ? ShadowMode.Low :
                        (legacy <= 7 ? ShadowMode.Medium :
                            ShadowMode.High));
            }
        }
        return CurrentMode;
    }

    public static void SetMode(ShadowMode mode)
    {
        modeLoaded = true;
        CurrentMode = mode;
        PlayerPrefs.SetInt(ModePlayerPrefsKey, (int)mode);
        PlayerPrefs.Save();
        ApplyMode();
    }

    public static void SetUnderground(bool underground)
    {
        if (Underground == underground)
            return;
        Underground = underground;
        ApplyGlobalGate();
    }

    public static void ConfigureLight(Light light)
    {
        ConfigureLight(light, QualityPreset.Medium);
    }

    public static void ConfigureLight(Light light, QualityPreset preset)
    {
        if (light == null)
            return;

        activeLight = light;
        light.type = LightType.Directional;
        // Per-mode bias values are applied in ApplyMode; these are the
        // medium defaults. The old Unity defaults (bias 0.05, normal
        // bias 0.4) shrink thin casters (poles, railings, wires) so
        // far along their normals that their shadows broke up into
        // jagged fragments; the denser cascade texels below need far
        // less bias to stay acne-free.
        light.shadowBias = 0.02f;
        light.shadowNormalBias = 0.15f;
        light.shadowNearPlane = 0.2f;
        // Direction, colour, intensity and shadowStrength are owned by
        // BveDayNightLightingRuntime (time-of-day setting); only the
        // shadow map configuration lives here.
        LoadSavedMode();
        ApplyMode();
    }

    public static void ConfigureQuality(QualityPreset preset)
    {
        SetMode(preset == QualityPreset.Low ? ShadowMode.Low :
            (preset == QualityPreset.High ? ShadowMode.High :
                ShadowMode.Medium));
    }

    /// <summary>Legacy 1-10 level entry point, mapped onto the modes.</summary>
    public static void ConfigureShadowLevel(int level)
    {
        SetMode(level <= 3 ? ShadowMode.Low :
            (level <= 7 ? ShadowMode.Medium : ShadowMode.High));
    }

    public static void ApplyMode()
    {
        // StableFit keeps the cascade boxes snapped to texel steps so
        // shadow edges do not wobble/shimmer while the train moves;
        // CloseFit is denser on paper but crawls in motion, which
        // reads as jagged edges from the cab. The texel density lost
        // to StableFit is bought back with an explicit
        // shadowCustomResolution (deterministic on every device,
        // instead of Unity's screen-size formula whose result the old
        // diagnostic could only guess at) and with cascade splits
        // pulled much closer than Unity's defaults (2-split 0.333,
        // 4-split 0.067/0.2/0.467): at medium the first cascade now
        // covers only the nearest ~6 m and the second ~17 m, so the
        // shadows the driver actually looks at get roughly an order
        // of magnitude smaller texels than the old 1024-class map
        // whose first cascade stretched to ~40 m.
        QualitySettings.shadowProjection = ShadowProjection.StableFit;
        switch (CurrentMode)
        {
            case ShadowMode.Off:
                // Fully off: no shadow map is rendered at all, so the
                // frame cost returns to the pre-shadow build.
                QualitySettings.shadows = ShadowQuality.Disable;
                if (activeLight != null)
                {
                    activeLight.shadows = LightShadows.None;
                    activeLight.shadowCustomResolution = 0;
                }
                break;
            case ShadowMode.Low:
                // Soft (PCF) even at low: hard shadows were the most
                // jagged of all, and the cost driver is the 1024 map
                // over 60 m, not the filter taps.
                QualitySettings.shadows = ShadowQuality.All;
                QualitySettings.shadowResolution = ShadowResolution.Low;
                QualitySettings.shadowCascades = 2;
                QualitySettings.shadowCascade2Split = 0.2f;
                QualitySettings.shadowDistance = 60f;
                ApplyLightShadowSettings(1024, 0.03f, 0.25f);
                break;
            case ShadowMode.High:
                QualitySettings.shadows = ShadowQuality.All;
                QualitySettings.shadowResolution =
                    ShadowResolution.VeryHigh;
                QualitySettings.shadowCascades = 4;
                QualitySettings.shadowCascade4Split =
                    new Vector3(0.04f, 0.11f, 0.28f);
                QualitySettings.shadowDistance = 200f;
                ApplyLightShadowSettings(4096, 0.02f, 0.1f);
                break;
            default:
                QualitySettings.shadows = ShadowQuality.All;
                QualitySettings.shadowResolution = ShadowResolution.High;
                QualitySettings.shadowCascades = 4;
                QualitySettings.shadowCascade4Split =
                    new Vector3(0.05f, 0.14f, 0.35f);
                QualitySettings.shadowDistance = DefaultShadowDistance;
                ApplyLightShadowSettings(2048, 0.02f, 0.15f);
                break;
        }
        BveDistanceLodController.SetShadowNearDistance(
            CurrentMode == ShadowMode.Off
                ? BveDistanceLodController.DefaultNearDistance
                : QualitySettings.shadowDistance);
        ApplyGlobalGate();
    }

    private static void ApplyLightShadowSettings(
        int customResolution, float bias, float normalBias)
    {
        if (activeLight == null)
            return;
        activeLight.shadows = LightShadows.Soft;
        // Built-in pipeline only; >0 overrides the screen-size
        // formula (rounded to a power of two, capped by hardware).
        activeLight.shadowCustomResolution = customResolution;
        activeLight.shadowBias = bias;
        activeLight.shadowNormalBias = normalBias;
        activeLight.shadowNearPlane = 0.2f;
    }

    /// <summary>Requested shadow-map resolution for the current mode
    /// (0 = off). This is the value handed to Unity; the hardware may
    /// still cap it, which the diagnostic wording reflects.</summary>
    public static int RequestedShadowResolution
    {
        get
        {
            if (activeLight != null &&
                activeLight.shadowCustomResolution > 0)
                return activeLight.shadowCustomResolution;
            switch (CurrentMode)
            {
                case ShadowMode.Off: return 0;
                case ShadowMode.Low: return 1024;
                case ShadowMode.High: return 4096;
                default: return 2048;
            }
        }
    }

    private static void ApplyGlobalGate()
    {
        float gate = CurrentMode == ShadowMode.Off || Underground
            ? 0f : 1f;
        Shader.SetGlobalFloat("_BveShadowStrength", gate);
    }

    public static string ModeLabel(ShadowMode mode)
    {
        switch (mode)
        {
            case ShadowMode.Off: return "オフ";
            case ShadowMode.Low: return "低";
            case ShadowMode.High: return "高";
            default: return "中";
        }
    }

    // One diagnostic line for the driving HUD: mode, distance, the
    // requested (explicit) map resolution, cascade count and split
    // distances in metres, projection and bias, so a single
    // screenshot shows the actual configuration and whether it is
    // being gated. The old line guessed the resolution from the
    // quality enum; with shadowCustomResolution the requested value
    // is known exactly (hardware may still cap it).
    public static string DiagnosticText
    {
        get
        {
            if (CurrentMode == ShadowMode.Off)
                return "影: オフ 太陽=時刻設定(元ファイルに照明設定なし)";
            float distance = QualitySettings.shadowDistance;
            string splits;
            if (QualitySettings.shadowCascades >= 4)
            {
                Vector3 split = QualitySettings.shadowCascade4Split;
                splits = " 分割" +
                    (split.x * distance).ToString("0") + "/" +
                    (split.y * distance).ToString("0") + "/" +
                    (split.z * distance).ToString("0") + "m";
            }
            else if (QualitySettings.shadowCascades == 2)
            {
                splits = " 分割" +
                    (QualitySettings.shadowCascade2Split * distance)
                        .ToString("0") + "m";
            }
            else
            {
                splits = string.Empty;
            }
            string bias = activeLight == null ? string.Empty :
                " bias" + activeLight.shadowBias.ToString("0.00") +
                "/" + activeLight.shadowNormalBias.ToString("0.00");
            return "影: " + ModeLabel(CurrentMode) +
                " ソフト 距離" + distance.ToString("0") +
                "m 解像度" + RequestedShadowResolution + "(要求)" +
                " カスケード" + QualitySettings.shadowCascades +
                splits +
                " 投影" + QualitySettings.shadowProjection +
                bias +
                (Underground ? " 地下のため停止中" : "") +
                " 太陽=時刻設定(元ファイルに照明設定なし)";
        }
    }

    public static void ConfigureRenderer(Renderer renderer)
    {
        if (renderer == null)
            return;

        renderer.shadowCastingMode = ShadowCastingMode.On;
        renderer.receiveShadows = true;
    }

    public static void ConfigureHierarchy(GameObject root)
    {
        if (root == null)
            return;

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        if (renderers == null)
            return;

        for (int i = 0; i < renderers.Length; i++)
            ConfigureRenderer(renderers[i]);
    }
}
