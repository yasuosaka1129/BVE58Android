using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Applies a restrained, recoverable passenger body sway from longitudinal
/// vehicle acceleration. Attach one instance to each passenger rig and
/// register the torso/head transforms supplied by that model.
/// </summary>
public sealed class BvePassengerMotionRuntime : MonoBehaviour
{
    private sealed class PassengerRig
    {
        public Transform Torso;
        public Transform Head;
        public Quaternion TorsoBase;
        public Quaternion HeadBase;
    }

    private readonly List<PassengerRig> rigs = new List<PassengerRig>();
    private double pitchDegrees;
    private double pitchVelocity;
    private double acceleration;
    private const double MaximumLeanDegrees = 38.0;

    public double PitchDegrees { get { return pitchDegrees; } }
    public double LongitudinalAccelerationMps2 { get { return acceleration; } }

    public bool RegisterPassenger(Transform torso, Transform head)
    {
        if (torso == null) return false;
        for (int i = 0; i < rigs.Count; i++)
            if (rigs[i].Torso == torso) return true;

        rigs.Add(new PassengerRig
        {
            Torso = torso,
            Head = head,
            TorsoBase = torso.localRotation,
            HeadBase = head != null ? head.localRotation : Quaternion.identity
        });
        return true;
    }

    public void ClearPassengers()
    {
        for (int i = 0; i < rigs.Count; i++)
        {
            rigs[i].Torso.localRotation = rigs[i].TorsoBase;
            if (rigs[i].Head != null)
                rigs[i].Head.localRotation = rigs[i].HeadBase;
        }
        rigs.Clear();
        pitchDegrees = 0.0;
        pitchVelocity = 0.0;
        acceleration = 0.0;
    }

    /// <summary>Feeds one vehicle-motion sample; delta time is capped for stability.</summary>
    public bool Step(double longitudinalAccelerationMps2, double deltaTimeSeconds)
    {
        if (double.IsNaN(longitudinalAccelerationMps2) ||
            double.IsInfinity(longitudinalAccelerationMps2) ||
            double.IsNaN(deltaTimeSeconds) || double.IsInfinity(deltaTimeSeconds) ||
            deltaTimeSeconds <= 0.0 || deltaTimeSeconds > 0.25)
            return false;

        acceleration = Math.Max(-12.0, Math.Min(8.0, longitudinalAccelerationMps2));
        // Positive acceleration makes passengers lean backward; braking makes
        // them lean forward. A nonlinear response gives stronger braking a
        // more visible, but bounded, body reaction.
        double target = -Math.Atan(acceleration / 9.80665) *
            (180.0 / Math.PI) * 0.82;
        target = Math.Max(-MaximumLeanDegrees,
            Math.Min(MaximumLeanDegrees, target));

        double remaining = deltaTimeSeconds;
        while (remaining > 1e-9)
        {
            double dt = Math.Min(remaining, 0.02);
            double spring = 20.0 * (target - pitchDegrees);
            double damping = 7.5 * pitchVelocity;
            pitchVelocity += (spring - damping) * dt;
            pitchDegrees += pitchVelocity * dt;
            pitchDegrees = Math.Max(-MaximumLeanDegrees,
                Math.Min(MaximumLeanDegrees, pitchDegrees));
            remaining -= dt;
        }

        ApplyRigPose();
        return true;
    }

    private void ApplyRigPose()
    {
        Quaternion torsoOffset = Quaternion.Euler((float)pitchDegrees, 0f, 0f);
        Quaternion headOffset = Quaternion.Euler((float)(-pitchDegrees * 0.18), 0f, 0f);
        for (int i = 0; i < rigs.Count; i++)
        {
            PassengerRig rig = rigs[i];
            if (rig.Torso != null)
                rig.Torso.localRotation = rig.TorsoBase * torsoOffset;
            if (rig.Head != null)
                rig.Head.localRotation = rig.HeadBase * headOffset;
        }
    }
}
