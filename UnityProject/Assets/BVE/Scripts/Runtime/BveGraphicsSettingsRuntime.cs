using UnityEngine;

/// <summary>
/// Five independently adjustable Android graphics controls.
/// Values are normalized to 1-10 and applied through Unity's built-in quality settings.
/// </summary>
public sealed class BveGraphicsSettingsRuntime : MonoBehaviour
{
    public static BveGraphicsSettingsRuntime Active { get; private set; }

    public int DrawDistanceLevel { get; private set; } = 10;
    public int ShadowQualityLevel { get; private set; } = 10;
    public int ModelQualityLevel { get; private set; } = 10;
    public int TextureQualityLevel { get; private set; } = 10;
    public int EffectsQualityLevel { get; private set; } = 10;

    public const float MinimumDrawDistance = 120f;
    public const float MaximumDrawDistance = 1500f;

    private void Awake()
    {
        Active = this;
        Apply();
    }

    public void SetDrawDistanceLevel(int value)
    {
        DrawDistanceLevel = ClampLevel(value);
        Apply();
    }

    public void SetShadowQualityLevel(int value)
    {
        ShadowQualityLevel = ClampLevel(value);
        Apply();
    }

    public void SetModelQualityLevel(int value)
    {
        ModelQualityLevel = ClampLevel(value);
        Apply();
    }

    public void SetTextureQualityLevel(int value)
    {
        TextureQualityLevel = ClampLevel(value);
        Apply();
    }

    public void SetEffectsQualityLevel(int value)
    {
        EffectsQualityLevel = ClampLevel(value);
        Apply();
    }

    public void Apply()
    {
        Camera camera = Camera.main;
        if (camera != null)
            camera.farClipPlane = DrawDistanceMeters(DrawDistanceLevel);

        BveShadowRuntime.ConfigureShadowLevel(ShadowQualityLevel);

        // LOD bias scales the detail distance of authored LOD groups.
        QualitySettings.lodBias = 0.5f + (ModelQualityLevel - 1) * (2.5f / 9f);

        // Unity's master texture limit is a mip-level reduction.
        QualitySettings.masterTextureLimit = TextureQualityLevel <= 2 ? 3 :
            (TextureQualityLevel <= 4 ? 2 :
            (TextureQualityLevel <= 6 ? 1 : 0));

        // Higher effects levels enable stronger MSAA and anisotropic filtering.
        QualitySettings.antiAliasing = EffectsQualityLevel <= 2 ? 0 :
            (EffectsQualityLevel <= 5 ? 2 :
            (EffectsQualityLevel <= 8 ? 4 : 8));
        QualitySettings.anisotropicFiltering = EffectsQualityLevel <= 2
            ? AnisotropicFiltering.Disable : AnisotropicFiltering.ForceEnable;
    }

    public static float DrawDistanceMeters(int level)
    {
        level = ClampLevel(level);
        float t = (level - 1) / 9f;
        return MinimumDrawDistance +
            (MaximumDrawDistance - MinimumDrawDistance) * t * t;
    }

    private static int ClampLevel(int value)
    {
        return value < 1 ? 1 : (value > 10 ? 10 : value);
    }
}
