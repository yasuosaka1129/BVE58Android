using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Centralized distance-based visibility and shadow LOD for placed scenery.
/// One manager services all registered renderers, avoiding one Update callback
/// per scenery object. Near objects retain original settings, middle-distance
/// objects stop casting/receiving shadows, and far objects are culled.
/// </summary>
public sealed class BveDistanceLodController : MonoBehaviour
{
    public enum LodLevel
    {
        Near = 0,
        Middle = 1,
        Far = 2
    }

    public const float DefaultNearDistance = 65f;
    public const float DefaultFarDistance = 180f;
    private const float NearEnterDistance = 58f;
    private const float NearExitDistance = 72f;
    private const float FarEnterDistance = 190f;
    private const float FarExitDistance = 170f;
    private const float UpdateInterval = 0.2f;

    private sealed class Entry
    {
        public Transform Target;
        public Renderer Renderer;
        public bool OriginalEnabled;
        public ShadowCastingMode OriginalShadowMode;
        public bool OriginalReceiveShadows;
        public LodLevel CurrentLevel;
    }

    private readonly List<Entry> entries = new List<Entry>();
    // Register is called once for every placed mesh renderer. A linear scan
    // here made building a large scenery route quadratic in renderer count.
    // Keep membership separately so normal registrations are near O(1).
    private readonly HashSet<Renderer> registeredRenderers =
        new HashSet<Renderer>();
    private float elapsed;

    public int RegisteredRendererCount { get { return entries.Count; } }

    /// <summary>
    /// Restore every renderer's authored state when this manager is disabled.
    /// This prevents a temporarily disabled or removed LOD component from
    /// leaving scenery hidden or permanently stripped of its shadows.
    /// </summary>
    public void RestoreAll()
    {
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            Entry entry = entries[i];
            if (entry.Renderer == null) continue;
            entry.Renderer.enabled = entry.OriginalEnabled;
            entry.Renderer.shadowCastingMode = entry.OriginalShadowMode;
            entry.Renderer.receiveShadows = entry.OriginalReceiveShadows;
            entry.CurrentLevel = LodLevel.Near;
        }
        elapsed = 0f;
    }

    private void OnDisable()
    {
        RestoreAll();
    }

    /// <summary>Register one placed scenery renderer with this shared manager.</summary>
    public void Register(Transform target, Renderer renderer)
    {
        if (target == null || renderer == null) return;
        if (!registeredRenderers.Add(renderer)) return;

        entries.Add(new Entry
        {
            Target = target,
            Renderer = renderer,
            OriginalEnabled = renderer.enabled,
            OriginalShadowMode = renderer.shadowCastingMode,
            OriginalReceiveShadows = renderer.receiveShadows,
            CurrentLevel = LodLevel.Near
        });
    }

    private void Update()
    {
        elapsed += Time.unscaledDeltaTime;
        if (elapsed < UpdateInterval) return;
        elapsed = 0f;

        Camera camera = Camera.main;
        if (camera == null) return;
        Vector3 cameraPosition = camera.transform.position;

        for (int i = entries.Count - 1; i >= 0; i--)
        {
            Entry entry = entries[i];
            if (entry.Target == null || entry.Renderer == null)
            {
                // Remove the managed reference too; otherwise destroyed
                // renderers would remain rooted by the membership set.
                if (entry.Renderer != null)
                    registeredRenderers.Remove(entry.Renderer);
                entries.RemoveAt(i);
                continue;
            }

            Vector3 objectPosition = entry.Target.position;
            float dx = objectPosition.x - cameraPosition.x;
            float dy = objectPosition.y - cameraPosition.y;
            float dz = objectPosition.z - cameraPosition.z;
            float distanceSquared = dx * dx + dy * dy + dz * dz;
            if (float.IsNaN(distanceSquared) || float.IsInfinity(distanceSquared))
                continue;

            LodLevel next = EvaluateWithHysteresis(entry.CurrentLevel, distanceSquared);
            if (next == entry.CurrentLevel) continue;
            entry.CurrentLevel = next;
            ApplyLevel(entry, next);
        }
    }

    public static LodLevel EvaluateLevel(float distance)
    {
        if (float.IsNaN(distance) || float.IsInfinity(distance) || distance < 0f)
            return LodLevel.Near;
        if (distance >= DefaultFarDistance) return LodLevel.Far;
        if (distance >= DefaultNearDistance) return LodLevel.Middle;
        return LodLevel.Near;
    }

    private static LodLevel EvaluateWithHysteresis(LodLevel current, float distanceSquared)
    {
        float nearEnterSquared = NearEnterDistance * NearEnterDistance;
        float nearExitSquared = NearExitDistance * NearExitDistance;
        float farEnterSquared = FarEnterDistance * FarEnterDistance;
        float farExitSquared = FarExitDistance * FarExitDistance;

        if (current == LodLevel.Near)
        {
            if (distanceSquared >= farEnterSquared) return LodLevel.Far;
            if (distanceSquared >= nearExitSquared) return LodLevel.Middle;
            return LodLevel.Near;
        }
        if (current == LodLevel.Far)
        {
            if (distanceSquared <= nearEnterSquared) return LodLevel.Near;
            if (distanceSquared <= farExitSquared) return LodLevel.Middle;
            return LodLevel.Far;
        }
        if (distanceSquared <= nearEnterSquared) return LodLevel.Near;
        if (distanceSquared >= farEnterSquared) return LodLevel.Far;
        return LodLevel.Middle;
    }

    private static void ApplyLevel(Entry entry, LodLevel level)
    {
        Renderer renderer = entry.Renderer;
        if (level == LodLevel.Far)
        {
            renderer.enabled = false;
            return;
        }

        renderer.enabled = entry.OriginalEnabled;
        if (level == LodLevel.Middle)
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
        else
        {
            renderer.shadowCastingMode = entry.OriginalShadowMode;
            renderer.receiveShadows = entry.OriginalReceiveShadows;
        }
    }
}
