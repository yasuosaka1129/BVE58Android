using UnityEngine;
using UnityEngine.Rendering;

namespace Bve.UnityRuntime
{
    // Osaka Monorail is a straddle-type monorail: render a concrete guideway beam
    // and top running surfaces, not a conventional pair of railway rails.
    // Dimensions below are initial visual placeholders and must be calibrated
    // from route structure data / authorized reference measurements.
    public sealed class BveTrackMeshBuilder : MonoBehaviour
    {
        [Header("Straddle beam dimensions (metres; provisional)")]
        [SerializeField] private float beamWidth = 0.85f;
        [SerializeField] private float beamDepth = 1.10f;
        [SerializeField] private float runningLaneOffset = 0.22f;
        [SerializeField] private float runningLaneWidth = 0.18f;
        [SerializeField] private float runningLaneThickness = 0.035f;
        [SerializeField] private Material concreteMaterial;
        [SerializeField] private Material runningSurfaceMaterial;

        public void Build(BveTrackData data)
        {
            if (data == null || data.samples == null || data.samples.Length < 2)
                throw new System.ArgumentException("A track with at least two samples is required.");
            ClearChildren();
            CreateRibbon("ConcreteGuidewayBeam", data, 0f, beamWidth, -beamDepth * 0.5f,
                beamDepth, concreteMaterial);
            CreateRibbon("LeftRunningSurface", data, -runningLaneOffset, runningLaneWidth,
                runningLaneThickness * 0.5f, runningLaneThickness, runningSurfaceMaterial);
            CreateRibbon("RightRunningSurface", data, runningLaneOffset, runningLaneWidth,
                runningLaneThickness * 0.5f, runningLaneThickness, runningSurfaceMaterial);
        }

        private void CreateRibbon(string objectName, BveTrackData data, float lateralOffset,
            float width, float verticalOffset, float thickness, Material material)
        {
            int count = data.samples.Length;
            var vertices = new Vector3[count * 4];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[(count - 1) * 12];
            for (int i = 0; i < count; i++)
            {
                Frame(data.samples[i], out var right, out var up);
                Vector3 center = data.samples[i].position + right * lateralOffset + up * verticalOffset;
                Vector3 across = right * (width * 0.5f);
                Vector3 down = up * thickness;
                int v = i * 4;
                vertices[v] = center - across;
                vertices[v + 1] = center + across;
                vertices[v + 2] = center - across - down;
                vertices[v + 3] = center + across - down;
                float u = data.samples[i].distance;
                uv[v] = new Vector2(0, u); uv[v + 1] = new Vector2(1, u);
                uv[v + 2] = new Vector2(0, u); uv[v + 3] = new Vector2(1, u);
            }
            int t = 0;
            for (int i = 0; i < count - 1; i++)
            {
                int a = i * 4, b = a + 4;
                triangles[t++] = a; triangles[t++] = b; triangles[t++] = a + 1;
                triangles[t++] = a + 1; triangles[t++] = b; triangles[t++] = b + 1;
                triangles[t++] = a + 2; triangles[t++] = a + 3; triangles[t++] = b + 2;
                triangles[t++] = a + 3; triangles[t++] = b + 3; triangles[t++] = b + 2;
            }
            var mesh = new Mesh { name = objectName };
            if (vertices.Length > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.vertices = vertices; mesh.uv = uv; mesh.triangles = triangles;
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var go = new GameObject(objectName);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
        }

        private static void Frame(BveTrackSample sample, out Vector3 right, out Vector3 up)
        {
            Vector3 forward = sample.forward.sqrMagnitude > 0.0001f ? sample.forward.normalized : Vector3.forward;
            right = Vector3.Cross(Vector3.up, forward).normalized;
            if (right.sqrMagnitude < 0.0001f) right = Vector3.right;
            up = Vector3.Cross(forward, right).normalized;
            Quaternion bank = Quaternion.AngleAxis(sample.cantRadians * Mathf.Rad2Deg, forward);
            right = bank * right; up = bank * up;
        }

        private void ClearChildren()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var child = transform.GetChild(i).gameObject;
                if (Application.isPlaying) Destroy(child); else DestroyImmediate(child);
            }
        }
    }
}