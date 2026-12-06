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
    /// Samples are cached incrementally so repeated train/camera queries do not reintegrate
    /// the entire alignment from chainage zero every frame.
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
            public bool UseHalfSineInterpolation;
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
            public double GaugeMeters;
        }

        private readonly List<HorizontalElement> horizontal;
        private readonly List<ProfileElement> grades;
        private readonly List<ProfileElement> cants;
        private readonly List<ProfileElement> gauges;
        private readonly List<ProfileElement> lateralOffsets;
        private readonly List<ProfileElement> verticalOffsets;
        private readonly List<TrackSample> sampleCache = new List<TrackSample>();
        private readonly double step;

        public BveTrackGeometry(IEnumerable<HorizontalElement> horizontalElements,
            IEnumerable<ProfileElement> gradeElements = null,
            IEnumerable<ProfileElement> cantElements = null, double integrationStep = 0.25,
            IEnumerable<ProfileElement> gaugeElements = null,
            IEnumerable<ProfileElement> lateralOffsetElements = null,
            IEnumerable<ProfileElement> verticalOffsetElements = null)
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
            gauges = (gaugeElements ?? Enumerable.Empty<ProfileElement>())
                .OrderBy(e => e.Start).ToList();
            lateralOffsets = (lateralOffsetElements ?? Enumerable.Empty<ProfileElement>())
                .OrderBy(e => e.Start).ToList();
            verticalOffsets = (verticalOffsetElements ?? Enumerable.Empty<ProfileElement>())
                .OrderBy(e => e.Start).ToList();
            Validate(horizontal.Select(e => Tuple.Create(e.Start, e.End)));
            Validate(grades.Select(e => Tuple.Create(e.Start, e.End)));
            Validate(cants.Select(e => Tuple.Create(e.Start, e.End)));
            Validate(gauges.Select(e => Tuple.Create(e.Start, e.End)));
            Validate(lateralOffsets.Select(e => Tuple.Create(e.Start, e.End)));
            Validate(verticalOffsets.Select(e => Tuple.Create(e.Start, e.End)));

            sampleCache.Add(new TrackSample {
                Chainage = 0,
                Position = Vector3.zero,
                HeadingRadians = 0,
                Curvature = CurvatureAt(0),
                Radius = RadiusFromCurvature(CurvatureAt(0)),
                GradePermille = GradeAt(0),
                CantMeters = CantAt(0),
                GaugeMeters = GaugeAt(0)
            });
        }

        public TrackSample SampleAt(double chainage)
        {
            if (chainage < 0 || Double.IsNaN(chainage) || Double.IsInfinity(chainage))
                throw new ArgumentOutOfRangeException(nameof(chainage));

            EnsureCached(chainage);

            // Lower-bound binary search: first cached sample at or beyond the requested chainage.
            int low = 0, high = sampleCache.Count - 1;
            while (low < high)
            {
                int middle = low + (high - low) / 2;
                if (sampleCache[middle].Chainage < chainage) low = middle + 1;
                else high = middle;
            }

            TrackSample upper = sampleCache[low];
            TrackSample sampled = upper;
            if (low > 0 && Math.Abs(upper.Chainage - chainage) >= 1e-9)
            {
                TrackSample lower = sampleCache[low - 1];
                double span = upper.Chainage - lower.Chainage;
                float t = span <= 0 ? 0f : (float)((chainage - lower.Chainage) / span);
                sampled = new TrackSample {
                    Chainage = chainage,
                    Position = Vector3.LerpUnclamped(lower.Position, upper.Position, t),
                    HeadingRadians = Mathf.LerpUnclamped(lower.HeadingRadians, upper.HeadingRadians, t)
                };
            }

            double curvature = CurvatureAt(chainage);
            float baseHeading = sampled.HeadingRadians;
            float lateral = (float)ProfileAt(lateralOffsets, chainage);
            float vertical = (float)ProfileAt(verticalOffsets, chainage);
            Vector3 right = new Vector3(Mathf.Cos(baseHeading), 0f, -Mathf.Sin(baseHeading));
            sampled.Position += right * lateral + Vector3.up * vertical;

            // Derive the displaced track yaw from the lateral-offset slope.
            // Instantaneous Position commands have zero derivative by design.
            double lateralSlope = ProfileDerivativeAt(lateralOffsets, chainage);
            double tangentX = Math.Sin(baseHeading) + Math.Cos(baseHeading) * lateralSlope;
            double tangentZ = Math.Cos(baseHeading) - Math.Sin(baseHeading) * lateralSlope;
            sampled.HeadingRadians = (float)Math.Atan2(tangentX, tangentZ);
            sampled.Chainage = chainage;
            sampled.Curvature = curvature;
            sampled.Radius = RadiusFromCurvature(curvature);
            sampled.GradePermille = GradeAt(chainage);
            sampled.CantMeters = CantAt(chainage);
            sampled.GaugeMeters = GaugeAt(chainage);
            return sampled;
        }

        private void EnsureCached(double chainage)
        {
            while (sampleCache[sampleCache.Count - 1].Chainage < chainage)
            {
                TrackSample previous = sampleCache[sampleCache.Count - 1];
                double cursor = previous.Chainage;
                // Integrate the alignment differential equations with RK4.
                // This is more accurate than a single midpoint estimate when curvature
                // changes continuously through a transition curve.
                double h = step;
                double k1 = CurvatureAt(cursor);
                double k2 = CurvatureAt(cursor + h * 0.5);
                double k3 = CurvatureAt(cursor + h * 0.5);
                double k4 = CurvatureAt(cursor + h);

                double theta0 = previous.HeadingRadians;
                double theta2 = theta0 + k1 * h * 0.5;
                double theta3 = theta0 + k2 * h * 0.5;
                double theta4 = theta0 + k3 * h;

                double dx1 = Math.Sin(theta0);
                double dx2 = Math.Sin(theta2);
                double dx3 = Math.Sin(theta3);
                double dx4 = Math.Sin(theta4);
                double dz1 = Math.Cos(theta0);
                double dz2 = Math.Cos(theta2);
                double dz3 = Math.Cos(theta3);
                double dz4 = Math.Cos(theta4);

                double x = previous.Position.x + h * (dx1 + 2.0 * dx2 + 2.0 * dx3 + dx4) / 6.0;
                double z = previous.Position.z + h * (dz1 + 2.0 * dz2 + 2.0 * dz3 + dz4) / 6.0;
                double heading = theta0 + h * (k1 + 2.0 * k2 + 2.0 * k3 + k4) / 6.0;

                double grade1 = GradeAt(cursor);
                double grade2 = GradeAt(cursor + h * 0.5);
                double grade3 = GradeAt(cursor + h * 0.5);
                double grade4 = GradeAt(cursor + h);
                double y = previous.Position.y + h *
                    (grade1 + 2.0 * grade2 + 2.0 * grade3 + grade4) / 1000.0;

                double nextChainage = cursor + h;
                double curvature = CurvatureAt(nextChainage);

                sampleCache.Add(new TrackSample {
                    Chainage = nextChainage,
                    Position = new Vector3((float)x, (float)y, (float)z),
                    HeadingRadians = (float)heading,
                    Curvature = curvature,
                    Radius = RadiusFromCurvature(curvature),
                    GradePermille = GradeAt(nextChainage),
                    CantMeters = CantAt(nextChainage),
                    GaugeMeters = GaugeAt(nextChainage)
                });
            }
        }

        public double CurvatureAt(double distance)
        {
            int low = 0, high = horizontal.Count;
            while (low < high)
            {
                int middle = low + (high - low) / 2;
                if (horizontal[middle].Start <= distance) low = middle + 1;
                else high = middle;
            }
            if (low == 0) return 0;
            HorizontalElement e = horizontal[low - 1];
            if (distance > e.End || e.End <= e.Start) return 0;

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
        public double GaugeAt(double distance)
        {
            return gauges.Count == 0 ? 1.067 : ProfileAt(gauges, distance);
        }

        private static double ProfileDerivativeAt(List<ProfileElement> list, double distance)
        {
            int low = 0, high = list.Count;
            while (low < high)
            {
                int middle = low + (high - low) / 2;
                if (list[middle].Start <= distance) low = middle + 1;
                else high = middle;
            }
            if (low == 0) return 0.0;

            ProfileElement e = list[low - 1];
            if (e.End <= e.Start || distance > e.End) return 0.0;
            double length = e.End - e.Start;
            double t = Clamp01((distance - e.Start) / length);
            double delta = e.EndValue - e.StartValue;
            if (e.UseHalfSineInterpolation)
                return delta * Math.PI * Math.Sin(Math.PI * t) / (2.0 * length);
            return delta / length;
        }

        private static double ProfileAt(List<ProfileElement> list, double distance)
        {
            int low = 0, high = list.Count;
            while (low < high)
            {
                int middle = low + (high - low) / 2;
                if (list[middle].Start <= distance) low = middle + 1;
                else high = middle;
            }
            if (low == 0) return 0;

            ProfileElement e = list[low - 1];
            if (distance > e.End)
                return e.EndValue;
            if (e.End <= e.Start) return e.EndValue;
            double t = Clamp01((distance - e.Start) / (e.End - e.Start));
            if (e.UseHalfSineInterpolation)
                t = (1.0 - Math.Cos(Math.PI * t)) * 0.5;
            return Lerp(e.StartValue, e.EndValue, t);
        }

        private static double ToCurvature(double radius)
        {
            return Double.IsInfinity(radius) || Math.Abs(radius) < 1e-12 ? 0 : 1.0 / radius;
        }

        private static double RadiusFromCurvature(double curvature)
        {
            return Math.Abs(curvature) < 1e-12 ? Double.PositiveInfinity : 1.0 / curvature;
        }

        private static double Lerp(double a, double b, double t) { return a + (b - a) * t; }
        private static double Clamp01(double v) { return Math.Max(0, Math.Min(1, v)); }

        private static void Validate(IEnumerable<Tuple<double, double>> intervals)
        {
            double previousEnd = -1;
            foreach (var interval in intervals)
            {
                // Zero-length profile entries represent instantaneous BVE Position commands.
                // Other geometric intervals must still have a positive length.
                if (interval.Item1 < 0 || interval.Item2 < interval.Item1)
                    throw new ArgumentException("Invalid track geometry interval.");
                if (interval.Item1 < previousEnd)
                    throw new ArgumentException("Overlapping track geometry intervals are not supported.");
                previousEnd = interval.Item2;
            }
        }
    }
}
