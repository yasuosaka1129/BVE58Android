using System;
using UnityEngine;

namespace BVE.Unity.Input
{
    /// <summary>Normalized controls shared by touch, keyboard and physical controllers.</summary>
    [Serializable]
    public struct BveTrainInputState
    {
        [Range(0f, 1f)] public float Power;
        [Range(0f, 1f)] public float Brake;
        public bool EmergencyBrake;

        public static BveTrainInputState Neutral => new BveTrainInputState
        {
            Power = 0f,
            Brake = 0f,
            EmergencyBrake = false
        };
    }
}
