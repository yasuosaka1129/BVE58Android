using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Centralized real-time shadow configuration for the BVE world.
/// Quality presets bound shadow cost for Android devices.
/// </summary>
public static class BveShadowRuntime
{
    public const float DefaultShadowDistance = 120f;
    public static QualityPreset CurrentPreset { get; private set; } = QualityPreset.Medium;
    private static Light activeLight;

    public enum QualityPreset
    {
        Low,
        Medium,
        High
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
        light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        light.shadowStrength = 0.85f;
        light.shadowBias = 0.05f;
        light.shadowNormalBias = 0.4f;
        light.shadowNearPlane = 0.2f;

        ConfigureQuality(preset);
        light.shadows = preset == QualityPreset.Low
            ? LightShadows.Hard : LightShadows.Soft;
    }

    public static void ConfigureQuality(QualityPreset preset)
    {
        CurrentPreset = preset;
        switch (preset)
        {
            case QualityPreset.Low:
                QualitySettings.shadows = ShadowQuality.HardOnly;
                QualitySettings.shadowResolution = ShadowResolution.Low;
                QualitySettings.shadowCascades = 0;
                QualitySettings.shadowDistance = 35f;
                break;

            case QualityPreset.High:
                QualitySettings.shadows = ShadowQuality.All;
                QualitySettings.shadowResolution = ShadowResolution.High;
                QualitySettings.shadowCascades = 4;
                QualitySettings.shadowDistance = 180f;
                break;

            default:
                QualitySettings.shadows = ShadowQuality.All;
                QualitySettings.shadowResolution = ShadowResolution.Medium;
                QualitySettings.shadowCascades = 2;
                QualitySettings.shadowDistance = DefaultShadowDistance;
                break;
        }
    }

    /// <summary>Applies a continuous 1-10 shadow quality level.</summary>
    public static void ConfigureShadowLevel(int level)
    {
        level = ClampLevel(level);
        float[] distances = { 20f, 30f, 40f, 55f, 70f, 90f, 115f, 145f, 180f, 220f };
        ShadowResolution[] resolutions =
        {
            ShadowResolution.Low, ShadowResolution.Low,
            ShadowResolution.Low, ShadowResolution.Medium,
            ShadowResolution.Medium, ShadowResolution.Medium,
            ShadowResolution.High, ShadowResolution.High,
            ShadowResolution.VeryHigh, ShadowResolution.VeryHigh
        };
        int[] cascades = { 0, 0, 0, 1, 1, 2, 2, 3, 4, 4 };
        QualitySettings.shadows = level <= 2 ? ShadowQuality.HardOnly : ShadowQuality.All;
        QualitySettings.shadowResolution = resolutions[level - 1];
        QualitySettings.shadowCascades = cascades[level - 1];
        QualitySettings.shadowDistance = distances[level - 1];
        if (activeLight != null)
            activeLight.shadows = level <= 2 ? LightShadows.Hard : LightShadows.Soft;
        CurrentPreset = level <= 3 ? QualityPreset.Low :
            (level <= 7 ? QualityPreset.Medium : QualityPreset.High);
    }

    private static int ClampLevel(int value)
    {
        return value < 1 ? 1 : (value > 10 ? 10 : value);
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
