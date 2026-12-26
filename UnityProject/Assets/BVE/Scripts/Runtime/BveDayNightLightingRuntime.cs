using System;
using UnityEngine;
#if UNITY_2021_3_OR_NEWER
using UnityEngine.UIElements;
#endif

/// <summary>
/// Controls the sun direction, direct light, ambient light and shadow strength
/// for selectable time-of-day presets. The selected clock time is persisted.
/// </summary>
public sealed class BveDayNightLightingRuntime : MonoBehaviour
{
    public static BveDayNightLightingRuntime Active { get; private set; }

    public float TimeOfDayHours { get; private set; } = 12f;
    public float ScheduleStartHours { get; private set; } = 12f;
    public bool ScheduleLinked { get; private set; }
    private double scheduleElapsedSeconds;
    private float activeScheduleStartHours = 12f;
    private Light sunLight;
    private bool panelVisible;
#if UNITY_2021_3_OR_NEWER
    private Label settingsTimeLabel;
    private Button settingsModeButton;
    private Slider settingsTimeSlider;
    private float settingsRefreshElapsed;
#endif

    private void OnDestroy()
    {
        if (Active == this)
            Active = null;
    }

    private void Awake()
    {
        Active = this;
        int savedMinutes = PlayerPrefs.GetInt("BveWorld.TimeOfDayMinutes", 720);
        int savedStartMinutes = PlayerPrefs.GetInt("BveWorld.ScheduleStartMinutes", savedMinutes);
        ScheduleStartHours = Clamp(savedStartMinutes / 60f, 0f, 24f);
        ScheduleLinked = PlayerPrefs.GetInt("BveWorld.ScheduleLinked", 0) != 0;
        TimeOfDayHours = ScheduleLinked ? ScheduleStartHours :
            Clamp(savedMinutes / 60f, 0f, 24f);
        scheduleElapsedSeconds = 0.0;
        activeScheduleStartHours = ScheduleStartHours;
        Apply();
    }

    public void ConfigureLight(Light light)
    {
        sunLight = light;
        Apply();
    }

    public void SetTimeOfDay(float hour)
    {
        TimeOfDayHours = NormalizeHour(hour);
        if (ScheduleLinked)
        {
            ScheduleStartHours = TimeOfDayHours;
            scheduleElapsedSeconds = 0.0;
            activeScheduleStartHours = ScheduleStartHours;
            SaveScheduleStart();
        }
        PlayerPrefs.SetInt("BveWorld.TimeOfDayMinutes",
            (int)Math.Round(TimeOfDayHours * 60f));
        PlayerPrefs.Save();
        Apply();
    }

    public void SetTimeMode(bool scheduleLinked)
    {
        ScheduleLinked = scheduleLinked;
        scheduleElapsedSeconds = 0.0;
        activeScheduleStartHours = TimeOfDayHours;
        if (ScheduleLinked)
        {
            ScheduleStartHours = TimeOfDayHours;
            SaveScheduleStart();
        }
        PlayerPrefs.SetInt("BveWorld.ScheduleLinked", ScheduleLinked ? 1 : 0);
        PlayerPrefs.Save();
        Apply();
    }

    /// <summary>
    /// Sets the timetable departure/initial clock time and restarts the
    /// schedule-driven clock. A timetable parser can call this when available.
    /// </summary>
    public void SetScheduleStartTime(float hour)
    {
        ScheduleStartHours = NormalizeHour(hour);
        scheduleElapsedSeconds = 0.0;
        activeScheduleStartHours = ScheduleStartHours;
        TimeOfDayHours = ScheduleStartHours;
        SaveScheduleStart();
        Apply();
    }

    /// <summary>
    /// Starts a fresh driving session. In schedule-linked mode, each new run
    /// begins at the configured departure time instead of inheriting the
    /// elapsed time from a previous route. Manual time remains untouched.
    /// </summary>
    public void BeginDrivingSession()
    {
        BeginDrivingSession(false, 0f);
    }

    /// <summary>
    /// Starts a run using the route's first departure time when one was
    /// successfully parsed. The user's saved manual/default start remains
    /// unchanged; the route value applies only to this driving session.
    /// </summary>
    public void BeginDrivingSession(bool hasRouteDepartureTime,
        float routeDepartureTimeHours)
    {
        if (!ScheduleLinked)
            return;
        scheduleElapsedSeconds = 0.0;
        activeScheduleStartHours = hasRouteDepartureTime
            ? WrapServiceDayHour(routeDepartureTimeHours)
            : ScheduleStartHours;
        TimeOfDayHours = activeScheduleStartHours;
        Apply();
    }

    /// <summary>
    /// Advances the in-game clock by simulation time, not wall-clock time.
    /// The driving runtime calls this only after a successful simulation step.
    /// </summary>
    public void AdvanceScheduleClock(double simulationDeltaSeconds)
    {
        if (!ScheduleLinked || simulationDeltaSeconds <= 0.0 ||
            double.IsNaN(simulationDeltaSeconds) ||
            double.IsInfinity(simulationDeltaSeconds))
            return;

        scheduleElapsedSeconds += simulationDeltaSeconds;
        double totalHours = activeScheduleStartHours + scheduleElapsedSeconds / 3600.0;
        TimeOfDayHours = (float)(totalHours % 24.0);
        Apply();
    }

    private void SaveScheduleStart()
    {
        PlayerPrefs.SetInt("BveWorld.ScheduleStartMinutes",
            (int)Math.Round(ScheduleStartHours * 60f));
        PlayerPrefs.Save();
    }

    public void SetMorning() { SetTimeOfDay(7.5f); }
    public void SetNoon() { SetTimeOfDay(12f); }
    public void SetEvening() { SetTimeOfDay(17.5f); }
    public void SetNight() { SetTimeOfDay(22f); }

    public void Apply()
    {
        float elevation;
        float intensity;
        float shadowStrength;
        Color directColor;
        Color ambientColor;
        Evaluate(TimeOfDayHours, out elevation, out intensity,
            out shadowStrength, out directColor, out ambientColor);

        if (sunLight != null)
        {
            // A directional light points along its local forward axis.
            // Below-horizon angles naturally remove daytime direct illumination.
            sunLight.transform.rotation = Quaternion.Euler(
                90f - elevation, TimeOfDayHours * 15f - 90f, 0f);
            sunLight.color = directColor;
            sunLight.intensity = intensity;
            sunLight.shadowStrength = shadowStrength;
            sunLight.enabled = elevation > 0.05f;
        }

        // ambientLight is only honoured in Color (Flat) mode; in the
        // default Skybox mode Unity derives ambient from the skybox and
        // silently ignores the colour set here, which can leave scenery
        // washed out by a bright default sky.
        RenderSettings.ambientMode =
            UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = ambientColor;
        // The BVE scenery shader is unlit (texture x diffuse x vertex
        // colour); day/night reaches it through this global tint,
        // which combines ambient with the direct sun contribution so
        // noon stays near the authored texture brightness (~1.0) and
        // night dims to the ambient level.
        Color tint = new Color(
            Clamp(ambientColor.r + directColor.r * intensity * 0.85f,
                0f, 1.15f),
            Clamp(ambientColor.g + directColor.g * intensity * 0.85f,
                0f, 1.15f),
            Clamp(ambientColor.b + directColor.b * intensity * 0.85f,
                0f, 1.15f),
            1f);
        Shader.SetGlobalColor("_BveLightColor", tint);
        // BVE route Fog.* commands are not modelled yet; never let a
        // scene-default fog wash near scenery out to white.
        RenderSettings.fog = false;
    }

    public static float NormalizeHour(float hour)
    {
        if (float.IsNaN(hour) || float.IsInfinity(hour))
            return 12f;
        return Clamp(hour, 0f, 24f);
    }

    private static float WrapServiceDayHour(float hour)
    {
        if (float.IsNaN(hour) || float.IsInfinity(hour))
            return 12f;
        float wrapped = hour % 24f;
        if (wrapped < 0f) wrapped += 24f;
        return wrapped;
    }

    public static void Evaluate(
        float hour,
        out float elevation,
        out float intensity,
        out float shadowStrength,
        out Color directColor,
        out Color ambientColor)
    {
        hour = NormalizeHour(hour);
        Color nightDirect = new Color(0.38f, 0.48f, 0.72f, 1f);
        Color dawnDirect = new Color(1f, 0.58f, 0.32f, 1f);
        Color dayDirect = new Color(1f, 0.96f, 0.86f, 1f);
        Color nightAmbient = new Color(0.035f, 0.055f, 0.11f, 1f);
        Color dawnAmbient = new Color(0.28f, 0.22f, 0.22f, 1f);
        // BVE textures are authored near-final brightness; ambient plus a
        // strong sun on top washed light scenery (ballast, catenary poles,
        // ground) out to white on device. Keep the total near 1.0.
        Color dayAmbient = new Color(0.42f, 0.45f, 0.50f, 1f);

        if (hour < 6f)
        {
            float t = hour / 6f;
            elevation = -18f + 23f * t;
            intensity = 0.08f + 0.32f * t;
            shadowStrength = 0.12f + 0.38f * t;
            directColor = Lerp(nightDirect, dawnDirect, t);
            ambientColor = Lerp(nightAmbient, dawnAmbient, t);
        }
        else if (hour < 12f)
        {
            float t = (hour - 6f) / 6f;
            elevation = 5f + 60f * t;
            intensity = 0.20f + 0.35f * t;
            shadowStrength = 0.5f + 0.35f * t;
            directColor = Lerp(dawnDirect, dayDirect, t);
            ambientColor = Lerp(dawnAmbient, dayAmbient, t);
        }
        else if (hour < 18f)
        {
            float t = (hour - 12f) / 6f;
            elevation = 65f - 60f * t;
            intensity = 0.55f - 0.35f * t;
            shadowStrength = 0.85f - 0.35f * t;
            directColor = Lerp(dayDirect, dawnDirect, t);
            ambientColor = Lerp(dayAmbient, dawnAmbient, t);
        }
        else
        {
            float t = (hour - 18f) / 6f;
            elevation = 5f - 23f * t;
            intensity = 0.4f - 0.32f * t;
            shadowStrength = 0.5f - 0.38f * t;
            directColor = Lerp(dawnDirect, nightDirect, t);
            ambientColor = Lerp(dawnAmbient, nightAmbient, t);
        }
    }

#if UNITY_2021_3_OR_NEWER
    /// <summary>
    /// Adds the time controls to the shared application settings panel.
    /// A separate full-screen UIDocument is deliberately not created here:
    /// it would sit above the home settings layer and intercept touch input.
    /// </summary>
    public void AddSettingsControls(VisualElement parent)
    {
        if (parent == null) return;

        settingsTimeLabel = BveRuntimeUiToolkit.CreateLabel(
            "現在時刻: " + FormatTime(TimeOfDayHours), 18, true);
        parent.Add(settingsTimeLabel);

        settingsModeButton = BveRuntimeUiToolkit.CreateSettingsButton(
            ScheduleLinked ? "ダイヤ連動（運転時間に合わせて進行）" : "手動設定（時刻を固定）",
            () =>
            {
                SetTimeMode(!ScheduleLinked);
                SyncSettingsTimeSlider();
                RefreshSettingsTimeControls();
            });
                parent.Add(settingsModeButton);

        parent.Add(BveRuntimeUiToolkit.CreateLabel(
            "時間帯プリセット", 16, true));
        var presets = new VisualElement();
        presets.style.flexDirection = FlexDirection.Row;
        Button morning = BveRuntimeUiToolkit.CreateSettingsButton("朝", () => SetPresetFromSettings(7.5f));
        Button noon = BveRuntimeUiToolkit.CreateSettingsButton("昼", () => SetPresetFromSettings(12f));
        Button evening = BveRuntimeUiToolkit.CreateSettingsButton("夕方", () => SetPresetFromSettings(17.5f));
        Button night = BveRuntimeUiToolkit.CreateSettingsButton("夜", () => SetPresetFromSettings(22f));
        morning.style.flexGrow = 1;
        noon.style.flexGrow = 1;
        evening.style.flexGrow = 1;
        night.style.flexGrow = 1;
        presets.Add(morning);
        presets.Add(noon);
        presets.Add(evening);
        presets.Add(night);
        parent.Add(presets);

        parent.Add(BveRuntimeUiToolkit.CreateLabel(
            "手動モードでは現在時刻、ダイヤ連動モードでは発車時刻を指定します。", 14));
        settingsTimeSlider = new Slider("時刻", 0f, 24f);
        settingsTimeSlider.value = ScheduleLinked ? ScheduleStartHours : TimeOfDayHours;
        settingsTimeSlider.style.minHeight = 64;
        settingsTimeSlider.style.fontSize = 20;
        settingsTimeSlider.style.marginLeft = 8;
        settingsTimeSlider.style.marginRight = 8;
        settingsTimeSlider.style.marginBottom = 10;
        settingsTimeSlider.RegisterValueChangedCallback(evt =>
        {
            if (ScheduleLinked) SetScheduleStartTime(evt.newValue);
            else SetTimeOfDay(evt.newValue);
            RefreshSettingsTimeControls();
        });
        parent.Add(settingsTimeSlider);
        parent.Add(BveRuntimeUiToolkit.CreateLabel(
            "ダイヤ連動を選ぶと、運転中はシミュレーション時間に合わせて時刻が進みます。", 14));
    }

    private void SetPresetFromSettings(float hour)
    {
        if (ScheduleLinked) SetScheduleStartTime(hour);
        else SetTimeOfDay(hour);
        SyncSettingsTimeSlider();
        RefreshSettingsTimeControls();
    }

    private void SyncSettingsTimeSlider()
    {
        if (settingsTimeSlider != null)
            settingsTimeSlider.SetValueWithoutNotify(
                ScheduleLinked ? ScheduleStartHours : TimeOfDayHours);
    }

    private void RefreshSettingsTimeControls()
    {
        if (settingsTimeLabel != null)
            settingsTimeLabel.text = "現在時刻: " + FormatTime(TimeOfDayHours);
        if (settingsModeButton != null)
            settingsModeButton.text = ScheduleLinked
                ? "ダイヤ連動（運転時間に合わせて進行）"
                : "手動設定（時刻を固定）";
    }

    private void Update()
    {
        settingsRefreshElapsed += Time.unscaledDeltaTime;
        if (settingsRefreshElapsed >= 0.25f)
        {
            settingsRefreshElapsed = 0f;
            RefreshSettingsTimeControls();
        }
    }
#endif

#if !UNITY_2021_3_OR_NEWER
    private void OnGUI()
    {
        if (GUI.Button(new Rect(116f, 12f, 94f, 42f), "時間帯"))
            panelVisible = !panelVisible;
        if (GUI.Button(new Rect(216f, 12f, 112f, 42f),
            ScheduleLinked ? "ダイヤ連動" : "手動設定"))
            SetTimeMode(!ScheduleLinked);
        if (!panelVisible)
            return;

        float width = Screen.width - 24f;
        if (width > 330f) width = 330f;
        if (width < 220f) width = 220f;
        GUI.Box(new Rect(12f, 60f, width, 142f),
            ScheduleLinked ? "ダイヤ連動・太陽・環境光" : "手動時刻・太陽・環境光");
        float buttonWidth = (width - 20f) / 4f;
        float y = 88f;
        if (GUI.Button(new Rect(17f, y, buttonWidth, 30f), "朝"))
            SetMorning();
        if (GUI.Button(new Rect(17f + buttonWidth, y, buttonWidth, 30f), "昼"))
            SetNoon();
        if (GUI.Button(new Rect(17f + buttonWidth * 2f, y, buttonWidth, 30f), "夕方"))
            SetEvening();
        if (GUI.Button(new Rect(17f + buttonWidth * 3f, y, buttonWidth, 30f), "夜"))
            SetNight();

        GUI.Label(new Rect(20f, 126f, 64f, 24f),
            FormatTime(TimeOfDayHours));
        float sliderValue = ScheduleLinked ? ScheduleStartHours : TimeOfDayHours;
        float selected = GUI.HorizontalSlider(
            new Rect(86f, 128f, width - 100f, 22f),
            sliderValue, 0f, 24f);
        if (Math.Abs(selected - sliderValue) >= 1f / 120f)
        {
            if (ScheduleLinked) SetScheduleStartTime(selected);
            else SetTimeOfDay(selected);
        }
        GUI.Label(new Rect(20f, 164f, width - 28f, 24f),
            ScheduleLinked ? "運転時間に合わせて時刻が進みます（スライダーは発車時刻）" :
            "手動設定：時刻を固定して太陽の位置を調整します");
    }

#endif

    public static string FormatTime(float hour)
    {
        double normalizedHour = NormalizeHour(hour);
        // 24:00 is midnight, not 23:59. Preserve the slider's 0..24 range
        // while displaying the endpoint as 00:00 on the clock.
        if (normalizedHour >= 24.0) normalizedHour = 0.0;
        int minutes = (int)Math.Round(normalizedHour * 60.0);
        if (minutes >= 1440) minutes = 0;
        return (minutes / 60).ToString("00") + ":" +
            (minutes % 60).ToString("00");
    }

    private static Color Lerp(Color a, Color b, float t)
    {
        t = Clamp(t, 0f, 1f);
        return new Color(
            a.r + (b.r - a.r) * t,
            a.g + (b.g - a.g) * t,
            a.b + (b.b - a.b) * t,
            a.a + (b.a - a.a) * t);
    }

    private static float Clamp(float value, float min, float max)
    {
        return value < min ? min : (value > max ? max : value);
    }
}
