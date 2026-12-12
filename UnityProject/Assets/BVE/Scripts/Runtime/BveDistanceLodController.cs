using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Centralized distance-based visibility and shadow LOD for placed scenery.
/// A spatial grid limits per-renderer distance checks to cells near the
/// camera, so long routes do not scan every scenery renderer every update.
/// Individual renderer distances and the original LOD hysteresis are retained.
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
    private const float SpatialCellSize = 128f;
    // A sphere enclosing every point in a 128m cube. If the cell center is
    // farther than the LOD threshold plus this radius, no renderer pivot in
    // that cell can cross the threshold.
    internal const float SpatialCellHalfDiagonalMeters = 110.852f;
    private const float StaleEntrySweepInterval = 5f;

    private sealed class Entry
    {
        public Transform Target;
        public Renderer Renderer;
        public bool OriginalEnabled;
        public ShadowCastingMode OriginalShadowMode;
        public bool OriginalReceiveShadows;
        public LodLevel CurrentLevel;
    }

    private struct SpatialCellKey : IEquatable<SpatialCellKey>
    {
        public readonly int X;
        public readonly int Y;
        public readonly int Z;

        public SpatialCellKey(int x, int y, int z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public bool Equals(SpatialCellKey other)
        {
            return X == other.X && Y == other.Y && Z == other.Z;
        }

        public override bool Equals(object obj)
        {
            return obj is SpatialCellKey && Equals((SpatialCellKey)obj);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = X * 73856093;
                hash ^= Y * 19349663;
                hash ^= Z * 83492791;
                return hash;
            }
        }
    }

    private sealed class SpatialCell
    {
        public readonly List<Entry> Entries = new List<Entry>();
        public bool IsActive;
        public bool NeedsInitialUpdate = true;
    }

    private readonly List<Entry> entries = new List<Entry>();
    private readonly HashSet<Renderer> registeredRenderers =
        new HashSet<Renderer>();
    private readonly Dictionary<SpatialCellKey, SpatialCell> cells =
        new Dictionary<SpatialCellKey, SpatialCell>();
    private readonly List<SpatialCellKey> emptyCellKeys =
        new List<SpatialCellKey>();
    private float elapsed;
    private float staleEntrySweepElapsed;
    private bool entryListNeedsCompaction;

    public int RegisteredRendererCount { get { return registeredRenderers.Count; } }

    /// <summary>
    /// Restore every renderer's authored state when this manager is disabled.
    /// Mark cells for an initial pass if the manager is later re-enabled.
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

        foreach (KeyValuePair<SpatialCellKey, SpatialCell> pair in cells)
        {
            pair.Value.IsActive = false;
            pair.Value.NeedsInitialUpdate = true;
        }
        elapsed = 0f;
        staleEntrySweepElapsed = 0f;
    }

    private void OnDisable()
    {
        RestoreAll();
    }

    /// <summary>Register one placed scenery renderer with this shared manager.</summary>
    public void Register(Transform target, Renderer renderer)
    {
        if (target == null || renderer == null || !registeredRenderers.Add(renderer))
            return;

        SpatialCellKey key;
        Vector3 position = target.position;
        int cellX, cellY, cellZ;
        if (!TryGetSpatialCellCoordinates(
            position.x, position.y, position.z,
            out cellX, out cellY, out cellZ))
        {
            registeredRenderers.Remove(renderer);
            return;
        }
        key = new SpatialCellKey(cellX, cellY, cellZ);

        var entry = new Entry
        {
            Target = target,
            Renderer = renderer,
            OriginalEnabled = renderer.enabled,
            OriginalShadowMode = renderer.shadowCastingMode,
            OriginalReceiveShadows = renderer.receiveShadows,
            CurrentLevel = LodLevel.Near
        };
        entries.Add(entry);

        SpatialCell cell;
        if (!cells.TryGetValue(key, out cell))
        {
            cell = new SpatialCell();
            cells.Add(key, cell);
        }
        cell.Entries.Add(entry);
        // A new registration may arrive in a cell that has already been
        // culled or is currently active. Re-evaluate that cell on the next pass.
        cell.NeedsInitialUpdate = true;
    }

    private void Update()
    {
        float deltaTime = Time.unscaledDeltaTime;
        if (!float.IsNaN(deltaTime) && !float.IsInfinity(deltaTime) && deltaTime > 0f)
        {
            elapsed += deltaTime;
            staleEntrySweepElapsed += deltaTime;
        }

        if (staleEntrySweepElapsed >= StaleEntrySweepInterval)
        {
            SweepDestroyedEntries();
            staleEntrySweepElapsed = 0f;
        }

        if (elapsed < UpdateInterval) return;
        elapsed = 0f;

        Camera camera = Camera.main;
        if (camera == null) return;
        Vector3 cameraPosition = camera.transform.position;
        emptyCellKeys.Clear();

        foreach (KeyValuePair<SpatialCellKey, SpatialCell> pair in cells)
        {
            SpatialCell cell = pair.Value;
            if (cell == null || cell.Entries.Count == 0)
            {
                emptyCellKeys.Add(pair.Key);
                continue;
            }

            Vector3 center = GetSpatialCellCenter(pair.Key);
            float dx = center.x - cameraPosition.x;
            float dy = center.y - cameraPosition.y;
            float dz = center.z - cameraPosition.z;
            float distanceSquared = dx * dx + dy * dy + dz * dz;
            float centerDistance = float.IsNaN(distanceSquared) ||
                float.IsInfinity(distanceSquared) || distanceSquared < 0f
                ? float.NaN : (float)Math.Sqrt(distanceSquared);

            if (!ShouldProcessSpatialCell(
                centerDistance, cell.IsActive, cell.NeedsInitialUpdate))
                continue;

            for (int i = cell.Entries.Count - 1; i >= 0; i--)
            {
                Entry entry = cell.Entries[i];
                if (entry.Target == null || entry.Renderer == null)
                {
                    registeredRenderers.Remove(entry.Renderer);
                    cell.Entries.RemoveAt(i);
                    entryListNeedsCompaction = true;
                    continue;
                }

                Vector3 objectPosition = entry.Target.position;
                float objectDx = objectPosition.x - cameraPosition.x;
                float objectDy = objectPosition.y - cameraPosition.y;
                float objectDz = objectPosition.z - cameraPosition.z;
                float objectDistanceSquared =
                    objectDx * objectDx +
                    objectDy * objectDy +
                    objectDz * objectDz;
                if (float.IsNaN(objectDistanceSquared) ||
                    float.IsInfinity(objectDistanceSquared))
                    continue;

                LodLevel next = EvaluateWithHysteresis(
                    entry.CurrentLevel, objectDistanceSquared);
                if (next == entry.CurrentLevel) continue;
                entry.CurrentLevel = next;
                ApplyLevel(entry, next);
            }

            cell.NeedsInitialUpdate = false;
            // Active cells are processed continuously. Once the entire cell is
            // beyond the far-enter shell it is processed one final time, then
            // skipped until it comes back inside the wider re-entry shell.
            if (!float.IsNaN(centerDistance) && !float.IsInfinity(centerDistance))
                cell.IsActive = IsSpatialCellActiveAtDistance(centerDistance);

            if (cell.Entries.Count == 0)
                emptyCellKeys.Add(pair.Key);
        }

        for (int i = 0; i < emptyCellKeys.Count; i++)
            cells.Remove(emptyCellKeys[i]);
        emptyCellKeys.Clear();
    }

    private void SweepDestroyedEntries()
    {
        bool removedAny = false;
        emptyCellKeys.Clear();
        foreach (KeyValuePair<SpatialCellKey, SpatialCell> pair in cells)
        {
            SpatialCell cell = pair.Value;
            if (cell == null)
            {
                emptyCellKeys.Add(pair.Key);
                continue;
            }

            for (int i = cell.Entries.Count - 1; i >= 0; i--)
            {
                Entry entry = cell.Entries[i];
                if (entry.Target != null && entry.Renderer != null)
                    continue;
                registeredRenderers.Remove(entry.Renderer);
                cell.Entries.RemoveAt(i);
                removedAny = true;
                entryListNeedsCompaction = true;
            }
            if (cell.Entries.Count == 0)
                emptyCellKeys.Add(pair.Key);
        }

        for (int i = 0; i < emptyCellKeys.Count; i++)
            cells.Remove(emptyCellKeys[i]);
        emptyCellKeys.Clear();

        // The global list exists only to restore authored renderer state when
        // this component is disabled. Compact it periodically, not once per
        // destroyed renderer, so route replacement does not become quadratic.
        if (removedAny || entryListNeedsCompaction)
        {
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                Entry entry = entries[i];
                if (entry.Target == null || entry.Renderer == null)
                    entries.RemoveAt(i);
            }
            entryListNeedsCompaction = false;
        }
    }

    internal static bool TryGetSpatialCellCoordinates(
        float x, float y, float z,
        out int cellX, out int cellY, out int cellZ)
    {
        cellX = cellY = cellZ = 0;
        if (float.IsNaN(x) || float.IsInfinity(x) ||
            float.IsNaN(y) || float.IsInfinity(y) ||
            float.IsNaN(z) || float.IsInfinity(z))
            return false;

        double fx = Math.Floor(x / SpatialCellSize);
        double fy = Math.Floor(y / SpatialCellSize);
        double fz = Math.Floor(z / SpatialCellSize);
        if (fx < int.MinValue || fx > int.MaxValue ||
            fy < int.MinValue || fy > int.MaxValue ||
            fz < int.MinValue || fz > int.MaxValue)
            return false;

        cellX = (int)fx;
        cellY = (int)fy;
        cellZ = (int)fz;
        return true;
    }

    internal static bool ShouldProcessSpatialCell(
        float centerDistance, bool currentlyActive, bool needsInitialUpdate)
    {
        if (needsInitialUpdate || currentlyActive) return true;
        if (float.IsNaN(centerDistance) || float.IsInfinity(centerDistance) ||
            centerDistance < 0f)
            return false;

        // A previously culled cell is revisited only when one of its renderer
        // pivots could have crossed the existing FarExitDistance threshold.
        return centerDistance <= FarExitDistance + SpatialCellHalfDiagonalMeters;
    }

    internal static bool IsSpatialCellActiveAtDistance(float centerDistance)
    {
        return !float.IsNaN(centerDistance) &&
            !float.IsInfinity(centerDistance) &&
            centerDistance >= 0f &&
            centerDistance <= FarEnterDistance + SpatialCellHalfDiagonalMeters;
    }

    private static Vector3 GetSpatialCellCenter(SpatialCellKey key)
    {
        return new Vector3(
            (key.X + 0.5f) * SpatialCellSize,
            (key.Y + 0.5f) * SpatialCellSize,
            (key.Z + 0.5f) * SpatialCellSize);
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
