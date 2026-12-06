using System;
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
    private bool settingsVisible;
    private float fpsRefreshElapsed;
    private float fpsFrameTimeTotal;
    private int fpsFrameCount;
    private float displayedFps;

    private void Awake()
    {
        Active = this;
        LoadSettings();
        Apply();
    }

    public void SetDrawDistanceLevel(int value)
    {
        DrawDistanceLevel = ClampLevel(value);
        SaveSettings();
        Apply();
    }

    public void SetShadowQualityLevel(int value)
    {
        ShadowQualityLevel = ClampLevel(value);
        SaveSettings();
        Apply();
    }

    public void SetModelQualityLevel(int value)
    {
        ModelQualityLevel = ClampLevel(value);
        SaveSettings();
        Apply();
    }

    public void SetTextureQualityLevel(int value)
    {
        TextureQualityLevel = ClampLevel(value);
        SaveSettings();
        Apply();
    }

    public void SetEffectsQualityLevel(int value)
    {
        EffectsQualityLevel = ClampLevel(value);
        SaveSettings();
        Apply();
    }

    private void Update()
    {
        float frameTime = Time.unscaledDeltaTime;
        if (frameTime <= 0f)
            return;
        fpsFrameTimeTotal += frameTime;
        fpsFrameCount++;
        fpsRefreshElapsed += frameTime;
        if (fpsRefreshElapsed >= 0.5f)
        {
            displayedFps = fpsFrameTimeTotal > 0f
                ? fpsFrameCount / fpsFrameTimeTotal : 0f;
            fpsFrameTimeTotal = 0f;
            fpsFrameCount = 0;
            fpsRefreshElapsed = 0f;
        }
    }

    private void OnGUI()
    {
        GUI.Label(new Rect(12f, 58f, 180f, 28f),
            "FPS: " + displayedFps.ToString("0"));

        if (GUI.Button(new Rect(12f, 12f, 96f, 42f), "画質設定"))
            settingsVisible = !settingsVisible;

        if (!settingsVisible)
            return;

        GUI.Box(new Rect(12f, 60f, 310f, 278f), "グラフィック設定（各1～10）");
        DrawSlider(94f, "描画距離", DrawDistanceLevel, SetDrawDistanceLevel);
        DrawSlider(140f, "影の品質", ShadowQualityLevel, SetShadowQualityLevel);
        DrawSlider(186f, "モデル品質", ModelQualityLevel, SetModelQualityLevel);
        DrawSlider(232f, "テクスチャ品質", TextureQualityLevel, SetTextureQualityLevel);
        DrawSlider(278f, "描画効果", EffectsQualityLevel, SetEffectsQualityLevel);
    }

    private static void DrawSlider(
        float y, string label, int value, Action<int> setter)
    {
        GUI.Label(new Rect(22f, y, 112f, 28f), label);
        float selected = GUI.HorizontalSlider(
            new Rect(132f, y + 4f, 132f, 24f), value, 1f, 10f);
        int next = (int)Math.Round(selected);
        GUI.Label(new Rect(268f, y, 44f, 28f), next.ToString());
        if (next != value)
            setter(next);
    }

    private void LoadSettings()
    {
        DrawDistanceLevel = ClampLevel(PlayerPrefs.GetInt("BveGraphics.DrawDistance", 10));
        ShadowQualityLevel = ClampLevel(PlayerPrefs.GetInt("BveGraphics.ShadowQuality", 10));
        ModelQualityLevel = ClampLevel(PlayerPrefs.GetInt("BveGraphics.ModelQuality", 10));
        TextureQualityLevel = ClampLevel(PlayerPrefs.GetInt("BveGraphics.TextureQuality", 10));
        EffectsQualityLevel = ClampLevel(PlayerPrefs.GetInt("BveGraphics.EffectsQuality", 10));
    }

    private void SaveSettings()
    {
        PlayerPrefs.SetInt("BveGraphics.DrawDistance", DrawDistanceLevel);
        PlayerPrefs.SetInt("BveGraphics.ShadowQuality", ShadowQualityLevel);
        PlayerPrefs.SetInt("BveGraphics.ModelQuality", ModelQualityLevel);
        PlayerPrefs.SetInt("BveGraphics.TextureQuality", TextureQualityLevel);
        PlayerPrefs.SetInt("BveGraphics.EffectsQuality", EffectsQualityLevel);
        PlayerPrefs.Save();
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
