using System;
using UnityEngine;

namespace Bve.UnityRuntime
{
    [Serializable]
    public sealed class BveTrackData
    {
        public string routeName;
        public float gauge = 1.435f;
        public float totalLength;
        public BveTrackSample[] samples;

        public static BveTrackData FromJson(string json)
        {
            var data = JsonUtility.FromJson<BveTrackData>(json);
            if (data == null || data.samples == null || data.samples.Length < 2)
                throw new ArgumentException("Track JSON must contain at least two samples.");
            Array.Sort(data.samples, (a, b) => a.distance.CompareTo(b.distance));
            data.totalLength = data.samples[data.samples.Length - 1].distance;
            return data;
        }
    }

    [Serializable]
    public sealed class BveTrackSample
    {
        public float distance;
        public Vector3 position;
        public Vector3 forward = Vector3.forward;
        public float cantRadians;
        public float grade;
    }
}