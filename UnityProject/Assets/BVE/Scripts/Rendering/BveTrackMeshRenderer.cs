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
        [Min(10)] public float lengthMeters = 500f;
        [Range(0.1f, 2f)] public float sampleSpacingMeters = 0.5f;
        [Header("Track dimensions")]
        public float gaugeMeters = 1.067f;
        public float railWidthMeters = 0.07f;
        public float railHeightMeters = 0.14f;
        public float ballastHalfWidthMeters = 1.6f;
        public float sleeperSpacingMeters = 0.6f;
        public float sleeperLengthMeters = 2.2f;
        [Header("Geometry")]
        public BveTrackGeometry.HorizontalElement[] horizontal = new BveTrackGeometry.HorizontalElement[0];
        public BveTrackGeometry.ProfileElement[] grades = new BveTrackGeometry.ProfileElement[0];
        public BveTrackGeometry.ProfileElement[] cants = new BveTrackGeometry.ProfileElement[0];

        private MeshFilter meshFilter;

        private void Awake()
        {
            meshFilter = GetComponent<MeshFilter>();
            Rebuild();
        }

        [ContextMenu("Rebuild Track Mesh")]
        public void Rebuild()
        {
            if (meshFilter == null) meshFilter = GetComponent<MeshFilter>();
            var geometry = new BveTrackGeometry(horizontal, grades, cants);
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            var uv = new List<Vector2>();

            int count = Mathf.Max(2, Mathf.CeilToInt(lengthMeters / sampleSpacingMeters) + 1);
            var samples = new List<BveTrackGeometry.TrackSample>(count);
            for (int i = 0; i < count; i++)
                samples.Add(geometry.SampleAt(System.Math.Min(lengthMeters, i * sampleSpacingMeters)));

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
            AddRail(samples, -gaugeMeters * 0.5f, vertices, triangles, uv);
            AddRail(samples, gaugeMeters * 0.5f, vertices, triangles, uv);

            var mesh = new Mesh { name = "BVE Procedural Track" };
            if (vertices.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.SetUVs(0, uv);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var old = meshFilter.sharedMesh;
            meshFilter.sharedMesh = mesh;
            if (old != null) Destroy(old);
        }

        private void AddRail(List<BveTrackGeometry.TrackSample> samples, float lateral,
            List<Vector3> vertices, List<int> triangles, List<Vector2> uv)
        {
            int start = vertices.Count;
            for (int i = 0; i < samples.Count; i++)
            {
                var s = samples[i];
                Vector3 right = Right(s.HeadingRadians);
                Vector3 center = s.Position + right * lateral + Vector3.up * railHeightMeters;
                Vector3 half = right * (railWidthMeters * 0.5f);
                vertices.Add(center - half);
                vertices.Add(center + half);
                uv.Add(new Vector2(0, i)); uv.Add(new Vector2(1, i));
                if (i == 0) continue;
                int a = start + (i - 1) * 2;
                triangles.Add(a); triangles.Add(a + 2); triangles.Add(a + 1);
                triangles.Add(a + 1); triangles.Add(a + 2); triangles.Add(a + 3);
            }
        }

        private static Vector3 Right(float heading)
        {
            return new Vector3(Mathf.Cos(heading), 0, -Mathf.Sin(heading));
        }
    }
}
