using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

/// <summary>
/// Pure distance-window math for streaming scenery. Placements are grouped
/// into fixed-size chunks along the route distance scale; only chunks inside
/// the load window around the train are imported and built, and chunks that
/// fall outside the wider evict window are destroyed again.
/// </summary>
public static class BveSceneryChunkPlanner
{
    public const double ChunkSizeMeters = 250.0;
    public const double AheadMarginMeters = 750.0;
    public const double MaxSpeedLookaheadMeters = 1500.0;
    public const double SpeedLookaheadSeconds = 20.0;
    public const double EvictHysteresisMeters = 500.0;

    public static int ChunkIndexFor(double trackPosition)
    {
        if (double.IsNaN(trackPosition) || double.IsInfinity(trackPosition))
            return 0;
        return (int)Math.Floor(trackPosition / ChunkSizeMeters);
    }

    public static double ChunkStart(int chunkIndex)
    {
        return chunkIndex * ChunkSizeMeters;
    }

    public static double ChunkEnd(int chunkIndex)
    {
        return (chunkIndex + 1) * ChunkSizeMeters;
    }

    /// <summary>
    /// Load window around the train. Ahead covers the configured draw
    /// distance plus a fixed margin and a speed-based lookahead so scenery
    /// is ready before it becomes visible. Behind covers the full draw
    /// distance: the old half-draw tail (about 750 m at the default
    /// 1499 m draw distance, 1250 m even with evict hysteresis) left
    /// scenery that was still inside the draw distance unloaded behind
    /// the train, so looking back showed track pieces ending or
    /// missing in the wrong place. The extra retained chunks were
    /// already loaded as the train passed them; queueing stays
    /// nearest-first with an ahead bias, so the cost is memory for
    /// the retained tail, not extra import work ahead.
    /// </summary>
    public static void ComputeLoadWindow(
        double center, double drawDistanceMeters, double speedMps,
        int direction, out double min, out double max)
    {
        double draw = drawDistanceMeters;
        if (double.IsNaN(draw) || double.IsInfinity(draw) || draw < 90.0)
            draw = 90.0;
        double speed = Math.Abs(speedMps);
        if (double.IsNaN(speed) || double.IsInfinity(speed)) speed = 0.0;
        double ahead = draw + AheadMarginMeters +
            Math.Min(MaxSpeedLookaheadMeters, speed * SpeedLookaheadSeconds);
        double behind = Math.Max(500.0, draw);
        if (direction < 0)
        {
            double swap = ahead;
            ahead = behind;
            behind = swap;
        }
        min = center - behind;
        max = center + ahead;
    }

    public static void ComputeEvictWindow(
        double center, double drawDistanceMeters, double speedMps,
        int direction, out double min, out double max)
    {
        ComputeLoadWindow(center, drawDistanceMeters, speedMps, direction,
            out min, out max);
        min -= EvictHysteresisMeters;
        max += EvictHysteresisMeters;
    }
}

/// <summary>
/// Streams Structure/FreeObj scenery in distance chunks instead of importing
/// the whole route before driving can start. The previous behaviour loaded
/// every declaration and built every placement up front (hundreds of
/// thousands of instances on the Hankyu route), which took tens of minutes
/// on a phone. Now only the window around the train exists in the scene:
/// templates are imported on demand, shared through a reference-counted
/// cache, and released when no loaded chunk uses them any more. Work is
/// stepped with a per-frame time budget so driving stays smooth.
/// </summary>
public sealed class BveSceneryStreamingController : MonoBehaviour
{
    private const double InitialLoadBudgetMs = 14.0;
    private const double DrivingBudgetMs = 4.0;
    private const double DrivingCatchUpBudgetMs = 8.0;
    private const int MaxStepsPerTick = 4000;
    private const int MaxStoredDiagnostics = 300;
    private const float ScheduleIntervalSeconds = 0.25f;

    private sealed class TemplateGroup
    {
        // Owns the textures/meshes/materials created by one batch import.
        // Several templates can share them, so they are destroyed only when
        // the last template from the batch is released.
        public BveStructureModelLoadResult Resources;
        public int RefCount;
    }

    private sealed class TemplateEntry
    {
        public List<GameObject> Templates;
        public TemplateGroup Group;
        public int RefCount;
        public bool Pinned;
    }

    private sealed class Chunk
    {
        public int Index;
        public readonly List<BveStructurePlacement> Placements =
            new List<BveStructurePlacement>();
        public readonly List<int> TemplateIndices = new List<int>();
        public GameObject Root;
        public List<Mesh> GeneratedMeshes;
        public int InstanceCount;
        public bool Loaded;
        public bool Queued;
        public bool Reserved;
        public int MissingTemplateCount;
        public int RebuildAttempts;
    }

    private string streamName = "Structure";
    private IBveScenarioTree scenarioTree;
    private HashSet<string> assetPaths;
    private BveStructureLoadCatalog catalog;
    private Dictionary<string, int> trackKeyToRailIndex;
    private List<BveTrackRailGeometry> railGeometries;
    private GameObject streamRoot;
    private GameObject templateRoot;
    private BveDistanceLodController lodManager;

    private readonly Dictionary<int, Chunk> chunks =
        new Dictionary<int, Chunk>();
    private readonly Dictionary<int, TemplateEntry> templateCache =
        new Dictionary<int, TemplateEntry>();
    private readonly Dictionary<int, int> templateReservations =
        new Dictionary<int, int>();
    private readonly HashSet<int> failedTemplates = new HashSet<int>();
    private readonly Dictionary<int, int> failedTemplateAttempts =
        new Dictionary<int, int>();
    private const int MaxTemplateImportAttempts = 3;
    private readonly HashSet<int> pinnedIndices = new HashSet<int>();
    private readonly List<int> workQueue = new List<int>();
    private readonly Dictionary<GameObject, MeshFilter[]> templateFilters =
        new Dictionary<GameObject, MeshFilter[]>();
    private readonly Dictionary<GameObject, Renderer[]> templateRenderers =
        new Dictionary<GameObject, Renderer[]>();

    private IEnumerator currentWork;
    private Chunk currentChunk;
    private Func<double> positionProvider;
    private Func<double> speedProvider;
    private Func<int> directionProvider;
    private double lastPosition;
    private double lastSpeedMps;
    private int lastDirection = 1;
    private float scheduleElapsed;
    private bool initialized;
    private bool shutDown;
    private int minChunkIndex;
    private int maxChunkIndex;

    public readonly List<string> Diagnostics = new List<string>();
    public int SuppressedDiagnosticCount { get; private set; }
    public int TotalChunkCount { get { return chunks.Count; } }
    public int TotalPlacementCount { get; private set; }
    public int LoadedChunkCount { get; private set; }
    public int LoadedInstanceCount { get; private set; }
    public int LoadedTemplateCount { get { return templateCache.Count; } }
    public int FailedTemplateCount { get { return failedTemplates.Count; } }
    public int QueuedChunkCount
    {
        get { return workQueue.Count + (currentChunk != null ? 1 : 0); }
    }
    /// <summary>Contiguous loaded distance ahead of the train, in metres.</summary>
    public double LoadedAheadMeters { get; private set; }
    public bool IsInitialized { get { return initialized; } }

    public void Initialize(
        string name,
        IBveScenarioTree tree,
        HashSet<string> indexedAssetPaths,
        BveStructureLoadCatalog expandedCatalog,
        IList<BveStructurePlacement> placements,
        Dictionary<string, int> trackKeys,
        List<BveTrackRailGeometry> geometries,
        Transform parent)
    {
        streamName = string.IsNullOrEmpty(name) ? "Structure" : name;
        scenarioTree = tree;
        assetPaths = indexedAssetPaths;
        catalog = expandedCatalog;
        trackKeyToRailIndex = trackKeys;
        railGeometries = geometries;

        streamRoot = new GameObject("BVE " + streamName + " Streaming");
        if (parent != null)
            streamRoot.transform.SetParent(parent, false);
        templateRoot = new GameObject("BVE " + streamName + " Templates");
        templateRoot.transform.SetParent(streamRoot.transform, false);
        templateRoot.SetActive(false);
        lodManager = streamRoot.AddComponent<BveDistanceLodController>();

        if (placements != null)
        {
            for (int i = 0; i < placements.Count; i++)
            {
                BveStructurePlacement placement = placements[i];
                if (placement == null ||
                    double.IsNaN(placement.TrackPosition) ||
                    double.IsInfinity(placement.TrackPosition))
                    continue;
                int chunkIndex =
                    BveSceneryChunkPlanner.ChunkIndexFor(placement.TrackPosition);
                Chunk chunk;
                if (!chunks.TryGetValue(chunkIndex, out chunk))
                {
                    chunk = new Chunk { Index = chunkIndex };
                    chunks.Add(chunkIndex, chunk);
                }
                chunk.Placements.Add(placement);
                TotalPlacementCount++;
            }
        }

        // Resolve each chunk's template set once. Placement keys go through
        // the expanded structure-list map; unresolved keys are left for the
        // builder to diagnose when the chunk is built.
        foreach (KeyValuePair<int, Chunk> pair in chunks)
        {
            var seen = new HashSet<int>();
            Chunk chunk = pair.Value;
            for (int i = 0; i < chunk.Placements.Count; i++)
            {
                BveStructurePlacement placement = chunk.Placements[i];
                int index = placement.StructureIndex;
                if (!string.IsNullOrEmpty(placement.StructureKey))
                {
                    int resolved;
                    if (catalog == null ||
                        !catalog.KeyToIndex.TryGetValue(
                            placement.StructureKey, out resolved))
                        continue;
                    index = resolved;
                }
                if (seen.Add(index))
                    chunk.TemplateIndices.Add(index);
            }
        }

        bool firstChunk = true;
        foreach (KeyValuePair<int, Chunk> pair in chunks)
        {
            if (firstChunk)
            {
                minChunkIndex = pair.Key;
                maxChunkIndex = pair.Key;
                firstChunk = false;
            }
            else
            {
                if (pair.Key < minChunkIndex) minChunkIndex = pair.Key;
                if (pair.Key > maxChunkIndex) maxChunkIndex = pair.Key;
            }
        }

        initialized = true;
    }

    /// <summary>
    /// Imports templates that must exist regardless of distance (signal
    /// heads, background models) and pins them for the whole session.
    /// </summary>
    public IEnumerator LoadPinnedTemplates(
        ICollection<string> structureKeys,
        Action<bool> completed)
    {
        if (completed == null) completed = delegate { };
        var indices = new List<int>();
        if (structureKeys != null && catalog != null)
        {
            foreach (string key in structureKeys)
            {
                if (string.IsNullOrWhiteSpace(key)) continue;
                int index;
                if (catalog.KeyToIndex.TryGetValue(key.Trim(), out index) &&
                    pinnedIndices.Add(index))
                    indices.Add(index);
            }
        }
        if (indices.Count == 0)
        {
            completed(true);
            yield break;
        }
        IEnumerator work = LoadTemplates(indices);
        while (true)
        {
            bool advanced = StepWork(work, InitialLoadBudgetMs);
            if (!advanced) break;
            yield return null;
        }
        for (int i = 0; i < indices.Count; i++)
        {
            TemplateEntry entry;
            if (templateCache.TryGetValue(indices[i], out entry))
                entry.Pinned = true;
        }
        completed(true);
    }

    /// <summary>
    /// Loads only the chunks around the start position so driving can begin
    /// in seconds; the rest streams in while driving.
    /// </summary>
    public IEnumerator LoadInitialWindow(
        double centerPosition,
        Action<int, int> progress,
        Action<bool> completed)
    {
        if (progress == null) progress = delegate { };
        if (completed == null) completed = delegate { };
        lastPosition = centerPosition;
        lastSpeedMps = 0.0;
        lastDirection = 1;
        ScheduleWindow(centerPosition, 0.0, 1);
        int total = QueuedChunkCount;
        int done = 0;
        while (workQueue.Count > 0 || currentWork != null)
        {
            int before = LoadedChunkCount;
            StepQueuedWork(InitialLoadBudgetMs);
            if (LoadedChunkCount != before)
                done += LoadedChunkCount - before;
            progress(Math.Min(done, total), Math.Max(1, total));
            if (workQueue.Count == 0 && currentWork == null) break;
            yield return null;
        }
        UpdateLoadedAhead(centerPosition, 1);
        progress(total, Math.Max(1, total));
        completed(true);
    }

    public void SetTrainProvider(
        Func<double> position, Func<double> speedMps, Func<int> direction)
    {
        positionProvider = position;
        speedProvider = speedMps;
        directionProvider = direction;
    }

    private void Update()
    {
        if (!initialized || shutDown || positionProvider == null) return;
        double position = positionProvider();
        double speed = speedProvider != null ? speedProvider() : 0.0;
        int direction = directionProvider != null ? directionProvider() : 1;
        double budget = LoadedAheadMeters <
            BveDistanceLodController.DrawDistanceMeters
            ? DrivingCatchUpBudgetMs : DrivingBudgetMs;
        Tick(position, speed, direction, budget);
    }

    /// <summary>
    /// One streaming step: reschedule/evict on a throttle, then spend up to
    /// the frame budget importing/building queued chunks. Public so the
    /// validation suite can drive it without a Unity frame loop.
    /// </summary>
    public void Tick(
        double position, double speedMps, int direction, double budgetMs)
    {
        if (!initialized || shutDown) return;
        if (double.IsNaN(position) || double.IsInfinity(position)) return;
        lastPosition = position;
        lastSpeedMps = speedMps;
        lastDirection = direction < 0 ? -1 : 1;

        scheduleElapsed += Time.unscaledDeltaTime;
        if (scheduleElapsed >= ScheduleIntervalSeconds ||
            (workQueue.Count == 0 && currentWork == null))
        {
            scheduleElapsed = 0f;
            ScheduleWindow(position, speedMps, lastDirection);
            EvictOutsideWindow(position, speedMps, lastDirection);
        }
        StepQueuedWork(budgetMs);
        UpdateLoadedAhead(position, lastDirection);
    }

    /// <summary>
    /// Snapshot of currently loaded templates in the shape the signal and
    /// background builders already consume. Ownership stays with this
    /// controller; callers must not destroy the snapshot's resources.
    /// </summary>
    public BveStructureModelLoadResult CreateTemplateSnapshot()
    {
        var snapshot = new BveStructureModelLoadResult();
        if (catalog != null)
        {
            foreach (KeyValuePair<string, int> pair in catalog.KeyToIndex)
                snapshot.StructureKeyToIndex[pair.Key] = pair.Value;
        }
        foreach (KeyValuePair<int, TemplateEntry> pair in templateCache)
        {
            snapshot.Templates[pair.Key] = pair.Value.Templates;
            snapshot.Models[pair.Key] = pair.Value.Templates;
        }
        // Root stays null: the controller owns the scene objects.
        snapshot.Root = null;
        snapshot.TotalPlacementCommandCount = TotalPlacementCount;
        snapshot.CreatedMeshInstanceCount = LoadedInstanceCount;
        snapshot.IsValid = templateCache.Count > 0;
        return snapshot;
    }

    /// <summary>Roots of currently loaded chunks (diagnostics/tests).</summary>
    public List<GameObject> GetLoadedChunkRoots()
    {
        var roots = new List<GameObject>();
        foreach (KeyValuePair<int, Chunk> pair in chunks)
            if (pair.Value.Loaded && pair.Value.Root != null)
                roots.Add(pair.Value.Root);
        return roots;
    }

    /// <summary>Load-window reach ahead of the train that the planner
    /// is currently aiming for (draw distance + margin + speed
    /// lookahead), so the diagnostic can show reached vs target.</summary>
    public double LoadWindowAheadTargetMeters
    {
        get
        {
            double min, max;
            BveSceneryChunkPlanner.ComputeLoadWindow(
                lastPosition,
                BveDistanceLodController.DrawDistanceMeters,
                lastSpeedMps, lastDirection, out min, out max);
            double ahead = lastDirection < 0
                ? lastPosition - min : max - lastPosition;
            return ahead > 0.0 ? ahead : 0.0;
        }
    }

    public string BuildStatusSummary()
    {
        return streamName + " ストリーミング: チャンク " + LoadedChunkCount +
            "/" + TotalChunkCount + " 読込済, 配置 " + LoadedInstanceCount +
            "/" + TotalPlacementCount +
            ", 描画距離 " +
            BveDistanceLodController.DrawDistanceMeters.ToString("0") +
            "m, 先読み到達 +" +
            LoadedAheadMeters.ToString("0") + "m/目標+" +
            LoadWindowAheadTargetMeters.ToString("0") + "m" +
            (QueuedChunkCount > 0
                ? " (読込中 " + QueuedChunkCount + " チャンク)" : string.Empty) +
            "\n読込: テンプレ成功 " + LoadedTemplateCount +
            " 失敗 " + FailedTemplateCount +
            (FailedTemplateCount > 0
                ? " (例 " + FirstFailedTemplateKey() + " 再試行中)" : "");
    }

    private string FirstFailedTemplateKey()
    {
        if (catalog != null)
            foreach (KeyValuePair<string, int> pair in catalog.KeyToIndex)
                if (failedTemplates.Contains(pair.Value))
                    return pair.Key;
        return "?";
    }

    public void Shutdown()
    {
        if (shutDown) return;
        shutDown = true;
        if (currentWork != null)
        {
            IDisposable disposable = currentWork as IDisposable;
            if (disposable != null) disposable.Dispose();
            currentWork = null;
            currentChunk = null;
        }
        workQueue.Clear();
        foreach (KeyValuePair<int, Chunk> pair in chunks)
        {
            Chunk chunk = pair.Value;
            if (chunk.Root != null)
                UnityEngine.Object.Destroy(chunk.Root);
            DestroyGeneratedMeshes(chunk);
            chunk.Root = null;
            chunk.Loaded = false;
        }
        LoadedChunkCount = 0;
        LoadedInstanceCount = 0;

        var groups = new HashSet<TemplateGroup>();
        foreach (KeyValuePair<int, TemplateEntry> pair in templateCache)
        {
            if (pair.Value.Group != null)
                groups.Add(pair.Value.Group);
        }
        templateCache.Clear();
        templateReservations.Clear();
        templateFilters.Clear();
        templateRenderers.Clear();
        foreach (TemplateGroup group in groups)
            BveStructureModelLoader.DestroyOwnedResources(group.Resources);
        if (streamRoot != null)
            UnityEngine.Object.Destroy(streamRoot);
        streamRoot = null;
        templateRoot = null;
        lodManager = null;
        initialized = false;
    }

    private void OnDestroy()
    {
        Shutdown();
    }

    private void ScheduleWindow(double center, double speedMps, int direction)
    {
        double min, max;
        BveSceneryChunkPlanner.ComputeLoadWindow(
            center, BveDistanceLodController.DrawDistanceMeters,
            speedMps, direction, out min, out max);
        int firstChunk = BveSceneryChunkPlanner.ChunkIndexFor(min);
        int lastChunk = BveSceneryChunkPlanner.ChunkIndexFor(max);

        // Queue nearest-first, with a bias ahead of the train so the
        // visible direction fills in before the tail behind.
        var candidates = new List<Chunk>();
        for (int index = firstChunk; index <= lastChunk; index++)
        {
            Chunk chunk;
            if (!chunks.TryGetValue(index, out chunk)) continue;
            if (chunk.Queued || chunk == currentChunk)
                continue;
            if (chunk.Loaded)
            {
                // A chunk built while a template import had failed is
                // rebuilt (bounded) so a transient SAF/parse failure does
                // not leave walls/ceilings missing for the whole session.
                if (chunk.MissingTemplateCount <= 0 ||
                    chunk.RebuildAttempts >= MaxTemplateImportAttempts)
                    continue;
                EvictChunk(chunk);
            }
            candidates.Add(chunk);
        }
        double aheadBias = direction < 0 ? -250.0 : 250.0;
        candidates.Sort(delegate(Chunk a, Chunk b)
        {
            double da = Math.Abs(
                BveSceneryChunkPlanner.ChunkStart(a.Index) + 125.0 -
                (center + aheadBias));
            double db = Math.Abs(
                BveSceneryChunkPlanner.ChunkStart(b.Index) + 125.0 -
                (center + aheadBias));
            return da.CompareTo(db);
        });
        for (int i = 0; i < candidates.Count; i++)
        {
            Chunk chunk = candidates[i];
            chunk.Queued = true;
            ReserveChunkTemplates(chunk);
            workQueue.Add(chunk.Index);
        }
    }

    private void EvictOutsideWindow(
        double center, double speedMps, int direction)
    {
        double min, max;
        BveSceneryChunkPlanner.ComputeEvictWindow(
            center, BveDistanceLodController.DrawDistanceMeters,
            speedMps, direction, out min, out max);

        for (int i = workQueue.Count - 1; i >= 0; i--)
        {
            Chunk chunk;
            if (!chunks.TryGetValue(workQueue[i], out chunk)) continue;
            if (ChunkOutside(chunk, min, max))
            {
                workQueue.RemoveAt(i);
                chunk.Queued = false;
                ReleaseChunkTemplates(chunk);
            }
        }

        var evict = new List<Chunk>();
        foreach (KeyValuePair<int, Chunk> pair in chunks)
        {
            Chunk chunk = pair.Value;
            if (chunk.Loaded && ChunkOutside(chunk, min, max))
                evict.Add(chunk);
        }
        for (int i = 0; i < evict.Count; i++)
            EvictChunk(evict[i]);
    }

    private static bool ChunkOutside(Chunk chunk, double min, double max)
    {
        return BveSceneryChunkPlanner.ChunkEnd(chunk.Index) < min ||
            BveSceneryChunkPlanner.ChunkStart(chunk.Index) > max;
    }

    private void EvictChunk(Chunk chunk)
    {
        if (chunk.Root != null)
            UnityEngine.Object.Destroy(chunk.Root);
        chunk.Root = null;
        DestroyGeneratedMeshes(chunk);
        LoadedInstanceCount -= chunk.InstanceCount;
        chunk.InstanceCount = 0;
        if (chunk.Loaded)
            LoadedChunkCount--;
        chunk.Loaded = false;
        ReleaseChunkTemplates(chunk);
    }

    private static void DestroyGeneratedMeshes(Chunk chunk)
    {
        if (chunk.GeneratedMeshes == null) return;
        for (int i = 0; i < chunk.GeneratedMeshes.Count; i++)
            if (chunk.GeneratedMeshes[i] != null)
                UnityEngine.Object.Destroy(chunk.GeneratedMeshes[i]);
        chunk.GeneratedMeshes = null;
    }

    private void ReserveChunkTemplates(Chunk chunk)
    {
        if (chunk.Reserved) return;
        chunk.Reserved = true;
        for (int i = 0; i < chunk.TemplateIndices.Count; i++)
        {
            int index = chunk.TemplateIndices[i];
            int count;
            templateReservations.TryGetValue(index, out count);
            templateReservations[index] = count + 1;
            TemplateEntry entry;
            if (templateCache.TryGetValue(index, out entry))
                entry.RefCount++;
        }
    }

    private void ReleaseChunkTemplates(Chunk chunk)
    {
        if (!chunk.Reserved) return;
        chunk.Reserved = false;
        for (int i = 0; i < chunk.TemplateIndices.Count; i++)
        {
            int index = chunk.TemplateIndices[i];
            int count;
            if (templateReservations.TryGetValue(index, out count))
            {
                if (count <= 1) templateReservations.Remove(index);
                else templateReservations[index] = count - 1;
            }
            TemplateEntry entry;
            if (templateCache.TryGetValue(index, out entry))
            {
                entry.RefCount--;
                TryUnloadTemplate(index, entry);
            }
        }
    }

    private void TryUnloadTemplate(int index, TemplateEntry entry)
    {
        if (entry.RefCount > 0 || entry.Pinned ||
            pinnedIndices.Contains(index))
            return;
        templateCache.Remove(index);
        if (entry.Templates != null)
        {
            for (int i = 0; i < entry.Templates.Count; i++)
            {
                GameObject template = entry.Templates[i];
                if (template == null) continue;
                templateFilters.Remove(template);
                templateRenderers.Remove(template);
                UnityEngine.Object.Destroy(template);
            }
        }
        if (entry.Group != null)
        {
            entry.Group.RefCount--;
            if (entry.Group.RefCount <= 0)
                BveStructureModelLoader.DestroyOwnedResources(
                    entry.Group.Resources);
        }
    }

    private void StepQueuedWork(double budgetMs)
    {
        var stopwatch = Stopwatch.StartNew();
        int steps = 0;
        while (steps < MaxStepsPerTick)
        {
            if (currentWork == null)
            {
                if (workQueue.Count == 0) break;
                int chunkIndex = workQueue[0];
                workQueue.RemoveAt(0);
                Chunk chunk;
                if (!chunks.TryGetValue(chunkIndex, out chunk))
                    continue;
                chunk.Queued = false;
                if (chunk.Loaded) continue;
                currentChunk = chunk;
                currentWork = LoadChunk(chunk);
            }

            bool advanced;
            try
            {
                advanced = currentWork.MoveNext();
            }
            catch (Exception ex)
            {
                AddDiagnostic(streamName + " チャンク読込に失敗しました: " +
                    ex.Message);
                advanced = false;
            }
            steps++;
            if (!advanced)
            {
                IDisposable disposable = currentWork as IDisposable;
                if (disposable != null) disposable.Dispose();
                currentWork = null;
                currentChunk = null;
            }
            if (stopwatch.Elapsed.TotalMilliseconds >= budgetMs)
                break;
        }
    }

    // Steps an enumerator until it completes or the budget is spent.
    // Returns false when the enumerator has finished.
    private bool StepWork(IEnumerator work, double budgetMs)
    {
        var stopwatch = Stopwatch.StartNew();
        int steps = 0;
        while (steps < MaxStepsPerTick)
        {
            bool advanced;
            try
            {
                advanced = work.MoveNext();
            }
            catch (Exception ex)
            {
                AddDiagnostic(streamName + " 読込に失敗しました: " + ex.Message);
                return false;
            }
            steps++;
            if (!advanced) return false;
            if (stopwatch.Elapsed.TotalMilliseconds >= budgetMs)
                return true;
        }
        return true;
    }

    private IEnumerator LoadChunk(Chunk chunk)
    {
        // Import only the templates this chunk needs that are not cached yet.
        var missing = new List<int>();
        for (int i = 0; i < chunk.TemplateIndices.Count; i++)
        {
            int index = chunk.TemplateIndices[i];
            int attempts;
            failedTemplateAttempts.TryGetValue(index, out attempts);
            if (!templateCache.ContainsKey(index) &&
                attempts < MaxTemplateImportAttempts &&
                catalog != null && catalog.Declarations.ContainsKey(index))
                missing.Add(index);
        }
        if (missing.Count > 0)
        {
            IEnumerator import = LoadTemplates(missing);
            while (import.MoveNext())
                yield return null;
        }

        var source = new BveStructureModelLoadResult { IsValid = true };
        if (catalog != null)
        {
            foreach (KeyValuePair<string, int> pair in catalog.KeyToIndex)
                source.StructureKeyToIndex[pair.Key] = pair.Value;
        }
        for (int i = 0; i < chunk.TemplateIndices.Count; i++)
        {
            int index = chunk.TemplateIndices[i];
            TemplateEntry entry;
            if (templateCache.TryGetValue(index, out entry))
                source.Models[index] = entry.Templates;
        }

        BveStructureModelLoadResult built = null;
        IEnumerator build =
            BveStructurePlacementSceneBuilder.BuildChunkIncrementally(
                source, chunk.Placements, trackKeyToRailIndex,
                railGeometries, lodManager,
                templateFilters, templateRenderers,
                delegate(int done, int total) { },
                delegate(BveStructureModelLoadResult value) { built = value; });
        while (build.MoveNext())
            yield return null;

        if (built != null)
        {
            AddDiagnostics(built.Diagnostics);
            chunk.Root = built.Root;
            if (chunk.Root != null)
            {
                chunk.Root.name = "BVE " + streamName + " Chunk " +
                    chunk.Index + " (" +
                    BveSceneryChunkPlanner.ChunkStart(chunk.Index).ToString("0") +
                    "m)";
                chunk.Root.transform.SetParent(streamRoot.transform, false);
                BveShadowRuntime.ConfigureHierarchy(chunk.Root);
            }
            chunk.GeneratedMeshes = built.Meshes;
            chunk.InstanceCount = built.CreatedMeshInstanceCount;
        }
        chunk.MissingTemplateCount = 0;
        for (int i = 0; i < chunk.TemplateIndices.Count; i++)
            if (!templateCache.ContainsKey(chunk.TemplateIndices[i]) &&
                catalog != null &&
                catalog.Declarations.ContainsKey(chunk.TemplateIndices[i]))
                chunk.MissingTemplateCount++;
        if (chunk.MissingTemplateCount > 0)
            chunk.RebuildAttempts++;
        chunk.Loaded = true;
        LoadedChunkCount++;
        LoadedInstanceCount += chunk.InstanceCount;
    }

    private IEnumerator LoadTemplates(List<int> indices)
    {
        var subset = new BveStructureLoadCatalog();
        for (int i = 0; i < indices.Count; i++)
        {
            BveStructureLoadDeclaration declaration;
            if (catalog != null &&
                catalog.Declarations.TryGetValue(indices[i], out declaration))
                subset.Declarations[indices[i]] = declaration;
        }
        if (subset.Declarations.Count == 0)
            yield break;

        BveStructureModelLoadResult loaded = null;
        IEnumerator import = BveStructureModelLoader.LoadIncrementally(
            subset, scenarioTree, assetPaths,
            delegate(int done, int total) { },
            delegate(BveStructureModelLoadResult value) { loaded = value; });
        while (import.MoveNext())
            yield return null;

        if (loaded == null)
        {
            for (int i = 0; i < indices.Count; i++)
            {
                failedTemplates.Add(indices[i]);
                int attempts;
                failedTemplateAttempts.TryGetValue(indices[i], out attempts);
                failedTemplateAttempts[indices[i]] = attempts + 1;
            }
            yield break;
        }
        AddDiagnostics(loaded.Diagnostics);

        var group = new TemplateGroup { Resources = loaded };
        int groupUsers = 0;
        foreach (KeyValuePair<int, List<GameObject>> pair in loaded.Models)
        {
            if (pair.Value == null || pair.Value.Count == 0) continue;
            if (templateCache.ContainsKey(pair.Key))
            {
                // Another chunk imported it first; drop the duplicate copy.
                for (int i = 0; i < pair.Value.Count; i++)
                    if (pair.Value[i] != null)
                        UnityEngine.Object.Destroy(pair.Value[i]);
                continue;
            }
            for (int i = 0; i < pair.Value.Count; i++)
            {
                GameObject template = pair.Value[i];
                if (template == null) continue;
                template.transform.SetParent(templateRoot.transform, false);
                template.SetActive(false);
            }
            int reservations;
            templateReservations.TryGetValue(pair.Key, out reservations);
            templateCache[pair.Key] = new TemplateEntry
            {
                Templates = pair.Value,
                Group = group,
                RefCount = reservations,
                Pinned = pinnedIndices.Contains(pair.Key)
            };
            groupUsers++;
        }
        group.RefCount = groupUsers;
        if (groupUsers == 0)
            BveStructureModelLoader.DestroyOwnedResources(loaded);
        if (loaded.Root != null)
            UnityEngine.Object.Destroy(loaded.Root);
        loaded.Root = null;

        for (int i = 0; i < indices.Count; i++)
        {
            if (!templateCache.ContainsKey(indices[i]))
            {
                failedTemplates.Add(indices[i]);
                int attempts;
                failedTemplateAttempts.TryGetValue(indices[i], out attempts);
                failedTemplateAttempts[indices[i]] = attempts + 1;
            }
            else
            {
                failedTemplates.Remove(indices[i]);
                failedTemplateAttempts.Remove(indices[i]);
            }
        }
    }

    private void UpdateLoadedAhead(double position, int direction)
    {
        if (chunks.Count == 0)
        {
            LoadedAheadMeters = 0.0;
            return;
        }
        int startChunk = BveSceneryChunkPlanner.ChunkIndexFor(position);
        double ahead = 0.0;
        // Chunks with no placements count as covered: there is nothing to
        // wait for in them. The scan stops at the last chunk that contains
        // placements, so the value is the covered distance to the route end
        // rather than an unbounded number.
        for (int step = 0; step < 10000; step++)
        {
            int index = startChunk + step * direction;
            if (direction > 0 && index > maxChunkIndex)
            {
                ahead = Math.Max(ahead,
                    BveSceneryChunkPlanner.ChunkEnd(maxChunkIndex) - position);
                break;
            }
            if (direction < 0 && index < minChunkIndex)
            {
                ahead = Math.Max(ahead,
                    position - BveSceneryChunkPlanner.ChunkStart(minChunkIndex));
                break;
            }
            Chunk chunk;
            if (chunks.TryGetValue(index, out chunk) && !chunk.Loaded)
                break;
            ahead = direction > 0
                ? BveSceneryChunkPlanner.ChunkEnd(index) - position
                : position - BveSceneryChunkPlanner.ChunkStart(index);
        }
        LoadedAheadMeters = Math.Max(0.0, ahead);
    }

    private void AddDiagnostics(List<string> messages)
    {
        if (messages == null) return;
        for (int i = 0; i < messages.Count; i++)
            AddDiagnostic(messages[i]);
    }

    private void AddDiagnostic(string message)
    {
        if (string.IsNullOrEmpty(message)) return;
        if (Diagnostics.Count < MaxStoredDiagnostics)
            Diagnostics.Add(message);
        else
            SuppressedDiagnosticCount++;
    }
}
