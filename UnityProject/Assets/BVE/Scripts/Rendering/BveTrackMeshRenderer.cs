using System.Collections.Generic;
using BVE.Unity.Geometry;
using UnityEngine;
using UnityEngine.Rendering;

namespace BVE.Unity.Rendering
{
    /// <summary>
    /// Generates a lightweight procedural track mesh from metric alignment samples.
    /// Materials are supplied by the scene; this component does not create expensive materials per frame.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class BveTrackMeshRenderer : MonoBehaviour
    {
        [Header("Alignment")]
        [Min(0f)] public float chainageStartMeters;
        [Min(10)] public float lengthMeters = 500f;
        [Range(0.1f, 2f)] public float sampleSpacingMeters = 0.5f;
        [Header("Track dimensions")]
        public float gaugeMeters = 1.067f;
        public float railWidthMeters = 0.07f;
        public float railHeightMeters = 0.14f;
        public float ballastHalfWidthMeters = 1.6f;
        public float sleeperSpacingMeters = 0.6f;
        public float sleeperLengthMeters = 2.2f;
        public float sleeperThicknessMeters = 0.16f;
        public Material sleeperMaterial;
        [Header("Geometry")]
        public BveTrackGeometry.HorizontalElement[] horizontal = new BveTrackGeometry.HorizontalElement[0];
        public BveTrackGeometry.ProfileElement[] grades = new BveTrackGeometry.ProfileElement[0];
        public BveTrackGeometry.ProfileElement[] cants = new BveTrackGeometry.ProfileElement[0];
        public BveTrackGeometry.ProfileElement[] gaugeProfiles = new BveTrackGeometry.ProfileElement[0];

        private MeshFilter meshFilter;
        private GameObject sleeperObject;
        private MeshFilter sleeperFilter;
        private MeshRenderer sleeperRenderer;
        private BveTrackGeometry runtimeGeometry;
        private Mesh runtimeTrackMesh;
        private Mesh runtimeSleeperMesh;
        private readonly List<Vector3> trackVertices = new List<Vector3>();
        private readonly List<int> trackTriangles = new List<int>();
        private readonly List<Vector2> trackUv = new List<Vector2>();
        private readonly List<BveTrackGeometry.TrackSample> trackSamples =
            new List<BveTrackGeometry.TrackSample>();
        private readonly List<Vector3> sleeperVertices = new List<Vector3>();
        private readonly List<int> sleeperTriangles = new List<int>();

        public int GeneratedTrackVertexCount
        {
            get { return runtimeTrackMesh != null ? runtimeTrackMesh.vertexCount : 0; }
        }

        public int GeneratedSleeperVertexCount
        {
            get { return runtimeSleeperMesh != null ? runtimeSleeperMesh.vertexCount : 0; }
        }

        public Bounds GeneratedTrackBounds
        {
            get { return runtimeTrackMesh != null ? runtimeTrackMesh.bounds : new Bounds(); }
        }

        private void Awake()
        {
            meshFilter = GetComponent<MeshFilter>();
            MeshRenderer trackRenderer = GetComponent<MeshRenderer>();
            if (trackRenderer != null)
            {
                trackRenderer.shadowCastingMode = ShadowCastingMode.On;
                trackRenderer.receiveShadows = true;
            }
            Rebuild();
        }

        public void SetGeometry(BveTrackGeometry geometry)
        {
            runtimeGeometry = geometry;
            if (runtimeGeometry != null) Rebuild();
        }

        [ContextMenu("Rebuild Track Mesh")]
        public void Rebuild()
        {
            if (meshFilter == null) meshFilter = GetComponent<MeshFilter>();
            var effectiveGaugeProfiles = gaugeProfiles;
            if (effectiveGaugeProfiles == null || effectiveGaugeProfiles.Length == 0)
            {
                effectiveGaugeProfiles = new[] { new BveTrackGeometry.ProfileElement {
                    Start = 0, End = Mathf.Max(0.01f, lengthMeters),
                    StartValue = gaugeMeters, EndValue = gaugeMeters
                } };
            }
            var geometry = runtimeGeometry ?? new BveTrackGeometry(horizontal, grades, cants, 0.25, effectiveGaugeProfiles);
            List<Vector3> vertices = trackVertices;
            List<int> triangles = trackTriangles;
            List<Vector2> uv = trackUv;
            vertices.Clear();
            triangles.Clear();
            uv.Clear();
            trackSamples.Clear();

            int count = Mathf.Max(2, Mathf.CeilToInt(lengthMeters / sampleSpacingMeters) + 1);
            List<BveTrackGeometry.TrackSample> samples = trackSamples;
            for (int i = 0; i < count; i++)
                samples.Add(geometry.SampleAt(chainageStartMeters +
                    System.Math.Min(lengthMeters, i * sampleSpacingMeters)));

            // Ballast ribbon.
            int ballastStart = vertices.Count;
            for (int i = 0; i < samples.Count; i++)
            {
                Vector3 center = samples[i].Position;
                Vector3 right = Right(samples[i].HeadingRadians);
                float cant = (float)samples[i].CantMeters;
                vertices.Add(center - right * ballastHalfWidthMeters + Vector3.up * (-cant * 0.5f));
                vertices.Add(center + right * ballastHalfWidthMeters + Vector3.up * (cant * 0.5f));
                uv.Add(new Vector2(0, i)); uv.Add(new Vector2(1, i));
                if (i == 0) continue;
                int a = ballastStart + (i - 1) * 2;
                triangles.Add(a); triangles.Add(a + 2); triangles.Add(a + 1);
                triangles.Add(a + 1); triangles.Add(a + 2); triangles.Add(a + 3);
            }

            // Rail ribbons; cant rotates the track cross-section around the tangent.
            AddRail(samples, -1f, vertices, triangles, uv);
            AddRail(samples, 1f, vertices, triangles, uv);

            if (runtimeTrackMesh == null)
            {
                runtimeTrackMesh = new Mesh { name = "BVE Procedural Track" };
                meshFilter.sharedMesh = runtimeTrackMesh;
            }
            runtimeTrackMesh.Clear();
            runtimeTrackMesh.indexFormat = vertices.Count > 65535
                ? IndexFormat.UInt32 : IndexFormat.UInt16;
            runtimeTrackMesh.SetVertices(vertices);
            runtimeTrackMesh.SetTriangles(triangles, 0);
            runtimeTrackMesh.SetUVs(0, uv);
            runtimeTrackMesh.RecalculateNormals();
            runtimeTrackMesh.RecalculateBounds();
            RebuildSleepers(geometry);
        }

        private void AddRail(List<BveTrackGeometry.TrackSample> samples, float side,
            List<Vector3> vertices, List<int> triangles, List<Vector2> uv)
        {
            // A compact 12-point rail section: wide foot, narrow web and raised head.
            // Dimensions remain configurable through the existing rail width/height fields.
            float footHalfWidth = Mathf.Max(railWidthMeters * 1.0f, 0.035f);
            float webHalfWidth = Mathf.Max(railWidthMeters * 0.11f, 0.006f);
            float headHalfWidth = Mathf.Max(railWidthMeters * 0.42f, 0.02f);
            float totalHeight = Mathf.Max(railHeightMeters, 0.04f);
            float footHeight = totalHeight * 0.16f;
            float headBottom = totalHeight * 0.68f;
            Vector2[] profile =
            {
                new Vector2(-footHalfWidth, 0f),
                new Vector2( footHalfWidth, 0f),
                new Vector2( footHalfWidth, footHeight),
                new Vector2( webHalfWidth, footHeight),
                new Vector2( webHalfWidth, headBottom),
                new Vector2( headHalfWidth, headBottom),
                new Vector2( headHalfWidth, totalHeight),
                new Vector2(-headHalfWidth, totalHeight),
                new Vector2(-headHalfWidth, headBottom),
                new Vector2(-webHalfWidth, headBottom),
                new Vector2(-webHalfWidth, footHeight),
                new Vector2(-footHalfWidth, footHeight)
            };

            int start = vertices.Count;
            int sectionCount = profile.Length;
            for (int i = 0; i < samples.Count; i++)
            {
                BveTrackGeometry.TrackSample sample = samples[i];
                Vector3 right = Right(sample.HeadingRadians);
                float localGauge = Mathf.Clamp((float)sample.GaugeMeters, 0.3f, 2.5f);
                float railCenterOffset = side * localGauge * 0.5f;
                for (int p = 0; p < sectionCount; p++)
                {
                    float lateral = railCenterOffset + profile[p].x;
                    float cantHeight = (float)sample.CantMeters * lateral / localGauge;
                    vertices.Add(sample.Position + right * lateral +
                        Vector3.up * (profile[p].y + cantHeight));
                    uv.Add(new Vector2(p / (float)sectionCount,
                        (float)(chainageStartMeters + i * sampleSpacingMeters) * 0.5f));
                }

                if (i == 0) continue;
                int previousRing = start + (i - 1) * sectionCount;
                int currentRing = start + i * sectionCount;
                for (int p = 0; p < sectionCount; p++)
                {
                    int next = (p + 1) % sectionCount;
                    int a = previousRing + p;
                    int b = previousRing + next;
                    int c = currentRing + p;
                    int d = currentRing + next;
                    // Profile points are wound counter-clockwise in the X/Y plane.
                    // This ordering points each longitudinal face outwards.
                    triangles.Add(a); triangles.Add(b); triangles.Add(c);
                    triangles.Add(b); triangles.Add(d); triangles.Add(c);
                }
            }

            // Close both ends so short preview windows have no visibly open rail section.
            int firstCenter = vertices.Count;
            Vector3 firstMean = Vector3.zero;
            for (int p = 0; p < sectionCount; p++)
                firstMean += vertices[start + p];
            firstMean /= sectionCount;
            vertices.Add(firstMean);
            uv.Add(new Vector2(0.5f, 0f));

            int lastRing = start + (samples.Count - 1) * sectionCount;
            int lastCenter = vertices.Count;
            Vector3 lastMean = Vector3.zero;
            for (int p = 0; p < sectionCount; p++)
                lastMean += vertices[lastRing + p];
            lastMean /= sectionCount;
            vertices.Add(lastMean);
            uv.Add(new Vector2(0.5f, 1f));

            for (int p = 0; p < sectionCount; p++)
            {
                int next = (p + 1) % sectionCount;
                triangles.Add(firstCenter); triangles.Add(start + next); triangles.Add(start + p);
                triangles.Add(lastCenter); triangles.Add(lastRing + p); triangles.Add(lastRing + next);
            }
        }


        private void RebuildSleepers(BveTrackGeometry geometry)
        {
            if (sleeperObject == null)
            {
                sleeperObject = new GameObject("Generated Sleepers");
                sleeperObject.transform.SetParent(transform, false);
                sleeperFilter = sleeperObject.AddComponent<MeshFilter>();
                sleeperRenderer = sleeperObject.AddComponent<MeshRenderer>();
            }

            if (sleeperSpacingMeters <= 0.05f || sleeperLengthMeters <= 0.1f ||
                sleeperThicknessMeters <= 0.02f)
            {
                sleeperFilter.sharedMesh = null;
                return;
            }

            List<Vector3> vertices = sleeperVertices;
            List<int> triangles = sleeperTriangles;
            vertices.Clear();
            triangles.Clear();
            int count = Mathf.FloorToInt(lengthMeters / sleeperSpacingMeters) + 1;
            for (int i = 0; i < count; i++)
            {
                double distance = chainageStartMeters +
                    System.Math.Min(lengthMeters, i * sleeperSpacingMeters);
                BveTrackGeometry.TrackSample sample = geometry.SampleAt(distance);
                Vector3 forward = new Vector3(Mathf.Sin(sample.HeadingRadians), 0,
                    Mathf.Cos(sample.HeadingRadians)).normalized;
                Vector3 right = Right(sample.HeadingRadians);
                Vector3 crossAxis = (right + Vector3.up *
                    (float)(sample.CantMeters / Mathf.Max(0.3f, (float)sample.GaugeMeters))).normalized;
                Vector3 upAxis = Vector3.Cross(forward, crossAxis).normalized;
                Vector3 center = sample.Position - upAxis * (sleeperThicknessMeters * 0.5f);
                AddSleeperBox(center, crossAxis, upAxis, forward, sleeperLengthMeters,
                    sleeperThicknessMeters, 0.24f, vertices, triangles);
            }

            if (runtimeSleeperMesh == null)
            {
                runtimeSleeperMesh = new Mesh { name = "BVE Procedural Sleepers" };
                sleeperFilter.sharedMesh = runtimeSleeperMesh;
            }
            runtimeSleeperMesh.Clear();
            runtimeSleeperMesh.indexFormat = vertices.Count > 65535
                ? IndexFormat.UInt32 : IndexFormat.UInt16;
            runtimeSleeperMesh.SetVertices(vertices);
            runtimeSleeperMesh.SetTriangles(triangles, 0);
            runtimeSleeperMesh.RecalculateNormals();
            runtimeSleeperMesh.RecalculateBounds();

            sleeperRenderer.sharedMaterial = sleeperMaterial != null
                ? sleeperMaterial : GetComponent<MeshRenderer>().sharedMaterial;
            sleeperRenderer.shadowCastingMode = ShadowCastingMode.On;
            sleeperRenderer.receiveShadows = true;
        }

        private static void AddSleeperBox(Vector3 center, Vector3 crossAxis, Vector3 upAxis,
            Vector3 forward, float length, float height, float width,
            List<Vector3> vertices, List<int> triangles)
        {
            int start = vertices.Count;
            Vector3 a = crossAxis * (length * 0.5f);
            Vector3 b = upAxis * (height * 0.5f);
            Vector3 c = forward * (width * 0.5f);
            vertices.Add(center - a - b - c);
            vertices.Add(center + a - b - c);
            vertices.Add(center + a + b - c);
            vertices.Add(center - a + b - c);
            vertices.Add(center - a - b + c);
            vertices.Add(center + a - b + c);
            vertices.Add(center + a + b + c);
            vertices.Add(center - a + b + c);

            int[] faces = {
                0,2,1, 0,3,2, 4,5,6, 4,6,7,
                0,1,5, 0,5,4, 1,2,6, 1,6,5,
                2,3,7, 2,7,6, 3,0,4, 3,4,7
            };
            for (int i = 0; i < faces.Length; i++) triangles.Add(start + faces[i]);
        }

        private void OnDestroy()
        {
            if (runtimeTrackMesh != null) Destroy(runtimeTrackMesh);
            if (runtimeSleeperMesh != null) Destroy(runtimeSleeperMesh);
        }

        private static Vector3 Right(float heading)
        {
            return new Vector3(Mathf.Cos(heading), 0, -Mathf.Sin(heading));
        }
    }
}
