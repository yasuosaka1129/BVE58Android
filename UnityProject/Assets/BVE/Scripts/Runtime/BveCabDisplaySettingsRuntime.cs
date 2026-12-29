using System;
using UnityEngine;
#if UNITY_2021_3_OR_NEWER
using UnityEngine.UIElements;
#endif

/// <summary>
/// Cab display preferences: Panel2 size/position and driving camera shake.
/// Persisted in PlayerPrefs and read every frame by the driving HUD, so
/// moving a slider in the driving settings panel previews live. The panel
/// keys are v3: the default layout now height-fits the panel's visible
/// rectangle (Left/Right/Top/Bottom) instead of the Resolution coordinate
/// space, so v2 size/position values saved to compensate for the old
/// floating panel would break the new default and are intentionally not
/// carried over. The camera-shake key is unchanged.
/// </summary>
public sealed class BveCabDisplaySettingsRuntime : MonoBehaviour
{
    public static BveCabDisplaySettingsRuntime Active { get; private set; }

    public const int DefaultPanelScalePercent = 100;
    public const int DefaultPanelOffsetPercent = 0;
    public const int DefaultCameraShakePercent = 50;
    /// <summary>
    /// Side-strip swipe distance that advances one power/brake notch,
    /// as a percent of screen height. The previous fixed 4.5% let one
    /// ordinary thumb swipe (about a third of the screen height) run
    /// straight to full notch; 12% makes that swipe about 3 notches
    /// and full service brake (6 notches) needs about 72% of the
    /// screen height in one drag.
    /// </summary>
    public const int DefaultSwipeNotchDistancePercent = 12;
    // Stop position bar: 0 = off, 1 = only while approaching the next
    // stop (within 300 m), 2 = always while a next stop exists.
    public const int StopPositionBarOff = 0;
    public const int StopPositionBarApproachOnly = 1;
    public const int StopPositionBarAlways = 2;
    public const int DefaultStopPositionBarMode = StopPositionBarApproachOnly;

    public int PanelScalePercent { get; private set; } = DefaultPanelScalePercent;
    public int PanelOffsetXPercent { get; private set; } = DefaultPanelOffsetPercent;
    public int PanelOffsetYPercent { get; private set; } = DefaultPanelOffsetPercent;
    public int CameraShakePercent { get; private set; } = DefaultCameraShakePercent;
    public int SwipeNotchDistancePercent { get; private set; } =
        DefaultSwipeNotchDistancePercent;
    public int StopPositionBarMode { get; private set; } =
        DefaultStopPositionBarMode;

    private void Awake()
    {
        Active = this;
        LoadSettings();
    }

    private void OnDestroy()
    {
        if (Active == this) Active = null;
    }

    internal static int ClampPanelScalePercent(int value)
    {
        return value < 70 ? 70 : (value > 150 ? 150 : value);
    }

    internal static int ClampPanelOffsetPercent(int value)
    {
        return value < -25 ? -25 : (value > 25 ? 25 : value);
    }

    internal static int ClampCameraShakePercent(int value)
    {
        return value < 0 ? 0 : (value > 100 ? 100 : value);
    }

    internal static int ClampSwipeNotchDistancePercent(int value)
    {
        return value < 6 ? 6 : (value > 20 ? 20 : value);
    }

    internal static int ClampStopPositionBarMode(int value)
    {
        return value < StopPositionBarOff ? StopPositionBarOff :
            (value > StopPositionBarAlways ? StopPositionBarAlways : value);
    }

    public static string StopPositionBarModeLabel(int mode)
    {
        switch (ClampStopPositionBarMode(mode))
        {
            case StopPositionBarOff: return "オフ";
            case StopPositionBarAlways: return "常時";
            default: return "接近時のみ";
        }
    }

    public void SetPanelScalePercent(int value)
    {
        PanelScalePercent = ClampPanelScalePercent(value);
        SaveSettings();
    }

    public void SetPanelOffsetXPercent(int value)
    {
        PanelOffsetXPercent = ClampPanelOffsetPercent(value);
        SaveSettings();
    }

    public void SetPanelOffsetYPercent(int value)
    {
        PanelOffsetYPercent = ClampPanelOffsetPercent(value);
        SaveSettings();
    }

    public void SetCameraShakePercent(int value)
    {
        CameraShakePercent = ClampCameraShakePercent(value);
        SaveSettings();
    }

    public void SetSwipeNotchDistancePercent(int value)
    {
        SwipeNotchDistancePercent =
            ClampSwipeNotchDistancePercent(value);
        SaveSettings();
    }

    public void SetStopPositionBarMode(int value)
    {
        StopPositionBarMode = ClampStopPositionBarMode(value);
        SaveSettings();
    }

    public void ResetToDefaults()
    {
        PanelScalePercent = DefaultPanelScalePercent;
        PanelOffsetXPercent = DefaultPanelOffsetPercent;
        PanelOffsetYPercent = DefaultPanelOffsetPercent;
        CameraShakePercent = DefaultCameraShakePercent;
        SwipeNotchDistancePercent = DefaultSwipeNotchDistancePercent;
        StopPositionBarMode = DefaultStopPositionBarMode;
        SaveSettings();
    }

    private void LoadSettings()
    {
        PanelScalePercent = ClampPanelScalePercent(
            PlayerPrefs.GetInt("BveCab3.PanelScalePercent", DefaultPanelScalePercent));
        PanelOffsetXPercent = ClampPanelOffsetPercent(
            PlayerPrefs.GetInt("BveCab3.PanelOffsetXPercent", DefaultPanelOffsetPercent));
        PanelOffsetYPercent = ClampPanelOffsetPercent(
            PlayerPrefs.GetInt("BveCab3.PanelOffsetYPercent", DefaultPanelOffsetPercent));
        CameraShakePercent = ClampCameraShakePercent(
            PlayerPrefs.GetInt("BveCab2.CameraShakePercent", DefaultCameraShakePercent));
        SwipeNotchDistancePercent = ClampSwipeNotchDistancePercent(
            PlayerPrefs.GetInt("BveCab3.SwipeNotchDistancePercent",
                DefaultSwipeNotchDistancePercent));
        StopPositionBarMode = ClampStopPositionBarMode(
            PlayerPrefs.GetInt("BveCab3.StopPositionBarMode",
                DefaultStopPositionBarMode));
    }

    private void SaveSettings()
    {
        PlayerPrefs.SetInt("BveCab3.PanelScalePercent", PanelScalePercent);
        PlayerPrefs.SetInt("BveCab3.PanelOffsetXPercent", PanelOffsetXPercent);
        PlayerPrefs.SetInt("BveCab3.PanelOffsetYPercent", PanelOffsetYPercent);
        PlayerPrefs.SetInt("BveCab2.CameraShakePercent", CameraShakePercent);
        PlayerPrefs.SetInt("BveCab3.SwipeNotchDistancePercent",
            SwipeNotchDistancePercent);
        PlayerPrefs.SetInt("BveCab3.StopPositionBarMode",
            StopPositionBarMode);
        PlayerPrefs.Save();
    }

#if UNITY_2021_3_OR_NEWER
    public void AddSettingsControls(VisualElement parent)
    {
        if (parent == null) return;
        parent.Add(BveRuntimeUiToolkit.CreateLabel(
            "運転台パネルと揺れ", 20, true));
        AddSlider(parent, "パネルの大きさ", PanelScalePercent, 70f, 150f, "%",
            SetPanelScalePercent);
        AddSlider(parent, "パネルの左右位置", PanelOffsetXPercent, -25f, 25f, "%",
            SetPanelOffsetXPercent);
        AddSlider(parent, "パネルの上下位置", PanelOffsetYPercent, -25f, 25f, "%",
            SetPanelOffsetYPercent);
        AddSlider(parent, "走行時の揺れの強さ（0で揺れなし）",
            CameraShakePercent, 0f, 100f, "%", SetCameraShakePercent);
        AddSlider(parent, "スワイプで1段進む距離（画面高さの%・小さいほど敏感）",
            SwipeNotchDistancePercent, 6f, 20f, "%",
            SetSwipeNotchDistancePercent);
        AddStopPositionBarControls(parent);
        parent.Add(BveRuntimeUiToolkit.CreateSettingsButton(
            "運転台の設定を初期値に戻す", () =>
            {
                ResetToDefaults();
                // Rebuild is left to the host panel; values apply live and
                // the sliders refresh next time the panel is opened.
            }));
    }

    // Three large buttons, same shape as the shadow mode row: the
    // current choice stays readable in the label above them.
    private void AddStopPositionBarControls(VisualElement parent)
    {
        Label label = BveRuntimeUiToolkit.CreateLabel(
            "停止位置バー: " + StopPositionBarModeLabel(StopPositionBarMode),
            19, true);
        parent.Add(label);
        var row = new VisualElement();
        row.style.flexDirection = FlexDirection.Row;
        int[] modes =
        {
            StopPositionBarOff,
            StopPositionBarApproachOnly,
            StopPositionBarAlways
        };
        for (int i = 0; i < modes.Length; i++)
        {
            int mode = modes[i];
            Button button = BveRuntimeUiToolkit.CreateSettingsButton(
                StopPositionBarModeLabel(mode), () =>
                {
                    SetStopPositionBarMode(mode);
                    label.text = "停止位置バー: " +
                        StopPositionBarModeLabel(mode);
                });
            button.style.flexGrow = 1;
            row.Add(button);
        }
        parent.Add(row);
        parent.Add(BveRuntimeUiToolkit.CreateLabel(
            "接近時のみは次の停車駅まで300m以内で表示します。緑がドアの開く停止範囲内、オレンジが範囲外です。",
            14));
    }

    private static void AddSlider(VisualElement parent, string title,
        int initialValue, float minimum, float maximum, string unit,
        Action<int> setter)
    {
        Label valueLabel = BveRuntimeUiToolkit.CreateLabel(
            title + ": " + initialValue + unit, 19, true);
        parent.Add(valueLabel);
        var slider = new Slider(minimum, maximum);
        slider.value = initialValue;
        slider.style.minHeight = 64;
        slider.style.marginLeft = 8;
        slider.style.marginRight = 8;
        slider.style.marginTop = 2;
        slider.style.marginBottom = 10;
        slider.RegisterValueChangedCallback(evt =>
        {
            int next = Mathf.RoundToInt(evt.newValue);
            setter(next);
            valueLabel.text = title + ": " + next + unit;
        });
        parent.Add(slider);
    }
#endif
}
