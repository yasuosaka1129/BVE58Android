using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Centralized real-time shadow configuration for the BVE world.
/// The defaults favor readable train/track contact shadows while keeping
/// the shadow distance bounded for mobile GPUs.
/// </summary>
public static class BveShadowRuntime
{
    public const float DefaultShadowDistance = 120f;

    public static void ConfigureLight(Light light)
    {
        if (light == null)
            return;

        light.type = LightType.Directional;
        light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        light.shadows = LightShadows.Soft;
        light.shadowStrength = 0.85f;
        light.shadowBias = 0.05f;
        light.shadowNormalBias = 0.4f;
        light.shadowNearPlane = 0.2f;

        QualitySettings.shadows = ShadowQuality.All;
        QualitySettings.shadowResolution = ShadowResolution.Medium;
        QualitySettings.shadowCascades = 2;
        QualitySettings.shadowDistance = DefaultShadowDistance;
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
