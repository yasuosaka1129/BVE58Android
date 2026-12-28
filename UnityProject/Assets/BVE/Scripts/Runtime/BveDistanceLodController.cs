using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Centralized distance-based visibility and shadow LOD for placed scenery.
/// One shared manager services all renderers. After a one-time initialization
/// pass, only active cells and a camera-neighbourhood grid sized from the
/// configured draw distance are queried; the whole route is not scanned
/// every LOD tick. The far cull distance follows the graphics draw-distance
/// setting (and therefore the camera far plane) instead of a fixed 180 m,
/// which previously hid all scenery beyond 190 m even at maximum quality.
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
    // Fallback before the graphics settings are applied (and for
    // invalid values): the practical default draw distance, ~1500 m
    // (graphics level 8/10). The historical 180 m fallback hid the
    // track beyond 190 m whenever it was in effect.
    public const float DefaultFarDistance = 1500f;
    private const float NearEnterDistance = 58f;
    private const float NearExitDistance = 72f;
    private const float FarHysteresisMeters = 10f;
    private const float MinimumDrawDistance = 90f;
    private const float MaximumDrawDistance = 4000f; // headroom above the 2500 m setting maximum
    private const float UpdateInterval = 0.2f;
    private const float SpatialCellSize = 128f;
    internal const int SpatialCellSearchRadiusInCells = 3;
    internal const float SpatialCellHalfDiagonalMeters = 110.852f;
    private const float StaleEntrySweepInterval = 5f;

    private static float drawDistanceMeters = DefaultFarDistance;
    // Near level keeps shadow casting/receiving; middle disables both.
    // BveShadowRuntime widens this to the shadow distance so casters
    // exist across the whole shadow map, not just the historical 65 m.
    private static float shadowNearDistance = DefaultNearDistance;

    public static float ShadowNearDistance
    {
        get { return shadowNearDistance; }
    }

    public static void SetShadowNearDistance(float meters)
    {
        if (float.IsNaN(meters) || float.IsInfinity(meters) ||
            meters < DefaultNearDistance)
        {
            shadowNearDistance = DefaultNearDistance;
            return;
        }
        shadowNearDistance = meters > MaximumDrawDistance
            ? MaximumDrawDistance : meters;
    }

    /// <summary>
    /// Far cull distance in metres. Driven by the graphics draw-distance
    /// setting so scenery remains visible out to the camera far plane.
    /// Defaults to 1500 m until settings are applied.
    /// </summary>
    public static float DrawDistanceMeters
    {
        get { return drawDistanceMeters; }
    }

    public static void SetDrawDistanceMeters(float meters)
    {
        if (float.IsNaN(meters) || float.IsInfinity(meters) || meters <= 0f)
        {
            drawDistanceMeters = DefaultFarDistance;
            return;
        }
        drawDistanceMeters = meters < MinimumDrawDistance
            ? MinimumDrawDistance
            : (meters > MaximumDrawDistance ? MaximumDrawDistance : meters);
    }

    internal static float FarEnterDistanceFor(float farDistance)
    {
        return farDistance + FarHysteresisMeters;
    }

    internal static float FarExitDistanceFor(float farDistance)
    {
        float exit = farDistance - FarHysteresisMeters;
        return exit > NearExitDistance ? exit : NearExitDistance + 1f;
    }

    internal static int SpatialCellSearchRadiusForDistance(float farDistance)
    {
        return SpatialCellSearchRadiusForDistance(farDistance, 0f);
    }

    internal static int SpatialCellSearchRadiusForDistance(
        float farDistance, float maxBoundsRadius)
    {
        // A renderer stays visible while its bounds sphere reaches the
        // far-exit distance, so cells holding large parts (a 25 m
        // tunnel-wall segment has a ~13 m bounds radius, a ground
        // plane several hundred metres) must be revisited from
        // correspondingly farther away.
        float threshold = FarExitDistanceFor(farDistance) +
            SpatialCellHalfDiagonalMeters +
            CappedBoundsRadius(maxBoundsRadius);
        int radius = (int)Math.Ceiling(
            (threshold - SpatialCellSize * 0.5f) / SpatialCellSize);
        return radius < SpatialCellSearchRadiusInCells
            ? SpatialCellSearchRadiusInCells : radius;
    }

    // Bounds-radius contribution to the LOD distance test, capped so a
    // single huge ground plane cannot keep every cell active forever.
    internal const float MaxBoundsRadiusContributionMeters = 100f;

    internal static float CappedBoundsRadius(float boundsRadius)
    {
        if (float.IsNaN(boundsRadius) || float.IsInfinity(boundsRadius) ||
            boundsRadius <= 0f)
            return 0f;
        return boundsRadius > MaxBoundsRadiusContributionMeters
            ? MaxBoundsRadiusContributionMeters : boundsRadius;
    }

    /// <summary>
    /// Distance from the camera to the nearest point of a renderer's
    /// bounds sphere. Culling by bounds centre alone hid long parts
    /// (tunnel walls, platforms, ground planes) whose centre had
    /// passed the draw distance while their geometry was still in
    /// front of the train.
    /// </summary>
    internal static float EffectiveDistance(
        float centerDistance, float boundsRadius)
    {
        if (float.IsNaN(centerDistance) ||
            float.IsInfinity(centerDistance) || centerDistance < 0f)
            return centerDistance;
        float effective = centerDistance - CappedBoundsRadius(boundsRadius);
        return effective > 0f ? effective : 0f;
    }

    private sealed class Entry
    {
        public Transform Target;
        public Renderer Renderer;
        public bool OriginalEnabled;
        public ShadowCastingMode OriginalShadowMode;
        public bool OriginalReceiveShadows;
        public LodLevel CurrentLevel;
        public float BoundsRadius;
        public SpatialCellKey CellKey;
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
    private readonly HashSet<SpatialCellKey> pendingInitialCellKeys =
        new HashSet<SpatialCellKey>();
    private readonly HashSet<SpatialCellKey> activeCellKeys =
        new HashSet<SpatialCellKey>();
    private readonly HashSet<SpatialCellKey> processedCellKeys =
        new HashSet<SpatialCellKey>();
    private readonly List<SpatialCellKey> cellWork = new List<SpatialCellKey>();
    private readonly List<SpatialCellKey> emptyCellKeys =
        new List<SpatialCellKey>();
    private float elapsed;
    private float staleEntrySweepElapsed;
    private bool entryListNeedsCompaction;
    private float lastAppliedDrawDistanceMeters = DefaultFarDistance;
    private float maxBoundsRadius;
    private bool hasLastGridSearchKey;
    private SpatialCellKey lastGridSearchKey;
    private float lastGridSearchDrawDistance;
    private float lastGridSearchMaxBoundsRadius;

    public int RegisteredRendererCount { get { return registeredRenderers.Count; } }

    /// <summary>Renderers currently enabled and active in the hierarchy.
    /// Used by the on-screen render diagnostics; not called per frame.</summary>
    public int VisibleRendererCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                Renderer renderer = entries[i].Renderer;
                if (renderer != null && renderer.enabled)
                    count++;
            }
            return count;
        }
    }
    internal int SpatialCellCount { get { return cells.Count; } }
    internal int ActiveSpatialCellCount { get { return activeCellKeys.Count; } }
    internal int PendingInitialSpatialCellCount { get { return pendingInitialCellKeys.Count; } }

    /// <summary>
    /// Uses the renderer's world-space bounds centre for spatial LOD. This is
    /// important for PutBetween meshes: their vertices are already expressed
    /// in world coordinates while their instance transform remains at origin.
    /// Falling back to the transform pivot keeps renderers without valid bounds
    /// compatible with the previous behavior.
    /// </summary>
    internal static bool TryGetRendererLodPosition(
        Transform target, Renderer renderer, out Vector3 position)
    {
        float boundsRadius;
        return TryGetRendererLodPosition(
            target, renderer, out position, out boundsRadius);
    }

    internal static bool TryGetRendererLodPosition(
        Transform target, Renderer renderer,
        out Vector3 position, out float boundsRadius)
    {
        position = new Vector3();
        boundsRadius = 0f;
        if (renderer != null)
        {
            Bounds bounds = renderer.bounds;
            Vector3 center = bounds.center;
            Vector3 size = bounds.size;
            bool hasSize = Math.Abs(size.x) > 1e-6f ||
                Math.Abs(size.y) > 1e-6f ||
                Math.Abs(size.z) > 1e-6f;
            if (hasSize && IsFiniteVector(center) && IsFiniteVector(size))
            {
                position = center;
                double halfX = size.x * 0.5;
                double halfY = size.y * 0.5;
                double halfZ = size.z * 0.5;
                boundsRadius = (float)Math.Sqrt(
                    halfX * halfX + halfY * halfY + halfZ * halfZ);
                return true;
            }
        }

        if (target == null) return false;
        position = target.position;
        return IsFiniteVector(position);
    }

    private static bool IsFiniteVector(Vector3 value)
    {
        return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
    }

    private static bool IsFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }

    /// <summary>
    /// Restore authored renderer state when this manager is disabled. A later
    /// enable starts a fresh one-time initial pass before local cell queries.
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

        pendingInitialCellKeys.Clear();
        activeCellKeys.Clear();
        hasLastGridSearchKey = false;
        foreach (KeyValuePair<SpatialCellKey, SpatialCell> pair in cells)
        {
            pair.Value.IsActive = false;
            pair.Value.NeedsInitialUpdate = true;
            pendingInitialCellKeys.Add(pair.Key);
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

        Vector3 position;
        float boundsRadius;
        int cellX, cellY, cellZ;
        if (!TryGetRendererLodPosition(
                target, renderer, out position, out boundsRadius) ||
            !TryGetSpatialCellCoordinates(
                position.x, position.y, position.z,
                out cellX, out cellY, out cellZ))
        {
            registeredRenderers.Remove(renderer);
            return;
        }

        var key = new SpatialCellKey(cellX, cellY, cellZ);
        var entry = new Entry
        {
            Target = target,
            Renderer = renderer,
            OriginalEnabled = renderer.enabled,
            OriginalShadowMode = renderer.shadowCastingMode,
            OriginalReceiveShadows = renderer.receiveShadows,
            CurrentLevel = LodLevel.Near,
            BoundsRadius = boundsRadius,
            CellKey = key
        };
        entries.Add(entry);
        if (boundsRadius > maxBoundsRadius)
            maxBoundsRadius = boundsRadius;

        SpatialCell cell;
        if (!cells.TryGetValue(key, out cell))
        {
            cell = new SpatialCell();
            cells.Add(key, cell);
        }
        cell.Entries.Add(entry);
        cell.NeedsInitialUpdate = true;
        pendingInitialCellKeys.Add(key);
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
        processedCellKeys.Clear();

        // A draw-distance change invalidates every previous far-cull
        // decision, including cells that are currently inactive.
        if (lastAppliedDrawDistanceMeters != drawDistanceMeters)
        {
            lastAppliedDrawDistanceMeters = drawDistanceMeters;
            foreach (KeyValuePair<SpatialCellKey, SpatialCell> pair in cells)
            {
                if (pair.Value == null) continue;
                pair.Value.NeedsInitialUpdate = true;
                pendingInitialCellKeys.Add(pair.Key);
            }
        }

        // Every cell is initialized once (or once after a new registration).
        // Route world creation is incremental, so this set normally contains
        // only the cells registered since the previous update.
        cellWork.Clear();
        foreach (SpatialCellKey key in pendingInitialCellKeys)
            cellWork.Add(key);
        for (int i = 0; i < cellWork.Count; i++)
        {
            SpatialCellKey key = cellWork[i];
            SpatialCell cell;
            if (cells.TryGetValue(key, out cell))
                ProcessCell(key, cell, cameraPosition);
            processedCellKeys.Add(key);
        }
        // Remove only the keys just processed: ProcessCell can migrate
        // an entry into another cell and queue that cell for its first
        // evaluation, and clearing the whole set would drop it.
        for (int i = 0; i < cellWork.Count; i++)
            pendingInitialCellKeys.Remove(cellWork[i]);

        // Continue updating only cells which could still contain a visible or
        // near/middle renderer. Cells beyond the conservative far shell receive
        // one final pass and are then removed from this active set.
        cellWork.Clear();
        foreach (SpatialCellKey key in activeCellKeys)
            cellWork.Add(key);
        for (int i = 0; i < cellWork.Count; i++)
        {
            SpatialCellKey key = cellWork[i];
            if (processedCellKeys.Contains(key)) continue;
            SpatialCell cell;
            if (cells.TryGetValue(key, out cell))
                ProcessCell(key, cell, cameraPosition);
        }

        // Reactivate nearby culled cells by looking up a grid around the
        // camera sized from the configured draw distance. The cell-centre
        // distance test in ProcessCell removes corner cells which cannot
        // cross the renderer's far-exit threshold.
        int searchRadius = SpatialCellSearchRadiusForDistance(
            drawDistanceMeters, maxBoundsRadius);
        int cameraCellX, cameraCellY, cameraCellZ;
        // The grid lookup is (2*radius+1)^3 dictionary probes; with a
        // large bounds radius in play that is tens of thousands per
        // tick. Culled cells can only become relevant when the camera
        // moves or the distances change, so repeat the search only
        // after the camera crosses a 32 m quantum (or a distance
        // parameter changes). Pending/active cells above are still
        // evaluated every tick.
        var gridSearchKey = new SpatialCellKey(
            (int)Math.Floor(cameraPosition.x / 32f),
            (int)Math.Floor(cameraPosition.y / 32f),
            (int)Math.Floor(cameraPosition.z / 32f));
        bool gridSearchNeeded = !hasLastGridSearchKey ||
            !gridSearchKey.Equals(lastGridSearchKey) ||
            lastGridSearchDrawDistance != drawDistanceMeters ||
            lastGridSearchMaxBoundsRadius != maxBoundsRadius;
        if (gridSearchNeeded && TryGetSpatialCellCoordinates(
            cameraPosition.x, cameraPosition.y, cameraPosition.z,
            out cameraCellX, out cameraCellY, out cameraCellZ))
        {
            hasLastGridSearchKey = true;
            lastGridSearchKey = gridSearchKey;
            lastGridSearchDrawDistance = drawDistanceMeters;
            lastGridSearchMaxBoundsRadius = maxBoundsRadius;
            for (int x = -searchRadius; x <= searchRadius; x++)
            {
                long candidateX = (long)cameraCellX + x;
                if (candidateX < int.MinValue || candidateX > int.MaxValue) continue;
                for (int y = -searchRadius; y <= searchRadius; y++)
                {
                    long candidateY = (long)cameraCellY + y;
                    if (candidateY < int.MinValue || candidateY > int.MaxValue) continue;
                    for (int z = -searchRadius; z <= searchRadius; z++)
                    {
                        long candidateZ = (long)cameraCellZ + z;
                        if (candidateZ < int.MinValue || candidateZ > int.MaxValue) continue;
                        var key = new SpatialCellKey(
                            (int)candidateX, (int)candidateY, (int)candidateZ);
                        if (activeCellKeys.Contains(key) ||
                            processedCellKeys.Contains(key))
                            continue;

                        SpatialCell cell;
                        if (cells.TryGetValue(key, out cell))
                            ProcessCell(key, cell, cameraPosition);
                    }
                }
            }
        }

        for (int i = 0; i < emptyCellKeys.Count; i++)
        {
            SpatialCellKey key = emptyCellKeys[i];
            SpatialCell cell;
            // An entry may have migrated into this cell after it was
            // marked empty earlier in the same update; only remove
            // cells that are still empty.
            if (cells.TryGetValue(key, out cell) &&
                cell != null && cell.Entries.Count > 0)
                continue;
            cells.Remove(key);
            activeCellKeys.Remove(key);
            pendingInitialCellKeys.Remove(key);
        }
        emptyCellKeys.Clear();
        processedCellKeys.Clear();
        cellWork.Clear();
    }

    private void ProcessCell(
        SpatialCellKey key, SpatialCell cell, Vector3 cameraPosition)
    {
        if (cell == null || cell.Entries.Count == 0)
        {
            activeCellKeys.Remove(key);
            pendingInitialCellKeys.Remove(key);
            emptyCellKeys.Add(key);
            return;
        }

        Vector3 center = GetSpatialCellCenter(key);
        float dx = center.x - cameraPosition.x;
        float dy = center.y - cameraPosition.y;
        float dz = center.z - cameraPosition.z;
        float distanceSquared = dx * dx + dy * dy + dz * dz;
        float centerDistance = float.IsNaN(distanceSquared) ||
            float.IsInfinity(distanceSquared) || distanceSquared < 0f
            ? float.NaN : (float)Math.Sqrt(distanceSquared);

        if (!ShouldProcessSpatialCell(
            centerDistance, cell.IsActive, cell.NeedsInitialUpdate,
            drawDistanceMeters, maxBoundsRadius))
            return;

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

            Vector3 objectPosition;
            float boundsRadius;
            if (!TryGetRendererLodPosition(
                entry.Target, entry.Renderer,
                out objectPosition, out boundsRadius))
                continue;
            entry.BoundsRadius = boundsRadius;
            if (boundsRadius > maxBoundsRadius)
                maxBoundsRadius = boundsRadius;

            // Registration can happen before the instance hierarchy is
            // parented/active, when renderer.bounds may not yet report
            // the world position; the entry then lands in the wrong
            // spatial cell, is culled on its first evaluation, and is
            // never revisited because the camera-neighbourhood search
            // only looks at cells around the camera. Move the entry to
            // the cell its current bounds centre belongs to so a
            // misplaced tunnel wall/platform segment recovers instead
            // of staying invisible for the whole session.
            int entryCellX, entryCellY, entryCellZ;
            if (TryGetSpatialCellCoordinates(
                    objectPosition.x, objectPosition.y, objectPosition.z,
                    out entryCellX, out entryCellY, out entryCellZ))
            {
                var entryKey = new SpatialCellKey(
                    entryCellX, entryCellY, entryCellZ);
                if (!entryKey.Equals(key))
                {
                    cell.Entries.RemoveAt(i);
                    entry.CellKey = entryKey;
                    SpatialCell targetCell;
                    if (!cells.TryGetValue(entryKey, out targetCell))
                    {
                        targetCell = new SpatialCell();
                        cells.Add(entryKey, targetCell);
                    }
                    targetCell.Entries.Add(entry);
                    targetCell.NeedsInitialUpdate = true;
                    pendingInitialCellKeys.Add(entryKey);
                    continue;
                }
            }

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

            float effectiveDistance = EffectiveDistance(
                (float)Math.Sqrt(objectDistanceSquared), boundsRadius);
            LodLevel next = EvaluateWithHysteresis(
                entry.CurrentLevel,
                effectiveDistance * effectiveDistance,
                drawDistanceMeters);
            if (next == entry.CurrentLevel) continue;
            entry.CurrentLevel = next;
            ApplyLevel(entry, next);
        }

        cell.NeedsInitialUpdate = false;
        pendingInitialCellKeys.Remove(key);
        cell.IsActive = IsSpatialCellActiveAtDistance(
            centerDistance, drawDistanceMeters, maxBoundsRadius);
        if (cell.IsActive)
            activeCellKeys.Add(key);
        else
            activeCellKeys.Remove(key);

        if (cell.Entries.Count == 0)
            emptyCellKeys.Add(key);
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
        {
            SpatialCellKey key = emptyCellKeys[i];
            cells.Remove(key);
            activeCellKeys.Remove(key);
            pendingInitialCellKeys.Remove(key);
        }
        emptyCellKeys.Clear();

        if (removedAny || entryListNeedsCompaction)
        {
            // This global list is used only to restore authored renderer state
            // when disabled. Compact it periodically, not once per destroyed
            // renderer, so route replacement does not become quadratic.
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
        return ShouldProcessSpatialCell(
            centerDistance, currentlyActive, needsInitialUpdate,
            DefaultFarDistance);
    }

    internal static bool ShouldProcessSpatialCell(
        float centerDistance, bool currentlyActive, bool needsInitialUpdate,
        float farDistance)
    {
        return ShouldProcessSpatialCell(
            centerDistance, currentlyActive, needsInitialUpdate,
            farDistance, 0f);
    }

    internal static bool ShouldProcessSpatialCell(
        float centerDistance, bool currentlyActive, bool needsInitialUpdate,
        float farDistance, float maxBoundsRadius)
    {
        if (needsInitialUpdate || currentlyActive) return true;
        if (float.IsNaN(centerDistance) || float.IsInfinity(centerDistance) ||
            centerDistance < 0f)
            return false;

        // A previously culled cell is revisited only when one of its
        // renderers' bounds spheres could have crossed the far-exit
        // threshold.
        return centerDistance <= FarExitDistanceFor(farDistance) +
            SpatialCellHalfDiagonalMeters +
            CappedBoundsRadius(maxBoundsRadius);
    }

    internal static bool IsSpatialCellActiveAtDistance(float centerDistance)
    {
        return IsSpatialCellActiveAtDistance(centerDistance, DefaultFarDistance);
    }

    internal static bool IsSpatialCellActiveAtDistance(
        float centerDistance, float farDistance)
    {
        return IsSpatialCellActiveAtDistance(centerDistance, farDistance, 0f);
    }

    internal static bool IsSpatialCellActiveAtDistance(
        float centerDistance, float farDistance, float maxBoundsRadius)
    {
        return !float.IsNaN(centerDistance) &&
            !float.IsInfinity(centerDistance) &&
            centerDistance >= 0f &&
            centerDistance <= FarEnterDistanceFor(farDistance) +
                SpatialCellHalfDiagonalMeters +
                CappedBoundsRadius(maxBoundsRadius);
    }

    private static Vector3 GetSpatialCellCenter(SpatialCellKey key)
    {
        return new Vector3(
            ((float)key.X + 0.5f) * SpatialCellSize,
            ((float)key.Y + 0.5f) * SpatialCellSize,
            ((float)key.Z + 0.5f) * SpatialCellSize);
    }

    public static LodLevel EvaluateLevel(float distance)
    {
        return EvaluateLevel(distance, DefaultFarDistance);
    }

    public static LodLevel EvaluateLevel(float distance, float farDistance)
    {
        if (float.IsNaN(distance) || float.IsInfinity(distance) || distance < 0f)
            return LodLevel.Near;
        float far = float.IsNaN(farDistance) ||
            float.IsInfinity(farDistance) || farDistance <= shadowNearDistance
            ? DefaultFarDistance : farDistance;
        if (distance >= far) return LodLevel.Far;
        if (distance >= shadowNearDistance) return LodLevel.Middle;
        return LodLevel.Near;
    }

    private static LodLevel EvaluateWithHysteresis(
        LodLevel current, float distanceSquared, float farDistance)
    {
        float nearEnter = shadowNearDistance -
            (DefaultNearDistance - NearEnterDistance);
        float nearExit = shadowNearDistance +
            (NearExitDistance - DefaultNearDistance);
        float nearEnterSquared = nearEnter * nearEnter;
        float nearExitSquared = nearExit * nearExit;
        float farEnter = FarEnterDistanceFor(farDistance);
        float farExit = FarExitDistanceFor(farDistance);
        float farEnterSquared = farEnter * farEnter;
        float farExitSquared = farExit * farExit;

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
