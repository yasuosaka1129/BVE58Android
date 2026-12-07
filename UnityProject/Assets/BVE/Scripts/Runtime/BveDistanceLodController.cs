using System;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Distance-based visibility and shadow LOD for an individual placed scenery object.
/// Near objects retain their original renderer settings; middle-distance objects
/// stop casting/receiving shadows; far objects are culled entirely.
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

    private Renderer[] renderers = new Renderer[0];
    private bool[] originalEnabled = new bool[0];
    private ShadowCastingMode[] originalShadowModes = new ShadowCastingMode[0];
    private bool[] originalReceiveShadows = new bool[0];
    private LodLevel currentLevel = LodLevel.Near;
    private bool configured;

    public LodLevel CurrentLevel { get { return currentLevel; } }

    /// <summary>Attach the renderers belonging to one placed object.</summary>
    public void Configure(Renderer[] targetRenderers)
    {
        renderers = targetRenderers ?? new Renderer[0];
        originalEnabled = new bool[renderers.Length];
        originalShadowModes = new ShadowCastingMode[renderers.Length];
        originalReceiveShadows = new bool[renderers.Length];
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null) continue;
            originalEnabled[i] = renderer.enabled;
            originalShadowModes[i] = renderer.shadowCastingMode;
            originalReceiveShadows[i] = renderer.receiveShadows;
        }
        configured = true;
        ApplyLevel(LodLevel.Near);
    }

    private void Update()
    {
        if (!configured || renderers.Length == 0) return;
        Camera camera = Camera.main;
        if (camera == null) return;

        Vector3 cameraPosition = camera.transform.position;
        Vector3 objectPosition = transform.position;
        float dx = objectPosition.x - cameraPosition.x;
        float dy = objectPosition.y - cameraPosition.y;
        float dz = objectPosition.z - cameraPosition.z;
        float distanceSquared = dx * dx + dy * dy + dz * dz;
        if (float.IsNaN(distanceSquared) || float.IsInfinity(distanceSquared)) return;

        LodLevel next = EvaluateWithHysteresis(currentLevel, distanceSquared);
        if (next != currentLevel)
        {
            currentLevel = next;
            ApplyLevel(currentLevel);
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

    private void ApplyLevel(LodLevel level)
    {
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null) continue;

            if (level == LodLevel.Far)
            {
                renderer.enabled = false;
                continue;
            }

            renderer.enabled = originalEnabled[i];
            if (level == LodLevel.Middle)
            {
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            else
            {
                renderer.shadowCastingMode = originalShadowModes[i];
                renderer.receiveShadows = originalReceiveShadows[i];
            }
        }
    }
}
