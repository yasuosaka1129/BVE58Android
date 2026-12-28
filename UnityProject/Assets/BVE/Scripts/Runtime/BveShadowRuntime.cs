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
        light.shadowBias = 0.05f;
        light.shadowNormalBias = 0.4f;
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
        switch (CurrentMode)
        {
            case ShadowMode.Off:
                // Fully off: no shadow map is rendered at all, so the
                // frame cost returns to the pre-shadow build.
                QualitySettings.shadows = ShadowQuality.Disable;
                if (activeLight != null)
                    activeLight.shadows = LightShadows.None;
                break;
            case ShadowMode.Low:
                QualitySettings.shadows = ShadowQuality.HardOnly;
                QualitySettings.shadowResolution = ShadowResolution.Low;
                QualitySettings.shadowCascades = 0;
                QualitySettings.shadowDistance = 60f;
                if (activeLight != null)
                    activeLight.shadows = LightShadows.Hard;
                break;
            case ShadowMode.High:
                QualitySettings.shadows = ShadowQuality.All;
                QualitySettings.shadowResolution = ShadowResolution.High;
                QualitySettings.shadowCascades = 4;
                QualitySettings.shadowDistance = 200f;
                if (activeLight != null)
                    activeLight.shadows = LightShadows.Soft;
                break;
            default:
                QualitySettings.shadows = ShadowQuality.All;
                QualitySettings.shadowResolution = ShadowResolution.Medium;
                QualitySettings.shadowCascades = 2;
                QualitySettings.shadowDistance = DefaultShadowDistance;
                if (activeLight != null)
                    activeLight.shadows = LightShadows.Soft;
                break;
        }
        BveDistanceLodController.SetShadowNearDistance(
            CurrentMode == ShadowMode.Off
                ? BveDistanceLodController.DefaultNearDistance
                : QualitySettings.shadowDistance);
        ApplyGlobalGate();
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

    // One diagnostic line for the driving HUD: mode, distance,
    // resolution, cascade count and the sun's provenance, so a single
    // screenshot shows the setting and whether it is being gated.
    public static string DiagnosticText
    {
        get
        {
            if (CurrentMode == ShadowMode.Off)
                return "影: オフ 太陽=時刻設定(元ファイルに照明設定なし)";
            string resolution = CurrentMode == ShadowMode.Low ? "低(512)" :
                (CurrentMode == ShadowMode.High ? "高(2048)" : "中(1024)");
            string cascades = CurrentMode == ShadowMode.Low ? "0" :
                (CurrentMode == ShadowMode.High ? "4" : "2");
            return "影: " + ModeLabel(CurrentMode) +
                " 距離" + QualitySettings.shadowDistance.ToString("0") +
                "m 解像度" + resolution +
                " カスケード" + cascades +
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
