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

            // Parse the three numeric fields directly instead of relying on
            // TimeSpan.TryParseExact overloads that vary between .NET profiles.
            // BVE station-list clock values use H:mm:ss or HH:mm:ss.
            string[] fields = text.Split(':');
            int hours;
            int minutes;
            int seconds;
            bool valid =
                fields.Length == 3 &&
                (fields[0].Length == 1 || fields[0].Length == 2) &&
                fields[1].Length == 2 &&
                fields[2].Length == 2 &&
                Int32.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out hours) &&
                Int32.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out minutes) &&
                Int32.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out seconds) &&
                hours >= 0 && hours < 24 &&
                minutes >= 0 && minutes < 60 &&
                seconds >= 0 && seconds < 60;

            if (valid)
                return new BveStationTime
                {
                    Kind = BveStationTimeKind.ClockTime,
                    SecondsSinceMidnight = hours * 3600 + minutes * 60 + seconds
                };

            return new BveStationTime { Kind = BveStationTimeKind.Invalid };
        }

        /// <summary>
        /// Converts a clock value to elapsed seconds from a service origin.
        /// A negative difference is interpreted as crossing midnight once.
        /// Non-clock values and invalid clock ranges are rejected.
        /// </summary>
        public bool TryGetOffsetSeconds(int originSecondsSinceMidnight,
            out int offsetSeconds)
        {
            offsetSeconds = 0;
            if (Kind != BveStationTimeKind.ClockTime ||
                SecondsSinceMidnight < 0 || SecondsSinceMidnight >= 86400 ||
                originSecondsSinceMidnight < 0 || originSecondsSinceMidnight >= 86400)
                return false;

            offsetSeconds = SecondsSinceMidnight - originSecondsSinceMidnight;
            if (offsetSeconds < 0) offsetSeconds += 86400;
            return true;
        }

        public string ToDisplayString()
        {
            if (Kind == BveStationTimeKind.Pass) return "通過";
            if (Kind == BveStationTimeKind.Terminal) return "終着";
            if (Kind == BveStationTimeKind.Unspecified) return "--:--:--";
            if (Kind == BveStationTimeKind.Invalid) return "時刻形式不明";
            int hours = SecondsSinceMidnight / 3600;
            int minutes = (SecondsSinceMidnight / 60) % 60;
            int seconds = SecondsSinceMidnight % 60;
            return hours.ToString("00", CultureInfo.InvariantCulture) +
                ":" + minutes.ToString("00", CultureInfo.InvariantCulture) +
                ":" + seconds.ToString("00", CultureInfo.InvariantCulture);
        }
    }
}
