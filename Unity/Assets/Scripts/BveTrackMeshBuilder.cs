using UnityEngine;
using UnityEngine.Rendering;

namespace Bve.UnityRuntime
{
    public sealed class BveTrackMeshBuilder : MonoBehaviour
    {
        [Header("Track dimensions (metres)")]
        [SerializeField] private float bedWidth = 2.8f;
        [SerializeField] private float bedThickness = 0.22f;
        [SerializeField] private float railWidth = 0.07f;
        [SerializeField] private float railHeight = 0.14f;
        [SerializeField] private float sleeperSpacing = 0.6f;
        [SerializeField] private float sleeperLength = 2.5f;
        [SerializeField] private float sleeperWidth = 0.18f;
        [SerializeField] private float sleeperHeight = 0.16f;
        [SerializeField] private Material bedMaterial;
        [SerializeField] private Material railMaterial;
        [SerializeField] private Material sleeperMaterial;

        public void Build(BveTrackData data)
        {
            if (data == null || data.samples == null || data.samples.Length < 2)
                throw new System.ArgumentException("A track with at least two samples is required.");
            ClearChildren();
            float halfGauge = data.gauge * 0.5f;
            CreateRibbon("TrackBed", data, 0f, bedWidth, -bedThickness * 0.5f, bedThickness, bedMaterial);
            CreateRibbon("LeftRail", data, -halfGauge, railWidth, railHeight * 0.5f, railHeight, railMaterial);
            CreateRibbon("RightRail", data, halfGauge, railWidth, railHeight * 0.5f, railHeight, railMaterial);
            BuildSleepers(data);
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

        private void BuildSleepers(BveTrackData data)
        {
            if (sleeperMaterial == null || sleeperSpacing <= 0f) return;
            float next = data.samples[0].distance;
            float end = data.samples[data.samples.Length - 1].distance;
            while (next <= end)
            {
                var sample = SampleAt(data, next);
                Frame(sample, out _, out var up);
                var sleeper = GameObject.CreatePrimitive(PrimitiveType.Cube);
                sleeper.name = "Sleeper";
                sleeper.transform.SetParent(transform, false);
                sleeper.transform.position = sample.position - up * (bedThickness + sleeperHeight * 0.5f);
                sleeper.transform.rotation = Quaternion.LookRotation(sample.forward.normalized, up);
                sleeper.transform.localScale = new Vector3(sleeperLength, sleeperHeight, sleeperWidth);
                sleeper.GetComponent<Renderer>().sharedMaterial = sleeperMaterial;
                var collider = sleeper.GetComponent<Collider>();
                if (collider != null) Destroy(collider);
                next += sleeperSpacing;
            }
        }

        private static BveTrackSample SampleAt(BveTrackData data, float distance)
        {
            var samples = data.samples;
            int hi = 1;
            while (hi < samples.Length - 1 && samples[hi].distance < distance) hi++;
            var a = samples[hi - 1]; var b = samples[hi];
            float span = Mathf.Max(0.0001f, b.distance - a.distance);
            float t = Mathf.Clamp01((distance - a.distance) / span);
            return new BveTrackSample {
                distance = distance,
                position = Vector3.Lerp(a.position, b.position, t),
                forward = Vector3.Slerp(a.forward, b.forward, t).normalized,
                cantRadians = Mathf.Lerp(a.cantRadians, b.cantRadians, t),
                grade = Mathf.Lerp(a.grade, b.grade, t)
            };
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