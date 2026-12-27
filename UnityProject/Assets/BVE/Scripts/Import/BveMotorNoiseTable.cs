using System;
using System.Collections.Generic;
using System.Globalization;

namespace BVE.Unity.Import
{
    /// <summary>
    /// BVE motor-noise table (bvets motor noise table 0.01 / BveTs Motor
    /// Noise Table 1.00), as referenced by MotorMaster's MParameter.txt
    /// [Power]/[Brake] Volume and Frequency entries. The first column is
    /// speed in km/h; each following column is one [Motor] sound index
    /// (the header row starting with '#' names the indices). Cells are
    /// sparse breakpoints: a column's value at a speed is linearly
    /// interpolated between its defined points. Volume columns clamp at
    /// their end points; frequency columns are playback-rate ratios that
    /// grow proportionally with speed, so they extrapolate linearly past
    /// the last point (a column defined as 0 at 0 km/h and 1 at 18 km/h
    /// plays at pitch speed/18).
    /// </summary>
    public sealed class BveMotorNoiseTable
    {
        private struct Point
        {
            public double SpeedKmh;
            public double Value;
        }

        private readonly Dictionary<int, List<Point>> columns =
            new Dictionary<int, List<Point>>();

        public int ColumnCount { get { return columns.Count; } }

        public bool HasColumn(int index)
        {
            List<Point> points;
            return columns.TryGetValue(index, out points) &&
                points.Count > 0;
        }

        /// <summary>
        /// The speed at which a column reaches its maximum value.
        /// Used to find the band that is about to take over when a
        /// table leaves departure essentially silent (5000系 band 1
        /// is 0 until 5 km/h and peaks at 10.6 km/h).
        /// </summary>
        public bool TryGetPeak(int index, out double speedKmh,
            out double value)
        {
            speedKmh = 0.0;
            value = 0.0;
            List<Point> points;
            if (!columns.TryGetValue(index, out points) ||
                points.Count == 0)
                return false;
            for (int i = 0; i < points.Count; i++)
                if (points[i].Value > value)
                {
                    value = points[i].Value;
                    speedKmh = points[i].SpeedKmh;
                }
            return value > 0.0;
        }

        public IEnumerable<int> Indices { get { return columns.Keys; } }

        public static BveMotorNoiseTable Parse(string text)
        {
            var table = new BveMotorNoiseTable();
            if (string.IsNullOrEmpty(text))
                return table;
            int[] columnIndices = null;
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n')
                .Split('\n');
            for (int lineIndex = 0; lineIndex < lines.Length; lineIndex++)
            {
                string line = lines[lineIndex].Trim();
                if (line.Length == 0)
                    continue;
                string[] cells = line.Split(',');
                if (cells.Length < 2)
                    continue;
                string first = cells[0].Trim();
                if (first.StartsWith("#", StringComparison.Ordinal))
                {
                    // Header row naming the sound index of each column.
                    // Comment rows with non-numeric names are ignored; a
                    // later numeric header replaces an earlier guess.
                    var parsed = new int[cells.Length - 1];
                    bool any = false;
                    for (int i = 1; i < cells.Length; i++)
                    {
                        int index;
                        if (int.TryParse(cells[i].Trim(),
                                NumberStyles.Integer,
                                CultureInfo.InvariantCulture, out index))
                        {
                            parsed[i - 1] = index;
                            any = true;
                        }
                        else
                        {
                            parsed[i - 1] = -1;
                        }
                    }
                    if (any)
                        columnIndices = parsed;
                    continue;
                }
                double speed;
                if (!double.TryParse(first, NumberStyles.Float,
                        CultureInfo.InvariantCulture, out speed))
                    continue; // table header line and other text
                if (columnIndices == null)
                {
                    // No index header: columns are indices 0,1,2,...
                    columnIndices = new int[cells.Length - 1];
                    for (int i = 0; i < columnIndices.Length; i++)
                        columnIndices[i] = i;
                }
                for (int i = 1; i < cells.Length &&
                     i - 1 < columnIndices.Length; i++)
                {
                    int index = columnIndices[i - 1];
                    if (index < 0)
                        continue;
                    string cell = cells[i].Trim();
                    if (cell.Length == 0)
                        continue;
                    double value;
                    if (!double.TryParse(cell, NumberStyles.Float,
                            CultureInfo.InvariantCulture, out value))
                        continue;
                    List<Point> points;
                    if (!table.columns.TryGetValue(index, out points))
                    {
                        points = new List<Point>();
                        table.columns[index] = points;
                    }
                    points.Add(new Point { SpeedKmh = speed, Value = value });
                }
            }
            foreach (List<Point> points in table.columns.Values)
                points.Sort(delegate(Point a, Point b)
                {
                    return a.SpeedKmh.CompareTo(b.SpeedKmh);
                });
            return table;
        }

        /// <summary>
        /// Interpolated column value at a speed. Returns false when the
        /// table has no column for the index. With extrapolate=false the
        /// value clamps at the end breakpoints (volume); with true it
        /// extends the last segment's slope (frequency/pitch), never
        /// below zero.
        /// </summary>
        public bool TryEvaluate(int index, double speedKmh,
            bool extrapolate, out double value)
        {
            value = 0.0;
            List<Point> points;
            if (!columns.TryGetValue(index, out points) || points.Count == 0)
                return false;
            if (speedKmh <= points[0].SpeedKmh)
            {
                if (extrapolate && points.Count > 1 &&
                    points[0].SpeedKmh > 0.0)
                {
                    // Frequency columns are proportional to speed through
                    // the origin even when the first breakpoint is above
                    // zero speed.
                    value = points[0].Value * speedKmh / points[0].SpeedKmh;
                }
                else
                {
                    value = points[0].Value;
                }
                if (value < 0.0) value = 0.0;
                return true;
            }
            for (int i = 1; i < points.Count; i++)
            {
                if (speedKmh <= points[i].SpeedKmh)
                {
                    double span = points[i].SpeedKmh - points[i - 1].SpeedKmh;
                    double t = span <= 0.0 ? 1.0
                        : (speedKmh - points[i - 1].SpeedKmh) / span;
                    value = points[i - 1].Value +
                        (points[i].Value - points[i - 1].Value) * t;
                    if (value < 0.0) value = 0.0;
                    return true;
                }
            }
            Point last = points[points.Count - 1];
            if (extrapolate && points.Count > 1)
            {
                Point previous = points[points.Count - 2];
                double span = last.SpeedKmh - previous.SpeedKmh;
                double slope = span <= 0.0 ? 0.0
                    : (last.Value - previous.Value) / span;
                value = last.Value + slope * (speedKmh - last.SpeedKmh);
            }
            else
            {
                value = last.Value;
            }
            if (value < 0.0) value = 0.0;
            return true;
        }
    }

    /// <summary>The four MotorMaster motor-noise tables plus master gain.</summary>
    public sealed class BveMotorNoiseTables
    {
        public BveMotorNoiseTable PowerVolume;
        public BveMotorNoiseTable PowerFrequency;
        public BveMotorNoiseTable BrakeVolume;
        public BveMotorNoiseTable BrakeFrequency;
        // [SoundMixing] MasterVolume in decibels, when present.
        public double MasterVolumeDb;
        public bool HasMasterVolume;
        // GearIndex ([VVVF]/[FWCH]) and FanIndex ([Fan]) band
        // indices: gear-mesh and cooling-fan sounds that keep
        // turning while coasting, unlike the excitation bands.
        public readonly List<int> GearIndices = new List<int>();
        public readonly List<int> FanIndices = new List<int>();

        public bool HasPowerTable
        {
            get
            {
                return PowerVolume != null && PowerVolume.ColumnCount > 0;
            }
        }
    }
}
