using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>
/// Safe first-stage parser for BVE Panel2.cfg. It retains panel geometry,
/// needle and pilot-lamp definitions without executing arbitrary file paths.
/// Image rendering and the full BVE subject catalogue are handled separately.
/// </summary>
public enum BvePanel2ElementType
{
    Needle,
    PilotLamp,
    DigitalGauge,
    DigitalNumber
}

public sealed class BvePanel2Element
{
    public BvePanel2ElementType Type;
    public string Subject = string.Empty;
    public string DaytimeImagePath = string.Empty;
    public string NighttimeImagePath = string.Empty;
    public double LocationX;
    public double LocationY;
    public double OriginX;
    public double OriginY;
    public bool HasOrigin;
    public double Minimum;
    public double Maximum = 1000.0;
    public double InitialAngle = -120.0;
    public double LastAngle = 120.0;
    public double Radius;
    public double Interval;
    public double Step;
    public double NaturalFrequency;
    public double DampingRatio;
    public bool HasNaturalFrequency;
    public bool HasDampingRatio;
    public double TiltX;
    public double TiltY;
    public bool StopPin;
    public string Color = "FFFFFF";
    public string TransparentColor = "0000FF";
    public int Layer;
}

public sealed class BvePanel2ConfigDocument
{
    public string SourcePath = string.Empty;
    public int Width;
    public int Height;
    public bool HasExplicitResolutionHeight;
    public double CenterX;
    public double CenterY;
    public double Left;
    public double Right;
    public double Top;
    public double Bottom;
    public double PanelOriginX;
    public double PanelOriginY;
    public double Perspective = 1.0;
    public string TransparentColor = "0000FF";
    public string DaytimeBackgroundPath = string.Empty;
    public string NighttimeBackgroundPath = string.Empty;
    public readonly List<BvePanel2Element> Elements = new List<BvePanel2Element>();
    public readonly List<string> Diagnostics = new List<string>();
    /// <summary>
    /// Non-fatal problems (for example an unsupported section that was
    /// skipped). Warnings never invalidate an otherwise usable panel.
    /// </summary>
    public readonly List<string> Warnings = new List<string>();
    /// <summary>The accepted format header, for example
    /// "BveTs Instrument Panel 2.00". Empty when no header was accepted.</summary>
    public string Header = string.Empty;
    public bool IsValid;
}

public static class BvePanel2ConfigParser
{
    private const int MaximumTextLength = 1024 * 1024;
    private const int MaximumElements = 512;

    // Panel format headers seen in real BVE 5.x vehicle data. BVE 5.8/6 use
    // Instrument Panel 2.01, but the far more common 2.00 header (BVE
    // 5.4-5.6 era vehicles) describes the same section/key layout and must
    // not be rejected. "Version 1.0" is the BVE 5.3-era panel header and
    // "BveTs Panel 2.0" is a legacy spelling kept for existing fixtures.
    private static readonly string[] AcceptedHeaders =
    {
        "BveTs Instrument Panel 2.01",
        "BveTs Instrument Panel 2.00",
        "BveTs Panel 2.0",
        "Version 1.0"
    };

    private static bool IsAcceptedHeader(string format)
    {
        for (int i = 0; i < AcceptedHeaders.Length; i++)
            if (string.Equals(format, AcceptedHeaders[i],
                StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    public static BvePanel2ConfigDocument Parse(string sourcePath, string text)
    {
        var result = new BvePanel2ConfigDocument { SourcePath = sourcePath ?? string.Empty };
        string normalizedSource;
        if (!BveScenarioReferenceResolver.TryNormalizeTreePath(sourcePath, out normalizedSource))
        {
            result.Diagnostics.Add("Panel2.cfg の配置パスが不正です。");
            return result;
        }
        if (string.IsNullOrEmpty(text) || text.Length > MaximumTextLength)
        {
            result.Diagnostics.Add("Panel2.cfg が空、またはサイズ上限を超えています。");
            return result;
        }

        string directory = GetDirectory(normalizedSource);
        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        bool headerSeen = false;
        string section = string.Empty;
        BvePanel2Element current = null;

        for (int i = 0; i < lines.Length; i++)
        {
            string line = StripComment(lines[i]).Trim().TrimStart('\uFEFF');
            if (line.Length == 0) continue;

            if (!headerSeen)
            {
                int colon = line.IndexOf(':');
                string format = colon < 0 ? line : line.Substring(0, colon).Trim();
                if (!IsAcceptedHeader(format))
                {
                    result.Diagnostics.Add(
                        "Panel2.cfg の形式ヘッダーが正しくありません: " + format);
                    return result;
                }
                result.Header = format;
                headerSeen = true;
                continue;
            }

            if (line[0] == '[' && line[line.Length - 1] == ']')
            {
                section = line.Substring(1, line.Length - 2).Trim();
                current = null;
                if (string.Equals(section, "Needle", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(section, "PilotLamp", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(section, "DigitalGauge", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(section, "DigitalNumber", StringComparison.OrdinalIgnoreCase))
                {
                    if (result.Elements.Count >= MaximumElements)
                    {
                        result.Diagnostics.Add("Panel2.cfg の要素数が上限を超えています。");
                        break;
                    }
                    BvePanel2ElementType type;
                    Enum.TryParse(section, true, out type);
                    current = new BvePanel2Element { Type = type };
                    result.Elements.Add(current);
                }
                else if (!string.Equals(section, "This", StringComparison.OrdinalIgnoreCase))
                {
                    // Standard Panel2 sections this parser does not render
                    // yet (LinearGauge, Timetable, ...) must not discard the
                    // whole panel; skip the section and warn instead.
                    result.Warnings.Add((i + 1) + "行目: 未対応セクションを無視しました: " + section);
                }
                continue;
            }

            int equals = line.IndexOf('=');
            if (equals <= 0)
            {
                result.Diagnostics.Add((i + 1) + "行目: key=value 形式ではありません。");
                continue;
            }
            string key = line.Substring(0, equals).Trim();
            string value = line.Substring(equals + 1).Trim();
            if (string.Equals(section, "This", StringComparison.OrdinalIgnoreCase))
                ParsePanelKey(result, key, value, directory, i + 1);
            else if (current != null)
                ParseElementKey(result, current, key, value, directory, i + 1);
        }

        if (!headerSeen)
            result.Diagnostics.Add("Panel2.cfg のヘッダーがありません。");
        if (result.Width <= 0 || result.Width > 8192 ||
            (result.HasExplicitResolutionHeight &&
             (result.Height <= 0 || result.Height > 8192)))
            result.Diagnostics.Add("Panel2.cfg の Resolution（横幅または高さ）が不正です。");

        // Element-level problems must not discard the whole panel. Real
        // vehicle packs disable unwanted lamps/needles by commenting out
        // their DaytimeImage (or every key), and BVE simply does not draw
        // that element. Demote such elements to warnings and drop them;
        // only panel-wide problems (header, Resolution, element count)
        // stay fatal. This alone makes 43 Hankyu vehicles (kei 5300/6300/
        // 7300 series) show their Panel2 instead of the basic fallback.
        for (int i = result.Elements.Count - 1; i >= 0; i--)
        {
            BvePanel2Element element = result.Elements[i];
            string problem = null;
            if (string.IsNullOrEmpty(element.Subject))
                problem = "Subject がありません";
            else if ((element.Type == BvePanel2ElementType.PilotLamp ||
                 element.Type == BvePanel2ElementType.Needle ||
                 element.Type == BvePanel2ElementType.DigitalNumber) &&
                string.IsNullOrEmpty(element.DaytimeImagePath) &&
                string.IsNullOrEmpty(element.NighttimeImagePath))
                problem = "DaytimeImage が指定されていません";
            else if ((element.Type == BvePanel2ElementType.Needle ||
                 element.Type == BvePanel2ElementType.DigitalGauge) &&
                element.Maximum <= element.Minimum)
                problem = "Maximum が Minimum 以下です";
            else if (element.Type == BvePanel2ElementType.DigitalGauge &&
                Math.Abs(element.Radius) <= 0)
                problem = "Radius が 0 です";
            else if ((element.Type == BvePanel2ElementType.Needle ||
                 element.Type == BvePanel2ElementType.DigitalGauge) &&
                Math.Abs(element.LastAngle - element.InitialAngle) > 360.0)
                problem = "InitialAngle と LastAngle の差が 360 度を超えています";
            else if (element.Type == BvePanel2ElementType.DigitalNumber &&
                element.Interval <= 0)
                problem = "Interval が正の値ではありません";
            else if (element.HasNaturalFrequency && element.NaturalFrequency < 0)
                problem = "NaturalFreq が負です";
            else if (element.HasDampingRatio && element.DampingRatio < 0)
                problem = "DampingRatio が負です";
            if (problem != null)
            {
                result.Warnings.Add("要素を無効化しました: " + element.Type +
                    (string.IsNullOrEmpty(element.Subject)
                        ? string.Empty : " Subject=" + element.Subject) +
                    "（" + problem + "）");
                result.Elements.RemoveAt(i);
            }
        }

        result.IsValid = headerSeen && result.Diagnostics.Count == 0;
        return result;
    }

    private static void ParsePanelKey(BvePanel2ConfigDocument result,
        string key, string value, string directory, int line)
    {
        if (string.Equals(key, "Resolution", StringComparison.OrdinalIgnoreCase))
        {
            // BVE 5.8 specifies a single horizontal resolution. Accept the
            // earlier two-value variant as a compatibility extension for
            // existing project fixtures and non-standard panel files.
            string[] parts = value.Split(',');
            double width;
            if (parts.Length == 1 &&
                TryNumber(parts[0], out width) && IsInteger(width) &&
                width > 0 && width <= 8192)
            {
                result.Width = (int)width;
                result.Height = 0;
                result.HasExplicitResolutionHeight = false;
            }
            else
            {
                double height;
                if (parts.Length == 2 &&
                    TryNumber(parts[0], out width) &&
                    TryNumber(parts[1], out height) &&
                    IsInteger(width) && IsInteger(height) &&
                    width > 0 && width <= 8192 &&
                    height > 0 && height <= 8192)
                {
                    result.Width = (int)width;
                    result.Height = (int)height;
                    result.HasExplicitResolutionHeight = true;
                }
                else
                {
                    result.Diagnostics.Add(
                        line + "行目: Resolution は横幅の整数1値（または互換形式の横幅, 高さ）で指定してください。");
                }
            }
        }
        else if (string.Equals(key, "Left", StringComparison.OrdinalIgnoreCase))
            SetPanelNumber(result, value, line, "Left");
        else if (string.Equals(key, "Right", StringComparison.OrdinalIgnoreCase))
            SetPanelNumber(result, value, line, "Right");
        else if (string.Equals(key, "Top", StringComparison.OrdinalIgnoreCase))
            SetPanelNumber(result, value, line, "Top");
        else if (string.Equals(key, "Bottom", StringComparison.OrdinalIgnoreCase))
            SetPanelNumber(result, value, line, "Bottom");
        else if (string.Equals(key, "Origin", StringComparison.OrdinalIgnoreCase))
        {
            if (!TryPair(value, out result.PanelOriginX, out result.PanelOriginY))
                result.Diagnostics.Add(line + "行目: Origin が不正です。");
        }
        else if (string.Equals(key, "Perspective", StringComparison.OrdinalIgnoreCase))
        {
            if (!TryNumber(value, out result.Perspective) || result.Perspective <= 0)
                result.Diagnostics.Add(line + "行目: Perspective が不正です。");
        }
        else if (string.Equals(key, "TransparentColor", StringComparison.OrdinalIgnoreCase))
        {
            result.TransparentColor = NormalizeColor(value);
            if (result.TransparentColor.Length == 0)
                result.Diagnostics.Add(line + "行目: TransparentColor が不正です。");
        }
        else if (string.Equals(key, "Center", StringComparison.OrdinalIgnoreCase))
        {
            if (!TryPair(value, out result.CenterX, out result.CenterY))
                result.Diagnostics.Add(line + "行目: Center が不正です。");
        }
        else if (string.Equals(key, "DaytimeImage", StringComparison.OrdinalIgnoreCase))
            result.DaytimeBackgroundPath = ResolveImage(result, value, directory, line);
        else if (string.Equals(key, "NighttimeImage", StringComparison.OrdinalIgnoreCase))
            result.NighttimeBackgroundPath = ResolveImage(result, value, directory, line);
    }

    private static void ParseElementKey(BvePanel2ConfigDocument result,
        BvePanel2Element element, string key, string value, string directory, int line)
    {
        double number;
        if (string.Equals(key, "Subject", StringComparison.OrdinalIgnoreCase))
            element.Subject = value.Trim();
        else if (string.Equals(key, "Location", StringComparison.OrdinalIgnoreCase))
        {
            if (!TryPair(value, out element.LocationX, out element.LocationY))
                result.Diagnostics.Add(line + "行目: Location が不正です。");
        }
        else if (string.Equals(key, "Origin", StringComparison.OrdinalIgnoreCase))
        {
            if (!TryPair(value, out element.OriginX, out element.OriginY))
                result.Diagnostics.Add(line + "行目: Origin が不正です。");
            else
                element.HasOrigin = true;
        }
        else if (string.Equals(key, "DaytimeImage", StringComparison.OrdinalIgnoreCase))
            element.DaytimeImagePath = ResolveImage(result, value, directory, line);
        else if (string.Equals(key, "NighttimeImage", StringComparison.OrdinalIgnoreCase))
            element.NighttimeImagePath = ResolveImage(result, value, directory, line);
        else if (string.Equals(key, "Minimum", StringComparison.OrdinalIgnoreCase))
        {
            if (TryNumber(value, out number)) element.Minimum = number;
            else result.Diagnostics.Add(line + "行目: Minimum が不正です。");
        }
        else if (string.Equals(key, "Maximum", StringComparison.OrdinalIgnoreCase))
        {
            if (TryNumber(value, out number)) element.Maximum = number;
            else result.Diagnostics.Add(line + "行目: Maximum が不正です。");
        }
        else if (string.Equals(key, "InitialAngle", StringComparison.OrdinalIgnoreCase))
        {
            if (TryNumber(value, out number)) element.InitialAngle = number;
            else result.Diagnostics.Add(line + "行目: InitialAngle が不正です。");
        }
        else if (string.Equals(key, "LastAngle", StringComparison.OrdinalIgnoreCase))
        {
            if (TryNumber(value, out number)) element.LastAngle = number;
            else result.Diagnostics.Add(line + "行目: LastAngle が不正です。");
        }
        else if (string.Equals(key, "Radius", StringComparison.OrdinalIgnoreCase))
        {
            if (TryNumber(value, out number)) element.Radius = number;
            else result.Diagnostics.Add(line + "行目: Radius が不正です。");
        }
        else if (string.Equals(key, "Interval", StringComparison.OrdinalIgnoreCase))
        {
            if (TryNumber(value, out number)) element.Interval = number;
            else result.Diagnostics.Add(line + "行目: Interval が不正です。");
        }
        else if (string.Equals(key, "Step", StringComparison.OrdinalIgnoreCase))
        {
            if (TryNumber(value, out number)) element.Step = number;
            else result.Diagnostics.Add(line + "行目: Step が不正です。");
        }
        else if (string.Equals(key, "NaturalFreq", StringComparison.OrdinalIgnoreCase))
        {
            if (TryNumber(value, out number)) { element.NaturalFrequency = number; element.HasNaturalFrequency = true; }
            else result.Diagnostics.Add(line + "行目: NaturalFreq が不正です。");
        }
        else if (string.Equals(key, "DampingRatio", StringComparison.OrdinalIgnoreCase))
        {
            if (TryNumber(value, out number)) { element.DampingRatio = number; element.HasDampingRatio = true; }
            else result.Diagnostics.Add(line + "行目: DampingRatio が不正です。");
        }
        else if (string.Equals(key, "Tilt", StringComparison.OrdinalIgnoreCase))
        {
            if (!TryPair(value, out element.TiltX, out element.TiltY))
                result.Diagnostics.Add(line + "行目: Tilt が不正です。");
        }
        else if (string.Equals(key, "StopPin", StringComparison.OrdinalIgnoreCase))
        {
            bool stopPin;
            if (bool.TryParse(value, out stopPin)) element.StopPin = stopPin;
            else result.Diagnostics.Add(line + "行目: StopPin が不正です。");
        }
        else if (string.Equals(key, "Color", StringComparison.OrdinalIgnoreCase))
        {
            element.Color = NormalizeColor(value);
            if (element.Color.Length == 0)
                result.Diagnostics.Add(line + "行目: Color が不正です。");
        }
        else if (string.Equals(key, "TransparentColor", StringComparison.OrdinalIgnoreCase))
        {
            element.TransparentColor = NormalizeColor(value);
            if (element.TransparentColor.Length == 0)
                result.Diagnostics.Add(line + "行目: TransparentColor が不正です。");
        }
        else if (string.Equals(key, "Layer", StringComparison.OrdinalIgnoreCase))
        {
            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out element.Layer))
            {
                if (element.Layer < -10000 || element.Layer > 10000)
                    result.Diagnostics.Add(line + "行目: Layer が範囲外です。");
            }
            else result.Diagnostics.Add(line + "行目: Layer が不正です。");
        }
    }

    private static void SetPanelNumber(BvePanel2ConfigDocument result,
        string value, int line, string key)
    {
        double number;
        if (!TryNumber(value, out number))
        {
            result.Diagnostics.Add(line + "行目: " + key + " が不正です。");
            return;
        }
        if (key == "Left") result.Left = number;
        else if (key == "Right") result.Right = number;
        else if (key == "Top") result.Top = number;
        else if (key == "Bottom") result.Bottom = number;
    }

    private static string NormalizeColor(string value)
    {
        string color = (value ?? string.Empty).Trim().TrimStart('#');
        if (color.Length != 6) return string.Empty;
        for (int i = 0; i < color.Length; i++)
            if (!Uri.IsHexDigit(color[i])) return string.Empty;
        return color.ToUpperInvariant();
    }

    private static string ResolveImage(BvePanel2ConfigDocument result,
        string value, string directory, int line)
    {
        string path = value.Trim().Trim('"').Replace('\\', '/');
        string combined = directory.Length == 0 ? path : directory + "/" + path;
        string normalized;
        if (!BveScenarioReferenceResolver.TryNormalizeTreePath(combined, out normalized))
        {
            result.Diagnostics.Add(line + "行目: Scenarios フォルダー外への画像参照を拒否しました。");
            return string.Empty;
        }
        return normalized;
    }

    private static bool TryPair(string value, out double x, out double y)
    {
        x = y = 0;
        string[] parts = value.Split(',');
        return parts.Length == 2 && TryNumber(parts[0], out x) && TryNumber(parts[1], out y);
    }

    private static bool TryNumber(string value, out double number)
    {
        return double.TryParse(value.Trim(), NumberStyles.Float,
            CultureInfo.InvariantCulture, out number) &&
            !double.IsNaN(number) && !double.IsInfinity(number);
    }

    private static bool IsInteger(double value)
    {
        return Math.Abs(value - Math.Round(value)) < 0.000001;
    }

    private static string StripComment(string line)
    {
        if (line == null) return string.Empty;
        int semicolon = line.IndexOf(';');
        int hash = line.IndexOf('#');
        int comment = semicolon < 0 ? hash : (hash < 0 ? semicolon : Math.Min(semicolon, hash));
        return comment < 0 ? line : line.Substring(0, comment);
    }

    private static string GetDirectory(string path)
    {
        int slash = path.LastIndexOf('/');
        return slash < 0 ? string.Empty : path.Substring(0, slash);
    }
}
