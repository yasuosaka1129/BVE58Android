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
