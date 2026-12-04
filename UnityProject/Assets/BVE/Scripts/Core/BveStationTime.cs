using System;
using System.Globalization;

namespace BVE.Unity.Core
{
    public enum BveStationTimeKind
    {
        Unspecified,
        ClockTime,
        Pass,
        Terminal,
        Invalid
    }

    public struct BveStationTime
    {
        public BveStationTimeKind Kind;
        public int SecondsSinceMidnight;

        public static BveStationTime Parse(string value, bool arrival)
        {
            string text = (value ?? String.Empty).Trim();
            if (text.Length == 0)
                return new BveStationTime { Kind = BveStationTimeKind.Unspecified };
            if (arrival && String.Equals(text, "p", StringComparison.OrdinalIgnoreCase))
                return new BveStationTime { Kind = BveStationTimeKind.Pass };
            if (!arrival && String.Equals(text, "t", StringComparison.OrdinalIgnoreCase))
                return new BveStationTime { Kind = BveStationTimeKind.Terminal };

            TimeSpan parsed;
            string[] formats = { @"h\:mm\:ss", @"hh\:mm\:ss" };
            if (TimeSpan.TryParseExact(text, formats, CultureInfo.InvariantCulture, out parsed) &&
                parsed >= TimeSpan.Zero && parsed < TimeSpan.FromDays(1))
                return new BveStationTime
                {
                    Kind = BveStationTimeKind.ClockTime,
                    SecondsSinceMidnight = (int)parsed.TotalSeconds
                };
            return new BveStationTime { Kind = BveStationTimeKind.Invalid };
        }

        public string ToDisplayString()
        {
            if (Kind == BveStationTimeKind.Pass) return "通過";
            if (Kind == BveStationTimeKind.Terminal) return "終着";
            if (Kind == BveStationTimeKind.Unspecified) return "--:--:--";
            if (Kind == BveStationTimeKind.Invalid) return "時刻形式不明";
            TimeSpan time = TimeSpan.FromSeconds(SecondsSinceMidnight);
            return ((int)time.TotalHours).ToString("00", CultureInfo.InvariantCulture) +
                ":" + time.Minutes.ToString("00", CultureInfo.InvariantCulture) +
                ":" + time.Seconds.ToString("00", CultureInfo.InvariantCulture);
        }
    }
}
