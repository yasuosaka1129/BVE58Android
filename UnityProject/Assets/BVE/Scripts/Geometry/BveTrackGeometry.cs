using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BVE.Unity.Geometry
{
    /// <summary>
    /// Runtime alignment model. Chainage is metres; grade is per-mille; cant is metres.
    /// Transitions interpolate curvature linearly (Euler spiral approximation).
    /// A BVE command adapter must supply correctly interpreted elements.
    /// </summary>
    public sealed class BveTrackGeometry
    {
        [Serializable]
        public struct HorizontalElement
        {
            public double Start, End, StartRadius, EndRadius, TransitionIn, TransitionOut;
        }

        [Serializable]
        public struct ProfileElement
        {
            public double Start, End, StartValue, EndValue;
        }

        public struct TrackSample
        {
            public double Chainage;
            public Vector3 Position;
            public float HeadingRadians;
            public double Curvature;
            public double Radius;
            public double GradePermille;
            public double CantMeters;
        }

        private readonly List<HorizontalElement> horizontal;
        private readonly List<ProfileElement> grades;
        private readonly List<ProfileElement> cants;
        private readonly double step;

        public BveTrackGeometry(IEnumerable<HorizontalElement> horizontalElements,
            IEnumerable<ProfileElement> gradeElements = null,
            IEnumerable<ProfileElement> cantElements = null, double integrationStep = 0.25)
        {
            if (integrationStep < 0.02 || integrationStep > 2.0)
                throw new ArgumentOutOfRangeException(nameof(integrationStep));
            step = integrationStep;
            horizontal = (horizontalElements ?? Enumerable.Empty<HorizontalElement>())
                .OrderBy(e => e.Start).ToList();
            grades = (gradeElements ?? Enumerable.Empty<ProfileElement>())
                .OrderBy(e => e.Start).ToList();
            cants = (cantElements ?? Enumerable.Empty<ProfileElement>())
                .OrderBy(e => e.Start).ToList();
            Validate(horizontal.Select(e => Tuple.Create(e.Start, e.End)));
            Validate(grades.Select(e => Tuple.Create(e.Start, e.End)));
            Validate(cants.Select(e => Tuple.Create(e.Start, e.End)));
        }

        public TrackSample SampleAt(double chainage)
        {
            if (chainage < 0 || Double.IsNaN(chainage) || Double.IsInfinity(chainage))
                throw new ArgumentOutOfRangeException(nameof(chainage));

            double x = 0, z = 0, heading = 0;
            double y = 0, cursor = 0;
            while (cursor < chainage)
            {
                double ds = Math.Min(step, chainage - cursor);
                double k = (CurvatureAt(cursor + ds * 0.25) + CurvatureAt(cursor + ds * 0.75)) * 0.5;
                double mid = heading + k * ds * 0.5;
                x += Math.Sin(mid) * ds;
                z += Math.Cos(mid) * ds;
                heading += k * ds;
                y += GradeAt(cursor + ds * 0.5) / 1000.0 * ds;
                cursor += ds;
            }

            double curvature = CurvatureAt(chainage);
            return new TrackSample {
                Chainage = chainage,
                Position = new Vector3((float)x, (float)y, (float)z),
                HeadingRadians = (float)heading,
                Curvature = curvature,
                Radius = Math.Abs(curvature) < 1e-12 ? Double.PositiveInfinity : 1.0 / curvature,
                GradePermille = GradeAt(chainage),
                CantMeters = CantAt(chainage)
            };
        }

        public double CurvatureAt(double distance)
        {
            var e = horizontal.LastOrDefault(v => distance >= v.Start && distance <= v.End);
            if (e.End <= e.Start) return 0;
            double k0 = ToCurvature(e.StartRadius), k1 = ToCurvature(e.EndRadius);
            double entryEnd = e.Start + e.TransitionIn;
            double exitStart = e.End - e.TransitionOut;
            if (e.TransitionIn > 0 && distance < entryEnd)
                return Lerp(k0, k1, Clamp01((distance - e.Start) / e.TransitionIn));
            if (e.TransitionOut > 0 && distance > exitStart)
                return Lerp(k1, 0, Clamp01((distance - exitStart) / e.TransitionOut));
            return k1;
        }

        public double GradeAt(double distance) { return ProfileAt(grades, distance); }
        public double CantAt(double distance) { return ProfileAt(cants, distance); }

        private static double ProfileAt(List<ProfileElement> list, double distance)
        {
            var e = list.LastOrDefault(v => distance >= v.Start && distance <= v.End);
            if (e.End <= e.Start)
            {
                var previous = list.LastOrDefault(v => v.End < distance);
                return previous.End > previous.Start ? previous.EndValue : 0;
            }
            return Lerp(e.StartValue, e.EndValue, Clamp01((distance - e.Start) / (e.End - e.Start)));
        }

        private static double ToCurvature(double radius)
        {
            return Double.IsInfinity(radius) || Math.Abs(radius) < 1e-12 ? 0 : 1.0 / radius;
        }
        private static double Lerp(double a, double b, double t) { return a + (b - a) * t; }
        private static double Clamp01(double v) { return Math.Max(0, Math.Min(1, v)); }

        private static void Validate(IEnumerable<Tuple<double, double>> intervals)
        {
            double previousEnd = -1;
            foreach (var interval in intervals)
            {
                if (interval.Item1 < 0 || interval.Item2 <= interval.Item1)
                    throw new ArgumentException("Invalid track geometry interval.");
                if (interval.Item1 < previousEnd)
                    throw new ArgumentException("Overlapping track geometry intervals are not supported.");
                previousEnd = interval.Item2;
            }
        }
    }
}
