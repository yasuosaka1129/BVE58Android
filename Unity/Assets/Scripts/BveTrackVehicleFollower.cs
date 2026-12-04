using UnityEngine;

namespace Bve.UnityRuntime
{
    // Visual movement only; BVE simulation remains authoritative for train physics.
    public sealed class BveTrackVehicleFollower : MonoBehaviour
    {
        [SerializeField] private float verticalOffset = 0.15f;
        private BveTrackData track;
        public float Distance { get; private set; }

        public void SetTrack(BveTrackData value)
        {
            track = value;
            Distance = 0f;
            ApplyPose();
        }

        public void SetDistance(float metres)
        {
            if (track == null) return;
            Distance = Mathf.Clamp(metres, 0f, track.totalLength);
            ApplyPose();
        }

        private void ApplyPose()
        {
            if (track == null || track.samples == null || track.samples.Length < 2) return;
            var samples = track.samples;
            int hi = 1;
            while (hi < samples.Length - 1 && samples[hi].distance < Distance) hi++;
            var a = samples[hi - 1]; var b = samples[hi];
            float t = Mathf.Clamp01((Distance - a.distance) / Mathf.Max(0.0001f, b.distance - a.distance));
            Vector3 position = Vector3.Lerp(a.position, b.position, t);
            Vector3 forward = Vector3.Slerp(a.forward, b.forward, t).normalized;
            float cant = Mathf.Lerp(a.cantRadians, b.cantRadians, t);
            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            if (right.sqrMagnitude < 0.0001f) right = Vector3.right;
            Vector3 up = Vector3.Cross(forward, right).normalized;
            up = Quaternion.AngleAxis(cant * Mathf.Rad2Deg, forward) * up;
            transform.position = position + up * verticalOffset;
            if (forward.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.LookRotation(forward, up);
        }
    }
}