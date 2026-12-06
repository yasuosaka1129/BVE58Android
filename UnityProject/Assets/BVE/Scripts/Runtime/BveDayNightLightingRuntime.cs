using System;
using UnityEngine;

/// <summary>
/// Controls the sun direction, direct light, ambient light and shadow strength
/// for selectable time-of-day presets. The selected clock time is persisted.
/// </summary>
public sealed class BveDayNightLightingRuntime : MonoBehaviour
{
    public static BveDayNightLightingRuntime Active { get; private set; }

    public float TimeOfDayHours { get; private set; } = 12f;
    private Light sunLight;
    private bool panelVisible;

    private void Awake()
    {
        Active = this;
        int savedMinutes = PlayerPrefs.GetInt("BveWorld.TimeOfDayMinutes", 720);
        TimeOfDayHours = Clamp(savedMinutes / 60f, 0f, 24f);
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
        PlayerPrefs.SetInt("BveWorld.TimeOfDayMinutes",
            (int)Math.Round(TimeOfDayHours * 60f));
        PlayerPrefs.Save();
        Apply();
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

        RenderSettings.ambientLight = ambientColor;
    }

    public static float NormalizeHour(float hour)
    {
        if (float.IsNaN(hour) || float.IsInfinity(hour))
            return 12f;
        return Clamp(hour, 0f, 24f);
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
        Color dayAmbient = new Color(0.62f, 0.66f, 0.72f, 1f);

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
            intensity = 0.4f + 0.9f * t;
            shadowStrength = 0.5f + 0.35f * t;
            directColor = Lerp(dawnDirect, dayDirect, t);
            ambientColor = Lerp(dawnAmbient, dayAmbient, t);
        }
        else if (hour < 18f)
        {
            float t = (hour - 12f) / 6f;
            elevation = 65f - 60f * t;
            intensity = 1.3f - 0.9f * t;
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

    private void OnGUI()
    {
        if (GUI.Button(new Rect(116f, 12f, 94f, 42f), "時間帯"))
            panelVisible = !panelVisible;
        if (!panelVisible)
            return;

        float width = Screen.width - 24f;
        if (width > 330f) width = 330f;
        if (width < 220f) width = 220f;
        GUI.Box(new Rect(12f, 60f, width, 112f), "時刻・太陽・環境光");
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
        float selected = GUI.HorizontalSlider(
            new Rect(86f, 128f, width - 100f, 22f),
            TimeOfDayHours, 0f, 24f);
        if (Math.Abs(selected - TimeOfDayHours) >= 1f / 120f)
            SetTimeOfDay(selected);
    }

    public static string FormatTime(float hour)
    {
        int minutes = (int)Math.Round(NormalizeHour(hour) * 60f);
        if (minutes >= 1440) minutes = 1439;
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
