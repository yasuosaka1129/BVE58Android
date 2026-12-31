using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Procedural scenery for the Tokaido Line game: chunked track, stations,
// buildings, rivers, catenary, signals, Miyara yard, Torikai freight
// terminal, other trains and cars. All coordinates are design metres
// (real metres); the GameObject this component sits on is scaled by
// TokaidoRoute.WorldScale (1/4) so the whole world uses one uniform
// scale. Chunks are built on demand around the player and deactivated
// when far, which keeps draw calls and memory bounded on a phone.
//
// Clearance rules (vehicle/structure gauge, design metres): island
// platform edges 1.65 m from track centres (train half width 1.47 m);
// signals, catenary portals and sound barriers outside the outer
// tracks; trees between barrier and road; roads centred 27/31 m from
// the centreline; building facades at least 45 m from the centreline;
// footbridge stairs outside the barriers; crossovers beyond platform
// ends; yard sheds clear of the arrival track; container stacks and
// forklifts on platforms, never on tracks. Constants live in
// TokaidoRoute and are checked by the local validation test.
public sealed class TokaidoWorld : MonoBehaviour
{
    private readonly Dictionary<int, GameObject> chunks =
        new Dictionary<int, GameObject>();
    private readonly Queue<int> buildQueue = new Queue<int>();
    private readonly HashSet<int> queued = new HashSet<int>();
    private Transform chunkRoot;
    private float viewDistance = 4600f;
    public int ActiveChunks { get; private set; }
    public int BuiltChunks { get { return chunks.Count; } }

    // v1.7 structure-pack scenery: each chunk bakes pack buildings /
    // road furniture into one mesh per atlas; beyond the pack LOD
    // distance the pack mesh hides and the near-prism fallback shows.
    private sealed class ChunkInfo
    {
        public GameObject[] PackRoots;
        public GameObject[] FallbackRoots;
        public int PackCount;
        public int TotalBuildings;
        public int PackTriangles;
        public int OverlapSkipped;
        public int TallBuildings;
    }

    // Builders for the chunk currently being generated (v1.8):
    // packAll holds every pack-image building that is always
    // visible; helpers deep in station/yard/landmark code use it
    // without threading parameters through every signature.
    private TokaidoTrainModel.StructureBatchBuilder chunkPackAll;
    private TokaidoBuildingData.PackStats chunkPackStats;

    // Rectangular building wearing a structure-pack facade image.
    private void PackBox(string name, Vector3 baseCentre, float width,
        float depth, float height, float yaw, Color tint,
        int roofStyle = 0, bool setback = false, bool groundBand = false)
    {
        if (chunkPackAll == null) return;
        int tris = chunkPackAll.AddBoxBuilding(name, baseCentre,
            width, depth, height, yaw,
            new Color(tint.r, tint.g, tint.b, 0f),
            roofStyle, setback, groundBand);
        if (chunkPackStats != null && tris > 0)
        {
            chunkPackStats.PackTriangles += tris;
            chunkPackStats.PrismCount++;
            chunkPackStats.TotalCount++;
            if (height > 30f) chunkPackStats.TallCount++;
            chunkPackStats.MaxHeight = Math.Max(
                chunkPackStats.MaxHeight, height);
        }
    }
    private readonly Dictionary<int, ChunkInfo> chunkInfo =
        new Dictionary<int, ChunkInfo>();
    private int quality = 2; // 0 low, 1 medium, 2 high
    public string PackDiagnostic { get; private set; }
    private readonly HashSet<string> stabledBuilt =
        new HashSet<string>();

    private float PackRange
    {
        get
        {
            if (quality <= 0) return 0f;
            if (quality == 1) return TokaidoRoute.IsLoop ? 50f : 60f;
            return TokaidoRoute.IsLoop ? 80f : 100f;
        }
    }

    private float PackLodDistance
    {
        get { return quality >= 2 ? 2600f : quality == 1 ? 1900f : 1300f; }
    }

    // Quality change rebuilds chunks so the pack layer range follows.
    public void SetQuality(int q)
    {
        if (q == quality) return;
        quality = q;
        foreach (KeyValuePair<int, GameObject> pair in chunks)
            if (pair.Value != null) Destroy(pair.Value);
        chunks.Clear();
        chunkInfo.Clear();
        buildQueue.Clear();
        queued.Clear();
    }

    public sealed class SignalPost
    {
        public float S;
        public int Direction; // +1 toward Kobe, -1 toward Kyoto
        public MeshRenderer Lamp;
    }
    public readonly List<SignalPost> Signals = new List<SignalPost>();
    private Material sigRed, sigYellow, sigGreen, sigOff;

    private sealed class OtherTrain
    {
        public List<Transform> Cars;
        public float S;
        public float SpeedKmh;
        public float Lateral;
        public int TrackIndex = -1;
        public int Direction;
        public bool Freight;
    }
    private readonly List<OtherTrain> otherTrains = new List<OtherTrain>();

    private sealed class RoadCar
    {
        public Transform Root;
        public float S;
        public float SpeedKmh;
        public float Lateral;
        public int Direction;
        public float MinS;
        public float MaxS;
        public float YawOffset; // pack sedan front direction (v1.7)
    }
    private readonly List<RoadCar> roadCars = new List<RoadCar>();

    private static Color C(float r, float g, float b)
    {
        return TokaidoRoute.C(r, g, b);
    }

    public void Initialize(float viewDist)
    {
        viewDistance = viewDist;
        chunkRoot = new GameObject("TokaidoChunks").transform;
        chunkRoot.SetParent(transform, false);
        sigRed = TokaidoMaterials.SignalMaterial(C(1f, 0.12f, 0.08f));
        sigYellow = TokaidoMaterials.SignalMaterial(C(1f, 0.72f, 0.1f));
        sigGreen = TokaidoMaterials.SignalMaterial(C(0.15f, 0.95f, 0.35f));
        sigOff = TokaidoMaterials.SignalMaterial(C(0.08f, 0.08f, 0.09f));
        BuildSignals();
        SpawnOtherTrains();
        SpawnRoadCars();
    }

    public void SetViewDistance(float viewDist)
    {
        viewDistance = viewDist;
    }

    // Rebuild the whole world for the other line (v1.5 loop line).
    // Chunks, signals, other trains and road cars are torn down and
    // respawned against the new centreline; Osaka station is at the
    // same world position on both lines.
    public void ResetForLine()
    {
        foreach (KeyValuePair<int, GameObject> pair in chunks)
            if (pair.Value != null) Destroy(pair.Value);
        chunks.Clear();
        chunkInfo.Clear();
        stabledBuilt.Clear();
        buildQueue.Clear();
        queued.Clear();
        for (int i = 0; i < Signals.Count; i++)
            if (Signals[i].Lamp != null)
                Destroy(Signals[i].Lamp.gameObject);
        Signals.Clear();
        if (signalRoot != null) Destroy(signalRoot.gameObject);
        for (int i = 0; i < otherTrains.Count; i++)
            for (int c = 0; c < otherTrains[i].Cars.Count; c++)
                Destroy(otherTrains[i].Cars[c].gameObject);
        otherTrains.Clear();
        for (int i = 0; i < roadCars.Count; i++)
            Destroy(roadCars[i].Root.gameObject);
        roadCars.Clear();
        BuildSignals();
        SpawnOtherTrains();
        SpawnRoadCars();
    }

    private Transform signalRoot;

    // Build the chunks around a position immediately (used at start).
    public void PrimeAround(float playerS)
    {
        int centre = ChunkIndex(playerS);
        int span = (int)(viewDistance / TokaidoRoute.ChunkLength) + 1;
        for (int i = centre - 2; i <= centre + 2; i++)
            EnsureChunk(i);
        for (int i = centre - span; i <= centre + span; i++)
            QueueChunk(i);
        UpdateStreaming(playerS);
    }

    // dt is simulation seconds (already time-accelerated by the game).
    public void Tick(float dt, float playerS)
    {
        // Build at most one queued chunk per frame to avoid hitches.
        int guard = 0;
        while (buildQueue.Count > 0 && guard < 1)
        {
            int idx = buildQueue.Dequeue();
            queued.Remove(idx);
            if (ChunkDistance(idx, playerS) <
                viewDistance + TokaidoRoute.ChunkLength * 2f)
            {
                EnsureChunk(idx);
                guard++;
            }
        }
        UpdateStreaming(playerS);
        TickOtherTrains(dt, playerS);
        TickRoadCars(dt, playerS);
    }

    private static int ChunkCount
    {
        get
        {
            return (int)Math.Ceiling(TokaidoRoute.TotalLength /
                TokaidoRoute.ChunkLength);
        }
    }

    private static int ChunkIndex(float s)
    {
        int idx = (int)Math.Floor(TokaidoRoute.WrapS(s) /
            TokaidoRoute.ChunkLength);
        if (TokaidoRoute.IsLoop)
            idx = ((idx % ChunkCount) + ChunkCount) % ChunkCount;
        return idx;
    }

    private static int WrapChunk(int idx)
    {
        if (!TokaidoRoute.IsLoop) return idx;
        int w = idx % ChunkCount;
        return w < 0 ? w + ChunkCount : w;
    }

    // Distance from a chunk to the player, wrap-aware on the loop.
    private static float ChunkDistance(int idx, float playerS)
    {
        float chunkS = idx * TokaidoRoute.ChunkLength +
            TokaidoRoute.ChunkLength * 0.5f;
        return Math.Abs(TokaidoRoute.DeltaS(playerS, chunkS));
    }

    private void QueueChunk(int idx)
    {
        idx = WrapChunk(idx);
        if (!TokaidoRoute.IsLoop &&
            (idx < -1 || idx > ChunkIndex(TokaidoRoute.TotalLength) + 1))
            return;
        if (chunks.ContainsKey(idx) || queued.Contains(idx)) return;
        queued.Add(idx);
        buildQueue.Enqueue(idx);
    }

    private void EnsureChunk(int idx)
    {
        idx = WrapChunk(idx);
        if (!TokaidoRoute.IsLoop &&
            (idx < -1 || idx > ChunkIndex(TokaidoRoute.TotalLength) + 1))
            return;
        if (chunks.ContainsKey(idx)) return;
        chunks[idx] = BuildChunk(idx);
    }

    private void UpdateStreaming(float playerS)
    {
        int centre = ChunkIndex(playerS);
        int span = (int)(viewDistance / TokaidoRoute.ChunkLength) + 1;
        for (int i = centre - span; i <= centre + span; i++)
            QueueChunk(i);
        int active = 0;
        int packCount = 0;
        int totalBuildings = 0;
        int packTris = 0;
        int overlapSkipped = 0;
        int tallBuildings = 0;
        List<int> destroy = null;
        foreach (KeyValuePair<int, GameObject> pair in chunks)
        {
            float dist = ChunkDistance(pair.Key, playerS);
            // v1.7: far chunks are destroyed (not just deactivated)
            // so a long run does not accumulate every chunk in RAM.
            if (dist > viewDistance + 2400f)
            {
                if (destroy == null) destroy = new List<int>();
                destroy.Add(pair.Key);
                continue;
            }
            bool near = dist < viewDistance + TokaidoRoute.ChunkLength;
            if (pair.Value != null && pair.Value.activeSelf != near)
                pair.Value.SetActive(near);
            if (near) active++;
            ChunkInfo info;
            if (near && chunkInfo.TryGetValue(pair.Key, out info))
            {
                bool packNear = dist < PackLodDistance;
                if (info.PackRoots != null)
                    for (int i = 0; i < info.PackRoots.Length; i++)
                        if (info.PackRoots[i] != null &&
                            info.PackRoots[i].activeSelf != packNear)
                            info.PackRoots[i].SetActive(packNear);
                if (info.FallbackRoots != null)
                    for (int i = 0; i < info.FallbackRoots.Length; i++)
                        if (info.FallbackRoots[i] != null &&
                            info.FallbackRoots[i].activeSelf == packNear)
                            info.FallbackRoots[i].SetActive(!packNear);
                // v1.8: pack-image buildings / all buildings, so one
                // screenshot proves every building uses pack art.
                packCount += info.PackCount;
                totalBuildings += info.TotalBuildings;
                packTris += info.PackTriangles;
                overlapSkipped += info.OverlapSkipped;
                tallBuildings += info.TallBuildings;
            }
        }
        if (destroy != null)
            for (int i = 0; i < destroy.Count; i++)
            {
                GameObject go;
                if (chunks.TryGetValue(destroy[i], out go) && go != null)
                    Destroy(go);
                chunks.Remove(destroy[i]);
                chunkInfo.Remove(destroy[i]);
            }
        ActiveChunks = active;
        PackDiagnostic = "pack画像 " + packCount + "/" +
            totalBuildings + "棟 高層" + tallBuildings + "棟 " +
            (packTris / 1000) + "k△ 重なり除外" + overlapSkipped +
            " chunk" + active;
    }

    // ------------------------------------------------------------------
    // Signals (dynamic aspect for the player's direction of travel).
    // Posts stand outside the outer tracks, clear of the vehicle gauge
    // and of island platforms.
    // ------------------------------------------------------------------
    private void BuildSignals()
    {
        var matte = new TokaidoMeshBuilder();
        matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
        // v1.6: signals on the driver's left of each running line:
        // departure signals at station ends, home signals 220 m
        // before stations, block signals between (about 900 m
        // spacing on the Tokaido, 700 m on the loop).
        var sigPositions = new List<float>();
        float sigStep = TokaidoRoute.IsLoop ? 700f : 900f;
        for (float s = 450f; s < TokaidoRoute.TotalLength; s += sigStep)
            sigPositions.Add(s);
        for (int i = 0; i < TokaidoRoute.Stations.Length; i++)
        {
            float ss = TokaidoRoute.Stations[i].S;
            sigPositions.Add(ss + 150f);   // departure (Kobe-bound)
            sigPositions.Add(ss - 150f);   // departure (Kyoto-bound)
            sigPositions.Add(ss - 280f);   // home (Kobe-bound)
            sigPositions.Add(ss + 280f);   // home (Kyoto-bound)
        }
        sigPositions.Sort();
        float lastSig = -10000f;
        for (int spi = 0; spi < sigPositions.Count; spi++)
        {
            float s = sigPositions[spi];
            if (s < 60f || s > TokaidoRoute.TotalLength - 60f) continue;
            if (s - lastSig < 180f) continue;
            lastSig = s;
            for (int d = 0; d < 2; d++)
            {
                int dir = d == 0 ? 1 : -1;
                float lateral;
                float sigExtS, sigExtN;
                TokaidoRoute.StationExtentAt(s, out sigExtS, out sigExtN);
                if (TokaidoRoute.IsLoop)
                {
                    // outside the widest station throat (Nishikujo
                    // 2面3線 spreads tracks to +/-7.5 m)
                    lateral = dir > 0
                        ? Math.Max(5.6f, sigExtS + 0.8f)
                        : Math.Min(-5.6f, sigExtN - 0.8f);
                }
                else if (dir > 0)
                {
                    // left of the down outer line, clear of platforms
                    // and of extra station tracks (Kyoto/Osaka)
                    lateral = NearStation(s, 320f)
                        ? Math.Max(TokaidoRoute.SignalLateral,
                            sigExtS + 0.8f)
                        : 13.6f;
                }
                else
                {
                    // left of the up outer line is the freight pair;
                    // stand between outer and freight where clear,
                    // else outside the freight pair / station extent
                    lateral = NearStation(s, 320f)
                        ? Math.Min(TokaidoRoute.FreightUp - 3.7f +
                            Math.Min(0f, TokaidoRoute.FreightBypass(s)),
                            sigExtN - 0.8f)
                        : -13.6f +
                            Math.Min(0f, TokaidoRoute.FreightBypass(s));
                }
                Vector3 basePos = TokaidoRoute.Pos(s, lateral);
                float yaw = TokaidoRoute.YawAt(s, lateral);
                // post colour varies by section (v1.7)
                int sigSection = (int)(s / 5000f) % 3;
                Color postCol = sigSection == 0 ? C(0.32f, 0.34f, 0.36f)
                    : sigSection == 1 ? C(0.42f, 0.44f, 0.46f)
                    : C(0.3f, 0.38f, 0.34f);
                matte.Box(new Vector3(basePos.x, basePos.y + 2.2f, basePos.z),
                    new Vector3(0.22f, 4.4f, 0.22f), yaw, postCol);
                matte.Box(new Vector3(basePos.x, basePos.y + 0.35f, basePos.z),
                    new Vector3(0.7f, 0.7f, 0.7f), yaw,
                    C(0.55f, 0.55f, 0.53f));
                matte.Box(new Vector3(basePos.x, basePos.y + 4.6f, basePos.z),
                    new Vector3(0.55f, 1.5f, 0.35f), yaw, C(0.1f, 0.1f, 0.11f));
                // back plate, lamp hoods and a maintenance ladder
                Vector3 backPlate = Offset(basePos, yaw, 0f, 4.6f,
                    dir > 0 ? 0.24f : -0.24f);
                matte.Box(backPlate, new Vector3(0.78f, 1.72f, 0.06f),
                    yaw, C(0.14f, 0.14f, 0.15f));
                for (int i = 0; i < 3; i++)
                {
                    Vector3 hood = Offset(basePos, yaw, 0f,
                        5.24f - i * 0.45f, dir > 0 ? -0.34f : 0.34f);
                    matte.Box(hood, new Vector3(0.4f, 0.07f, 0.34f),
                        yaw, C(0.12f, 0.12f, 0.13f));
                }
                for (float ly = 0.6f; ly < 4.2f; ly += 0.42f)
                {
                    Vector3 rung = Offset(basePos, yaw, 0.24f, ly, 0f);
                    matte.Box(rung, new Vector3(0.36f, 0.05f, 0.05f),
                        yaw, C(0.4f, 0.42f, 0.44f));
                }
                for (int i = 0; i < 3; i++)
                {
                    Vector3 lp = Offset(basePos, yaw, 0f,
                        5.05f - i * 0.45f, dir > 0 ? -0.22f : 0.22f);
                    matte.Box(lp, new Vector3(0.34f, 0.34f, 0.1f), yaw,
                        C(0.16f, 0.16f, 0.17f));
                }
                var lampGo = new GameObject("SignalLamp");
                lampGo.transform.SetParent(transform, false);
                var lb = new TokaidoMeshBuilder();
                Vector3 lampPos = Offset(basePos, yaw, 0f, 4.6f,
                    dir > 0 ? -0.3f : 0.3f);
                lb.Box(lampPos, new Vector3(0.3f, 0.3f, 0.12f), yaw,
                    Color.white);
                MeshFilter mf = lampGo.AddComponent<MeshFilter>();
                mf.sharedMesh = lb.Build("SignalLamp");
                MeshRenderer mr = lampGo.AddComponent<MeshRenderer>();
                mr.sharedMaterial = sigGreen;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                Signals.Add(new SignalPost
                {
                    S = s, Direction = dir, Lamp = mr
                });
            }
        }
        // v1.6 speed restriction signs where the curve limit
        // changes (white board, black band; value in HUD)
        matte.SetTexture(TokaidoMeshBuilder.TexPlain);
        int prevLimit = -1;
        for (float s = 300f; s < TokaidoRoute.TotalLength - 300f; s += 100f)
        {
            float radius = TokaidoRoute.CurveRadius(s + 150f);
            int lim = 130;
            if (TokaidoRoute.IsLoop)
            {
                if (radius < 350f) lim = 55;
                else if (radius < 500f) lim = 70;
                else if (radius < 700f) lim = 85;
                else lim = 95;
            }
            else
            {
                if (radius < 450f) lim = 65;
                else if (radius < 600f) lim = 80;
                else if (radius < 800f) lim = 95;
                else if (radius < 1200f) lim = 110;
            }
            if (lim != prevLimit && prevLimit != -1 && lim < 130)
            {
                float lat = TokaidoRoute.IsLoop ? 5.6f : 13.6f;
                Vector3 bp = TokaidoRoute.Pos(s, lat);
                float byaw = TokaidoRoute.YawAt(s, lat);
                matte.Box(new Vector3(bp.x, bp.y + 1.4f, bp.z),
                    new Vector3(0.14f, 2.8f, 0.14f), byaw,
                    C(0.4f, 0.42f, 0.44f));
                matte.Box(new Vector3(bp.x, bp.y + 2.9f, bp.z),
                    new Vector3(0.85f, 0.85f, 0.08f), byaw,
                    C(0.95f, 0.95f, 0.93f));
                matte.Box(new Vector3(bp.x, bp.y + 2.9f, bp.z),
                    new Vector3(0.87f, 0.22f, 0.09f), byaw,
                    C(0.12f, 0.12f, 0.13f));
            }
            prevLimit = lim;
        }
        GameObject posts = TokaidoMaterials.MeshObject("SignalPosts",
            transform, matte, TokaidoMaterials.Matte, true);
        signalRoot = posts != null ? posts.transform : null;
    }

    public void UpdateSignals(float playerS, int direction, int aspect)
    {
        // aspect: 0 red, 1 yellow, 2 green for the next signal ahead.
        float bestDist = float.MaxValue;
        SignalPost best = null;
        for (int i = 0; i < Signals.Count; i++)
        {
            SignalPost sig = Signals[i];
            if (sig.Direction != direction) continue;
            float dist = TokaidoRoute.DeltaS(playerS, sig.S) * direction;
            if (dist > -10f && dist < bestDist)
            {
                bestDist = dist;
                best = sig;
            }
        }
        for (int i = 0; i < Signals.Count; i++)
        {
            SignalPost sig = Signals[i];
            if (sig.Lamp == null) continue;
            float dist = Math.Abs(TokaidoRoute.DeltaS(playerS, sig.S));
            bool near = dist < viewDistance;
            if (sig.Lamp.gameObject.activeSelf != near)
                sig.Lamp.gameObject.SetActive(near);
            if (!near) continue;
            Material m = sigGreen;
            if (sig == best)
                m = aspect == 0 ? sigRed : (aspect == 1 ? sigYellow : sigGreen);
            else if (sig.Direction != direction)
                m = sigOff;
            if (sig.Lamp.sharedMaterial != m)
                sig.Lamp.sharedMaterial = m;
        }
    }

    public static Vector3 Offset(Vector3 basePos, float yawDeg,
        float right, float up, float forward)
    {
        double yr = yawDeg * Math.PI / 180.0;
        float sy = (float)Math.Sin(yr), cy = (float)Math.Cos(yr);
        return new Vector3(
            basePos.x + right * cy + forward * sy,
            basePos.y + up,
            basePos.z - right * sy + forward * cy);
    }

    // ------------------------------------------------------------------
    // Chunk scenery
    // ------------------------------------------------------------------
    private GameObject BuildChunk(int idx)
    {
        float s0 = idx * TokaidoRoute.ChunkLength;
        float s1 = s0 + TokaidoRoute.ChunkLength;
        var root = new GameObject("Chunk" + idx);
        root.transform.SetParent(chunkRoot, false);
        var matte = new TokaidoMeshBuilder();
        var shiny = new TokaidoMeshBuilder();
        var emissive = new TokaidoMeshBuilder();
        var glass = new TokaidoMeshBuilder();
        var water = new TokaidoMeshBuilder();
        var rng = new TokaidoRoute.Rng(idx * 7919 + 13);

        var pack = new TokaidoTrainModel.StructureBatchBuilder();
        var packFallback = new TokaidoTrainModel.StructureBatchBuilder();
        var packAll = new TokaidoTrainModel.StructureBatchBuilder();
        var bridgePack = new TokaidoTrainModel.StructureBatchBuilder();
        var packStats = new TokaidoBuildingData.PackStats();
        chunkPackAll = packAll;
        chunkPackStats = packStats;

        BuildGroundAndRoads(matte, emissive, water, s0, s1, ref rng);
        TokaidoMapData.BuildChunkMap(matte, emissive, water, s0, s1);
        BuildTrackBed(matte, s0, s1);
        BuildTracks(matte, shiny, s0, s1);
        BuildCatenary(matte, s0, s1);
        BuildBarriers(matte, s0, s1);
        BuildRivers(matte, shiny, water, s0, s1);
        BuildStructureBridges(bridgePack, s0, s1);
        bool mapped = BuildBuildings(matte, emissive, glass,
            pack, packFallback, packAll, packStats, s0, s1, ref rng);
        if (!mapped)
            BuildFallbackPackRow(packAll, packStats, s0, s1, ref rng);
        BuildRoadPack(packAll, packStats, s0, s1, ref rng);
        BuildProps(matte, emissive, packAll, packStats, s0, s1, ref rng);
        BuildTrees(matte, s0, s1, ref rng);
        BuildMountains(matte, s0, s1, ref rng);
        for (int i = 0; i < TokaidoRoute.Stations.Length; i++)
        {
            float ss = TokaidoRoute.Stations[i].S;
            // station built once, in the chunk containing its centre;
            // platform length 240 m fits inside neighbouring chunks'
            // active range
            if (ss >= s0 && ss < s1)
                BuildStation(matte, emissive, glass, shiny,
                    TokaidoRoute.Stations[i], ref rng);
        }
        if (!TokaidoRoute.IsLoop)
        {
            if (s1 > TokaidoRoute.YardS - 800f &&
                s0 < TokaidoRoute.YardS + 800f)
                BuildYard(matte, shiny, emissive, glass, s0, s1, ref rng);
            // Torikai branch + terminal built once in the Senrioka chunk
            float torikaiChunkS = 31100f;
            if (torikaiChunkS >= s0 && torikaiChunkS < s1)
                BuildTorikai(matte, shiny, emissive, glass, water, ref rng);
            if (s1 > 32900f && s0 < 34500f)
                BuildSuitaFreight(matte, shiny, emissive, s0, s1, ref rng);
        }

        GameObject[] packRoots = pack.Build(root.transform, "Pack", true);
        GameObject[] fallbackRoots = packFallback.Build(
            root.transform, "PackFallback", true);
        for (int i = 0; i < fallbackRoots.Length; i++)
            fallbackRoots[i].SetActive(false);
        packAll.Build(root.transform, "PackAll", true);
        bridgePack.Build(root.transform, "BridgePack", true);
        chunkPackAll = null;
        chunkPackStats = null;
        chunkInfo[idx] = new ChunkInfo
        {
            PackRoots = packRoots,
            FallbackRoots = fallbackRoots,
            PackCount = packStats.PackCount + packStats.PrismCount,
            TotalBuildings = packStats.TotalCount,
            PackTriangles = packStats.PackTriangles,
            OverlapSkipped = packStats.SkippedOverlap +
                packStats.SkippedZone,
            TallBuildings = packStats.TallCount
        };
        TokaidoMaterials.MeshObject("Matte", root.transform, matte,
            TokaidoMaterials.Matte, true);
        TokaidoMaterials.MeshObject("Shiny", root.transform, shiny,
            TokaidoMaterials.Shiny, false);
        TokaidoMaterials.MeshObject("Emissive", root.transform, emissive,
            TokaidoMaterials.Emissive, false);
        TokaidoMaterials.MeshObject("Glass", root.transform, glass,
            TokaidoMaterials.Glass, false);
        TokaidoMaterials.MeshObject("Water", root.transform, water,
            TokaidoMaterials.Water, false);
        return root;
    }


    // River spans (start, end) for portal suppression and bridges.
    private static bool InRiverSpan(float s)
    {
        for (int i = 0; i < TokaidoRoute.RiverKm.Length; i++)
        {
            float centre = TokaidoRoute.RiverKm[i] *
                TokaidoRoute.MetresPerKm;
            if (Math.Abs(TokaidoRoute.DeltaS(s, centre)) <
                TokaidoRoute.RiverWidths[i] * 0.5f + 12f)
                return true;
        }
        return false;
    }

    // Truss bridges from the structure pack (v1.7): double-track
    // spans centred on each track pair, end portals at both ends and
    // middle spans between, colour rotating per river. Baked into
    // the chunk bridge mesh (always visible, no LOD swap). The
    // 9.62 m double truss leaves its side walls 2.51 m from each
    // track centre, outside the 1.47 m vehicle half width.
    private void BuildStructureBridges(
        TokaidoTrainModel.StructureBatchBuilder pack, float s0, float s1)
    {
        bool loop = TokaidoRoute.IsLoop;
        string[] colourNames = { "blue", "green", "white" };
        for (int r = 0; r < TokaidoRoute.RiverKm.Length; r++)
        {
            float width = TokaidoRoute.RiverWidths[r];
            if (width < 60f) continue;
            float centre = TokaidoRoute.RiverKm[r] *
                TokaidoRoute.MetresPerKm;
            float rel = TokaidoRoute.DeltaS(s0, centre);
            if (rel < 0f || rel >= TokaidoRoute.ChunkLength) continue;
            string colour = colourNames[r % colourNames.Length];
            float[] pairLats = loop
                ? new[] { 0f }
                : new[] { 6.65f, -6.65f, -18.8f };
            int spans = Math.Max(2,
                (int)Math.Ceiling((width + 30f) / 20f));
            float start = centre - spans * 10f + 10f;
            for (int i = 0; i < spans; i++)
            {
                float s = start + i * 20f;
                string kind = i == 0 ? "end1"
                    : (i == spans - 1 ? "end2" : "mid");
                string name = "bridge-truss2-double-20m-" + colour +
                    "-" + kind;
                float yaw = TokaidoRoute.YawAt(s, 0f);
                for (int k = 0; k < pairLats.Length; k++)
                {
                    float lat = pairLats[k];
                    if (!loop && k == 2)
                        lat += TokaidoRoute.FreightBypass(s);
                    Vector3 pos = TokaidoRoute.Pos(s, lat);
                    pack.Add(name, pos, yaw, new Vector3(1f, 1f, 1f),
                        new Color(1f, 1f, 1f, 0f));
                }
            }
        }
    }

    private static readonly string[] ParkedCarNames =
    {
        "car-sedan-1", "car-sedan-4x2-1b", "car-sedan-4x2-2",
        "car-sedan-4x2-2b", "car-sedan-3", "car-sedan-4x2-3b",
        "car-sedan-4x2-4", "car-sedan-4x2-4b", "car-sedan-4x2-5",
        "car-sedan-4x2-5b", "car-sedan-4x2-6", "car-sedan-4x2-6b"
    };

    // Pack road furniture along the parallel roads (v1.7): road
    // surface segments, sidewalk sets, streetlights, crosswalks and
    // stop lines near stations, the coastal highway viaduct near
    // Kobe. Road segments sit 6 cm above the procedural road to
    // avoid z-fighting; centreline laterals match BuildGroundAndRoads.
    private void BuildRoadPack(
        TokaidoTrainModel.StructureBatchBuilder pack,
        TokaidoBuildingData.PackStats stats, float s0, float s1,
        ref TokaidoRoute.Rng rng)
    {
        if (PackRange <= 0f) return;
        bool loop = TokaidoRoute.IsLoop;
        string[] roadSegs =
        {
            "road-070-7x6-a", "road-070-7x6-a2", "road-070-7x6-b",
            "road-070-7x6-b2", "road-070-7x6-c", "road-070-7x6-c2",
            "road-070-7x6-d", "road-070-7x6-d2", "road-070-7x6-e"
        };
        string[] roadSegsNarrow =
        {
            "road-045-4x6-a", "road-045-4x6-b", "road-045-4x6-c",
            "road-045-4x6-d"
        };
        string[] lampNames =
        {
            "streetlight-070-left-5x6", "streetlight-070-right-5x6",
            "streetlight-045-left-4x6", "streetlight-045-right-4x6"
        };
        for (int side = 0; side < 2; side++)
        {
            float roadLat = side == 0
                ? TokaidoRoute.RoadSouthLateral
                : TokaidoRoute.RoadNorthLateral;
            if (side == 1 && !loop && s0 > 32400f && s1 < 41000f)
                continue; // yard / freight terminal: no north road
            // road surface segments every 24 m (6 m long, scaled x4
            // along the road so markings do not repeat too densely)
            for (float s = s0 + 12f; s < s1; s += 24f)
            {
                if (NearRiver(s, 6f)) continue;
                if (side == 1 && !NorthSideClear(s)) continue;
                float packExtS, packExtN;
                TokaidoRoute.StationExtentAt(s, out packExtS, out packExtN);
                if (side == 0 && packExtS > roadLat - 4.2f) continue;
                if (side == 1 && packExtN < roadLat + 4.2f) continue;
                Vector3 p = TokaidoRoute.GroundPos(s, roadLat);
                p.y += 0.06f;
                float yaw = TokaidoRoute.YawAt(s, roadLat);
                string name = loop
                    ? roadSegsNarrow[(int)(s / 24f) %
                        roadSegsNarrow.Length]
                    : roadSegs[(int)(s / 24f) % roadSegs.Length];
                int tris = pack.Add(name, p, yaw,
                    new Vector3(1f, 1f, 4f),
                    new Color(0.92f, 0.92f, 0.94f, 0f));
                stats.PackTriangles += tris;
            }
            // sidewalk sets: 100 m pieces on the outer edge
            if (!loop)
            {
                string walkName = side == 0
                    ? "sidewalk-070-left-100m-set"
                    : "sidewalk-070-right-100m-set";
                for (float s = s0 + 50f; s < s1; s += 100f)
                {
                    if (NearRiver(s, 6f)) continue;
                    if (side == 1 && !NorthSideClear(s)) continue;
                    Vector3 p = TokaidoRoute.GroundPos(s, roadLat);
                    p.y += 0.04f;
                    // 100 m piece runs along local X: turn it
                    // parallel to the road
                    float yaw = TokaidoRoute.YawAt(s, roadLat) + 90f;
                    stats.PackTriangles += pack.Add(walkName, p, yaw,
                        new Vector3(1f, 1f, 1f), new Color(1f, 1f, 1f, 0f));
                }
            }
            // streetlights every ~100 m, alternating sides by chunk
            for (float s = s0 + 30f; s < s1; s += 100f)
            {
                if (NearRiver(s, 6f)) continue;
                if (side == 1 && !NorthSideClear(s)) continue;
                float lat = roadLat + (side == 0 ? 4.6f : -4.6f);
                Vector3 p = TokaidoRoute.GroundPos(s + side * 50f, lat);
                float yaw = TokaidoRoute.YawAt(s, lat) +
                    (side == 0 ? 180f : 0f);
                string name = lampNames[(side * 2 +
                    ((int)(s / 100f) % 2)) % lampNames.Length];
                stats.PackTriangles += pack.Add(name, p, yaw,
                    new Vector3(1f, 1f, 1f), new Color(1f, 1f, 1f, 0.25f));
            }
        }
        // crosswalks + stop lines in front of stations (south road)
        for (int i = 0; i < TokaidoRoute.Stations.Length; i++)
        {
            float ss = TokaidoRoute.Stations[i].S;
            float rel = TokaidoRoute.DeltaS(s0, ss);
            if (rel < 0f || rel >= TokaidoRoute.ChunkLength) continue;
            float roadLat = TokaidoRoute.RoadSouthLateral;
            for (int k = 0; k < 2; k++)
            {
                float s = ss + (k == 0 ? -46f : 46f);
                Vector3 p = TokaidoRoute.GroundPos(s, roadLat);
                p.y += 0.09f;
                float yaw = TokaidoRoute.YawAt(s, roadLat);
                stats.PackTriangles += pack.Add(
                    loop ? "crosswalk-045-4x6" : "crosswalk-070-7x6",
                    p, yaw, new Vector3(1f, 1f, 1f),
                    new Color(1f, 1f, 1f, 0f));
                Vector3 p2 = TokaidoRoute.GroundPos(s + 5f, roadLat);
                p2.y += 0.09f;
                stats.PackTriangles += pack.Add(
                    loop ? "stopline-045-4x6" : "stopline-070-7x6",
                    p2, yaw, new Vector3(1f, 1f, 1f),
                    new Color(1f, 1f, 1f, 0f));
            }
        }
        // Hanshin-expressway style viaduct along the Kobe coast
        if (!loop && s0 > 70000f && s0 < 75600f)
        {
            float s = s0 + 200f;
            Vector3 p = TokaidoRoute.GroundPos(s, 92f);
            float yaw = TokaidoRoute.YawAt(s, 92f);
            stats.PackTriangles += pack.Add(
                "viaduct-highway-160x10-h26", p, yaw + 90f,
                new Vector3(2.5f, 0.8f, 1f),
                new Color(0.95f, 0.95f, 0.96f, 0f));
        }
    }

    // Lineside density (v1.7): parked pack cars, fences, hedges,
    // garden trees, distribution boxes, vending machines, signs,
    // vinyl greenhouses and farm sheds. The pack has no small props,
    // so everything except the cars is procedural.
    private void BuildProps(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder emissive,
        TokaidoTrainModel.StructureBatchBuilder pack,
        TokaidoBuildingData.PackStats stats, float s0, float s1,
        ref TokaidoRoute.Rng rng)
    {
        bool loop = TokaidoRoute.IsLoop;
        int parked = 0;
        int parkedMax = NearStation(s0 + 200f, 500f) ? 7 : 3;
        for (float s = s0 + 14f; s < s1; s += rng.Range(26f, 52f))
        {
            if (NearRiver(s, 14f)) continue;
            int urban = TokaidoRoute.UrbanAt(s);
            float sign = rng.Chance(0.5f) ? 1f : -1f;
            if (sign < 0f && !NorthSideClear(s)) sign = 1f;
            if (!loop && sign > 0f && s > 72500f) sign = -1f;
            float latBase = loop ? sign * rng.Range(17f, 30f)
                : sign * rng.Range(36f, 58f);
            float yaw = TokaidoRoute.YawAt(s, latBase);
            Vector3 p = TokaidoRoute.GroundPos(s, latBase);
            float roll = rng.Range(0f, 1f);
            bool occupied = TokaidoBuildingData.IsOccupied(s, latBase,
                4f);
            if (roll < 0.3f && parked < parkedMax && PackRange > 0f &&
                !occupied)
            {
                // parked pack sedan in a small lot / driveway
                matte.SetTexture(TokaidoMeshBuilder.TexAsphalt);
                matte.Box(new Vector3(p.x, p.y + 0.04f, p.z),
                    new Vector3(6.5f, 0.08f, 9f), yaw,
                    C(0.42f, 0.43f, 0.45f));
                string name = ParkedCarNames[
                    rng.Int(0, ParkedCarNames.Length)];
                float carYaw = yaw + (name.EndsWith("b")
                    ? (rng.Chance(0.5f) ? 90f : -90f)
                    : (rng.Chance(0.5f) ? -90f : 90f));
                stats.PackTriangles += pack.Add(name,
                    new Vector3(p.x, p.y + 0.08f, p.z), carYaw,
                    new Vector3(1f, 1f, 1f), new Color(1f, 1f, 1f, 0f));
                parked++;
            }
            else if (roll < 0.48f && !occupied)
            {
                // fence + hedge + garden tree (residential)
                matte.SetTexture(TokaidoMeshBuilder.TexConcrete);
                Color fenceCol = rng.Chance(0.5f)
                    ? C(0.78f, 0.76f, 0.7f) : C(0.6f, 0.55f, 0.48f);
                matte.Box(new Vector3(p.x, p.y + 0.65f, p.z),
                    new Vector3(0.24f, 1.3f, rng.Range(9f, 16f)), yaw,
                    fenceCol);
                matte.SetTexture(TokaidoMeshBuilder.TexFoliage);
                Vector3 hp = Offset(p, yaw, sign * 1.1f, 0f, 0f);
                matte.Box(new Vector3(hp.x, p.y + 0.95f, hp.z),
                    new Vector3(1.1f, 1.9f, rng.Range(8f, 14f)), yaw,
                    C(rng.Range(0.22f, 0.34f), rng.Range(0.42f, 0.56f),
                        rng.Range(0.22f, 0.3f)));
                Vector3 tp = Offset(p, yaw, sign * 3.2f, 0f,
                    rng.Range(-4f, 4f));
                float th = rng.Range(3.6f, 5.6f);
                matte.SetTexture(TokaidoMeshBuilder.TexWood);
                matte.Box(new Vector3(tp.x, p.y + th * 0.5f, tp.z),
                    new Vector3(0.3f, th, 0.3f), 0f, C(0.36f, 0.27f, 0.2f));
                matte.SetTexture(TokaidoMeshBuilder.TexFoliage);
                Color leaf = rng.Chance(0.1f)
                    ? C(0.94f, 0.78f, 0.82f)
                    : C(rng.Range(0.2f, 0.34f), rng.Range(0.42f, 0.58f),
                        rng.Range(0.2f, 0.3f));
                matte.Box(new Vector3(tp.x, p.y + th + 0.8f, tp.z),
                    new Vector3(rng.Range(2.8f, 4f), 2.6f,
                        rng.Range(2.8f, 4f)), rng.Range(0f, 45f), leaf);
            }
            else if (roll < 0.6f && !occupied)
            {
                // distribution box + sign pole near the road
                float lat = loop ? sign * 13.5f
                    : (sign > 0f ? 33.5f : -37.5f);
                Vector3 bp = TokaidoRoute.GroundPos(s, lat);
                float byaw = TokaidoRoute.YawAt(s, lat);
                matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
                matte.Box(new Vector3(bp.x, bp.y + 0.85f, bp.z),
                    new Vector3(0.9f, 1.7f, 1.6f), byaw,
                    rng.Chance(0.5f) ? C(0.55f, 0.62f, 0.58f)
                        : C(0.62f, 0.6f, 0.55f));
                Vector3 sp = TokaidoRoute.GroundPos(s + 4f, lat);
                matte.Box(new Vector3(sp.x, sp.y + 1.6f, sp.z),
                    new Vector3(0.12f, 3.2f, 0.12f), byaw,
                    C(0.6f, 0.62f, 0.64f));
                matte.SetTexture(TokaidoMeshBuilder.TexPlain);
                Color[] signCols =
                {
                    C(0.15f, 0.35f, 0.8f), C(0.85f, 0.25f, 0.2f),
                    C(0.15f, 0.6f, 0.35f), C(0.95f, 0.75f, 0.2f)
                };
                matte.Box(new Vector3(sp.x, sp.y + 3.1f, sp.z),
                    new Vector3(0.08f, 0.9f, 0.9f), byaw,
                    signCols[rng.Int(0, signCols.Length)]);
            }
            else if (roll < 0.7f && urban >= 2 && !occupied)
            {
                // vending machine row
                int n = rng.Int(1, 4);
                Color[] vendCols =
                {
                    C(0.78f, 0.2f, 0.18f), C(0.18f, 0.4f, 0.78f),
                    C(0.2f, 0.62f, 0.35f), C(0.92f, 0.9f, 0.88f)
                };
                for (int i = 0; i < n; i++)
                {
                    Vector3 vp = Offset(p, yaw, 0f, 0f, i * 1.5f);
                    matte.SetTexture(TokaidoMeshBuilder.TexPlain);
                    matte.Box(new Vector3(vp.x, p.y + 0.95f, vp.z),
                        new Vector3(0.8f, 1.9f, 1.3f), yaw,
                        vendCols[rng.Int(0, vendCols.Length)]);
                    emissive.SetTexture(TokaidoMeshBuilder.TexPlain);
                    Vector3 vf = Offset(vp, yaw,
                        sign > 0f ? -0.44f : 0.44f, 0f, 0f);
                    emissive.Box(new Vector3(vf.x, p.y + 1.15f, vf.z),
                        new Vector3(0.08f, 1.1f, 1.1f), yaw,
                        C(0.9f, 0.95f, 1f));
                }
            }
            else if (urban <= 1 && !loop && !occupied)
            {
                // vinyl greenhouse / farm shed (rural)
                if (rng.Chance(0.55f))
                {
                    matte.SetTexture(TokaidoMeshBuilder.TexPlain);
                    matte.Roof(new Vector3(p.x, p.y, p.z),
                        rng.Range(6f, 9f), rng.Range(16f, 28f),
                        rng.Range(2.4f, 3.2f), yaw + 90f,
                        C(0.88f, 0.92f, 0.9f));
                    matte.Box(new Vector3(p.x, p.y + 0.7f, p.z),
                        new Vector3(rng.Range(6f, 9f), 1.4f,
                            rng.Range(16f, 28f)), yaw + 90f,
                        C(0.8f, 0.86f, 0.84f));
                }
                else
                {
                    matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
                    float w = rng.Range(5f, 8f);
                    float d = rng.Range(7f, 12f);
                    matte.Box(new Vector3(p.x, p.y + 1.8f, p.z),
                        new Vector3(w, 3.6f, d), yaw,
                        rng.Chance(0.5f) ? C(0.55f, 0.58f, 0.6f)
                            : C(0.62f, 0.52f, 0.44f));
                    matte.SetTexture(TokaidoMeshBuilder.TexRoof);
                    matte.Roof(new Vector3(p.x, p.y + 3.6f, p.z),
                        w + 0.6f, d + 0.6f, 1.6f, yaw,
                        C(0.4f, 0.36f, 0.34f));
                }
            }
        }
    }

    // No OSM data in this chunk: near row from pack buildings so the
    // lineside does not fall back to plain boxes (v1.7).
    private void BuildFallbackPackRow(
        TokaidoTrainModel.StructureBatchBuilder pack,
        TokaidoBuildingData.PackStats stats, float s0, float s1,
        ref TokaidoRoute.Rng rng)
    {
        if (PackRange <= 0f) return;
        string[] names =
        {
            "house-10x10-h9-c03", "office-10x10-h11-c05",
            "apartment-low-21x10-h7-c02", "house-10x10-h9-c08",
            "mansion-18x20-h40-c04", "office-10x10-h11-c07",
            "house-10x10-h9-c12", "garage-15x10-h9"
        };
        for (int side = 0; side < 2; side++)
        {
            float sign = side == 0 ? 1f : -1f;
            for (float s = s0 + 24f; s < s1; s += rng.Range(34f, 54f))
            {
                if (NearRiver(s, 30f)) continue;
                if (side == 1 && !NorthSideClear(s)) continue;
                if (!TokaidoRoute.IsLoop && side == 0 && s > 72500f)
                    continue;
                float lat = TokaidoRoute.IsLoop
                    ? sign * rng.Range(30f, 46f)
                    : sign * rng.Range(56f, 82f);
                Vector3 p = TokaidoRoute.GroundPos(s, lat);
                float yaw = TokaidoRoute.YawAt(s, lat) +
                    (sign > 0f ? 180f : 0f);
                float sc = rng.Range(0.85f, 1.2f);
                int tris = pack.Add(
                    names[rng.Int(0, names.Length)], p, yaw,
                    new Vector3(sc, rng.Range(0.8f, 1.25f), sc),
                    new Color(rng.Range(0.88f, 1.05f),
                        rng.Range(0.88f, 1.05f),
                        rng.Range(0.88f, 1.05f), 0f));
                if (tris > 0)
                {
                    stats.PackCount++;
                    stats.PackTriangles += tris;
                }
            }
        }
    }

    private static bool NearStation(float s, float margin)
    {
        for (int i = 0; i < TokaidoRoute.Stations.Length; i++)
            if (Math.Abs(TokaidoRoute.DeltaS(s,
                TokaidoRoute.Stations[i].S)) < margin)
                return true;
        return false;
    }

    private static bool NearRiver(float s, float margin)
    {
        for (int i = 0; i < TokaidoRoute.RiverKm.Length; i++)
        {
            float rs = TokaidoRoute.RiverKm[i] * TokaidoRoute.MetresPerKm;
            if (Math.Abs(TokaidoRoute.DeltaS(s, rs)) <
                TokaidoRoute.RiverWidths[i] * 0.5f + margin)
                return true;
        }
        return false;
    }

    // North-side exclusion zones: Miyara yard / freight bypass,
    // Suita Freight Terminal, Torikai throat.
    private static bool NorthSideClear(float s)
    {
        if (TokaidoRoute.IsLoop) return true;
        if (s > 36300f && s < 40300f) return false; // Miyara yard
        if (s > 32500f && s < 34900f) return false; // Suita FT
        return true;
    }

    private void BuildGroundAndRoads(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder emissive, TokaidoMeshBuilder water,
        float s0, float s1,
        ref TokaidoRoute.Rng rng)
    {
        // Terrain strip (v1.5 elevation data): lateral bands from the
        // centreline out to the hills, height from TerrainHeight, so
        // the ground rises to the Rokko foothills / Kyoto basin rim
        // and dips to the river terraces instead of a flat sheet.
        float[] bands = { -900f, -520f, -300f, -170f, -90f, -40f,
            40f, 90f, 170f, 300f, 520f, 900f };
        for (float s = s0; s < s1; s += 40f)
        {
            int urban = TokaidoRoute.UrbanAt(s + 20f);
            Color ground = urban >= 3 ? C(0.42f, 0.43f, 0.44f)
                : urban == 2 ? C(0.45f, 0.47f, 0.42f)
                : urban == 1 ? C(0.42f, 0.52f, 0.34f)
                : C(0.38f, 0.55f, 0.3f);
            ground = TokaidoRoute.Shade(ground, rng.Range(0.97f, 1.03f));
            matte.SetTexture(TokaidoMeshBuilder.TexGround);
            for (int band = 0; band < bands.Length - 1; band++)
            {
                Vector3 a0 = TokaidoRoute.GroundPos(s, bands[band]);
                Vector3 a1 = TokaidoRoute.GroundPos(s, bands[band + 1]);
                Vector3 b0 = TokaidoRoute.GroundPos(s + 40f, bands[band]);
                Vector3 b1 = TokaidoRoute.GroundPos(s + 40f,
                    bands[band + 1]);
                // keep the corridor under the tracks flat at centre
                // terrain so viaduct piers and embankments meet it
                if (bands[band] >= -40f && bands[band + 1] <= 40f)
                {
                    float cy = TokaidoRoute.TerrainHeight(s + 20f, 0f);
                    a0.y = cy; a1.y = cy; b0.y = cy; b1.y = cy;
                }
                Color bandCol = ground;
                float midLat = Math.Abs(bands[band] + bands[band + 1]) * 0.5f;
                if (midLat > 260f)
                    bandCol = TokaidoRoute.Shade(
                        C(0.3f, 0.44f, 0.32f), rng.Range(0.92f, 1.05f));
                matte.QuadPublic(a0, a1, b1, b0, bandCol); // v1.6 winding (was culled)
            }
            // field / park patches well away from the line and roads
            if (urban <= 1 && rng.Chance(0.7f))
            {
                float lat = rng.Chance(0.5f) ? rng.Range(90f, 200f)
                    : rng.Range(-260f, -120f);
                if (lat < 0f && !NorthSideClear(s + 20f)) lat = -lat;
                Vector3 p = TokaidoRoute.GroundPos(s + 20f, lat);
                matte.Box(new Vector3(p.x, p.y + 0.06f, p.z),
                    new Vector3(rng.Range(40f, 80f), 0.12f, 38f),
                    TokaidoRoute.YawAt(s, lat),
                    rng.Chance(0.5f) ? C(0.5f, 0.62f, 0.3f)
                        : C(0.62f, 0.58f, 0.36f));
            }
            // parallel roads both sides, with dashed centre lines.
            // Road edges stay clear of barriers and building facades.
            for (int side = 0; side < 2; side++)
            {
                float lat = (side == 0 ? TokaidoRoute.RoadSouthLateral
                    : TokaidoRoute.RoadNorthLateral) +
                    TokaidoRoute.ShiftAt(s + 20f);
                if (side == 1 && !NorthSideClear(s + 20f)) continue;
                if (side == 1 && NearStation(s + 20f, 60f)) continue;
                float roadExtS, roadExtN;
                TokaidoRoute.StationExtentAt(s + 20f,
                    out roadExtS, out roadExtN);
                if (side == 0 && roadExtS > lat - 4.2f) continue;
                if (side == 1 && roadExtN < lat + 4.2f) continue;
                Vector3 ra = TokaidoRoute.GroundPos(s, lat);
                Vector3 rb = TokaidoRoute.GroundPos(s + 40f, lat);
                ra.y += 0.05f; rb.y += 0.05f;
                matte.SetTexture(TokaidoMeshBuilder.TexAsphalt);
                matte.Ribbon(ra, rb, 7.5f, 0f, C(0.34f, 0.34f, 0.36f));
                matte.SetTexture(TokaidoMeshBuilder.TexPlain);
                matte.Ribbon(ra, rb, 0.25f, 0.03f, C(0.85f, 0.85f, 0.8f));
                matte.SetTexture(TokaidoMeshBuilder.TexConcrete);
                float plat = lat + (side == 0 ? 5f : -5f);
                Vector3 pa = TokaidoRoute.GroundPos(s, plat);
                Vector3 pb = TokaidoRoute.GroundPos(s + 40f, plat);
                pa.y += 0.09f; pb.y += 0.09f;
                matte.Ribbon(pa, pb, 2.4f, 0f, C(0.62f, 0.62f, 0.6f));
            }
        }
        matte.SetTexture(TokaidoMeshBuilder.TexGround);
        // city-block ground patches between roads and buildings
        for (int side = 0; side < 2; side++)
        {
            float sign = side == 0 ? 1f : -1f;
            for (float s = s0; s < s1; s += 48f)
            {
                if (NearRiver(s + 24f, 20f)) continue;
                if (side == 1 && !NorthSideClear(s + 24f)) continue;
                float lat = sign * rng.Range(40f, 50f);
                Vector3 a = TokaidoRoute.GroundPos(s, lat); a.y += 0.03f;
                Vector3 b = TokaidoRoute.GroundPos(s + 48f, lat);
                b.y += 0.03f;
                Color patch = rng.Chance(0.3f) ? C(0.4f, 0.52f, 0.34f)
                    : rng.Chance(0.5f) ? C(0.5f, 0.5f, 0.5f)
                    : C(0.56f, 0.54f, 0.5f);
                matte.Ribbon(a, b, rng.Range(14f, 22f), 0f,
                    TokaidoRoute.Shade(patch, rng.Range(0.94f, 1.04f)));
            }
        }
        // street lamps along the south road and utility poles on the
        // north side, both well clear of the vehicle gauge
        matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
        for (float s = Math.Max(s0, (float)Math.Ceiling(s0 / 50f) * 50f);
             s < s1; s += 50f)
        {
            if (NearRiver(s, 15f)) continue;
            Vector3 lamp = TokaidoRoute.GroundPos(s,
                TokaidoRoute.RoadSouthLateral + 4.6f);
            float lampYaw = TokaidoRoute.YawAt(s, 0f);
            matte.Box(new Vector3(lamp.x, lamp.y + 4.5f, lamp.z),
                new Vector3(0.22f, 9f, 0.22f), lampYaw, C(0.42f, 0.44f, 0.46f));
            Vector3 arm = Offset(lamp, lampYaw, -1.6f, 8.9f, 0f);
            matte.Box(arm, new Vector3(3.2f, 0.18f, 0.18f), lampYaw,
                C(0.42f, 0.44f, 0.46f));
            Vector3 head = Offset(lamp, lampYaw, -3.1f, 8.75f, 0f);
            emissive.SetTexture(TokaidoMeshBuilder.TexPlain);
            emissive.Box(head, new Vector3(0.9f, 0.22f, 0.5f), lampYaw,
                C(1f, 0.93f, 0.78f));
            // guardrail posts between road and buildings
            Vector3 rail = TokaidoRoute.GroundPos(s + 25f,
                TokaidoRoute.RoadSouthLateral + 4.2f);
            matte.Box(new Vector3(rail.x, rail.y + 0.55f, rail.z),
                new Vector3(0.14f, 0.5f, 50f), lampYaw,
                C(0.78f, 0.8f, 0.82f));
            if (NorthSideClear(s) && !NearStation(s, 80f))
            {
                Vector3 pole = TokaidoRoute.GroundPos(s + 25f,
                    TokaidoRoute.RoadNorthLateral - 5.2f);
                matte.Box(new Vector3(pole.x, pole.y + 5.5f, pole.z),
                    new Vector3(0.34f, 11f, 0.34f), lampYaw,
                    C(0.4f, 0.36f, 0.32f));
                matte.Box(new Vector3(pole.x, pole.y + 10.2f, pole.z),
                    new Vector3(2.6f, 0.16f, 0.16f), lampYaw,
                    C(0.4f, 0.36f, 0.32f));
            }
        }
        // v1.6: real crossings come from map data; the random
        // overbridge is only a fallback when no map data is present
        float cs = s0 + 60f + rng.Range(0f, 280f);
        if (!TokaidoMapData.HasData && !TokaidoRoute.IsLoop &&
            !NearRiver(cs, 30f) && !NearStation(cs, 220f) &&
            rng.Chance(0.6f))
        {
            Vector3 c = TokaidoRoute.Pos(cs, -5f);
            float yaw = TokaidoRoute.YawAt(cs, 0f);
            float deckY = c.y + 7.6f;
            matte.SetTexture(TokaidoMeshBuilder.TexConcrete);
            matte.Box(new Vector3(c.x, deckY, c.z),
                new Vector3(96f, 0.7f, 8.5f), yaw, C(0.55f, 0.56f, 0.58f));
            for (int side = 0; side < 2; side++)
            {
                float lat = side == 0 ? 34f : -38f;
                Vector3 pier = TokaidoRoute.GroundPos(cs, lat);
                float pierH = Math.Max(1f, deckY - pier.y);
                matte.Box(new Vector3(pier.x, pier.y + pierH * 0.5f,
                    pier.z), new Vector3(1.6f, pierH, 1.6f), yaw,
                    C(0.5f, 0.5f, 0.52f));
                // approach embankment beyond the pier
                Vector3 app = TokaidoRoute.GroundPos(cs,
                    lat + (side == 0 ? 26f : -26f));
                float appH = Math.Max(1f, deckY - app.y);
                matte.Box(new Vector3(app.x, app.y + appH * 0.32f, app.z),
                    new Vector3(52f, appH * 0.64f, 8.5f), yaw,
                    C(0.48f, 0.52f, 0.4f));
            }
        }
        // sea / port water south of the Kobe end, clear of buildings
        if (!TokaidoRoute.IsLoop && s0 > 72500f)
        {
            water.SetTexture(TokaidoMeshBuilder.TexWater);
            Vector3 a = TokaidoRoute.GroundPos(s0, 245f); a.y = -1.2f;
            Vector3 b = TokaidoRoute.GroundPos(s1, 245f); b.y = -1.2f;
            water.Ribbon(a, b, 190f, 0f, C(0.12f, 0.32f, 0.48f));
        }
    }

    // v1.10 structure-form separation: viaduct (deck + piers +
    // parapet, open underneath), embankment (grassed trapezoid
    // slopes + toe ditch, no piers), cutting/掘割 (retaining walls
    // rising above the railhead), ground (flat formation only),
    // river bridge. The form comes from OSM/DEM section data
    // (TokaidoMapData.StructureFormAt); transitions get an abutment.
    private void BuildTrackBed(TokaidoMeshBuilder matte, float s0, float s1)
    {
        bool loop = TokaidoRoute.IsLoop;
        for (float s = s0; s < s1; s += 25f)
        {
            float mid = s + 12.5f;
            float southEdge, northEdge;
            TokaidoRoute.StationExtentAt(mid, out southEdge, out northEdge);
            float bedCentre = (southEdge + northEdge) * 0.5f;
            float bedWidth = southEdge - northEdge;
            float elev = TokaidoRoute.Elevation(mid);
            float ground = TokaidoRoute.TerrainHeight(mid, 0f);
            float structure = elev - ground;
            float yaw = TokaidoRoute.YawAt(mid, 0f);
            Vector3 c = TokaidoRoute.Pos(mid, bedCentre);
            int form = TokaidoMapData.StructureFormAt(mid);
            bool river = NearRiver(mid, 6f);
            if (river)
            {
                // bridge deck + girders outside the vehicle gauge +
                // piers down to the riverbed terrain
                matte.SetTexture(TokaidoMeshBuilder.TexConcrete);
                matte.Box(new Vector3(c.x, elev - 0.9f, c.z),
                    new Vector3(bedWidth, 1.1f, 25.4f), yaw,
                    C(0.48f, 0.5f, 0.52f));
                for (int side = 0; side < 2; side++)
                {
                    float lat = side == 0 ? southEdge - 0.4f
                        : northEdge + 0.4f;
                    Vector3 g = TokaidoRoute.Pos(mid, lat);
                    matte.Box(new Vector3(g.x, elev + 0.7f, g.z),
                        new Vector3(0.5f, 2.2f, 25.4f), yaw,
                        C(0.3f, 0.42f, 0.46f));
                    Vector3 t1 = TokaidoRoute.Pos(s, lat);
                    Vector3 t2 = TokaidoRoute.Pos(s + 25f, lat);
                    matte.Beam(new Vector3(t1.x, elev + 0.2f, t1.z),
                        new Vector3(t2.x, elev + 2.6f, t2.z), 0.28f,
                        C(0.3f, 0.42f, 0.46f));
                    matte.Beam(new Vector3(t1.x, elev + 2.6f, t1.z),
                        new Vector3(t2.x, elev + 0.2f, t2.z), 0.28f,
                        C(0.3f, 0.42f, 0.46f));
                    matte.Beam(new Vector3(t1.x, elev + 2.6f, t1.z),
                        new Vector3(t2.x, elev + 2.6f, t2.z), 0.24f,
                        C(0.3f, 0.42f, 0.46f));
                }
                if (((int)(s / 25f)) % 3 == 0)
                {
                    float pierTop = elev - 1.4f;
                    float pierBase = ground - 2.5f;
                    matte.Box(new Vector3(c.x,
                        (pierTop + pierBase) * 0.5f, c.z),
                        new Vector3(bedWidth * 0.8f,
                            Math.Max(1f, pierTop - pierBase), 3f), yaw,
                        C(0.56f, 0.56f, 0.55f));
                }
            }
            else if (form == 1)
            {
                // viaduct: concrete deck, noise-barrier parapets,
                // piers + crossbeam every 50 m, open underneath so
                // roads and buildings pass below. No fill.
                matte.SetTexture(TokaidoMeshBuilder.TexConcrete);
                matte.Box(new Vector3(c.x, elev - 1.0f, c.z),
                    new Vector3(bedWidth, 1.3f, 25.4f), yaw,
                    C(0.6f, 0.6f, 0.59f));
                for (int side = 0; side < 2; side++)
                {
                    float lat = side == 0 ? southEdge - 0.2f
                        : northEdge + 0.2f;
                    Vector3 e = TokaidoRoute.Pos(mid, lat);
                    matte.Box(new Vector3(e.x, elev + 0.55f, e.z),
                        new Vector3(0.4f, 1.7f, 25.4f), yaw,
                        C(0.66f, 0.67f, 0.65f));
                    matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
                    matte.Box(new Vector3(e.x, elev + 1.55f, e.z),
                        new Vector3(0.18f, 0.5f, 25.4f), yaw,
                        C(0.52f, 0.6f, 0.58f));
                    matte.SetTexture(TokaidoMeshBuilder.TexConcrete);
                }
                if (((int)(s / 25f)) % 2 == 0 && structure > 1.8f)
                {
                    float pierTop = elev - 1.5f;
                    float pierH = Math.Max(1f, pierTop - ground);
                    if (loop || bedWidth < 16f)
                    {
                        Vector3 p = TokaidoRoute.GroundPos(mid,
                            bedCentre);
                        matte.Box(new Vector3(p.x, ground + pierH * 0.5f,
                            p.z), new Vector3(2.2f, pierH, 2.2f), yaw,
                            C(0.58f, 0.58f, 0.57f));
                    }
                    else
                    {
                        for (int side = 0; side < 2; side++)
                        {
                            float lat = bedCentre +
                                (side == 0 ? bedWidth * 0.28f
                                           : -bedWidth * 0.28f);
                            Vector3 p = TokaidoRoute.GroundPos(mid, lat);
                            matte.Box(new Vector3(p.x,
                                ground + pierH * 0.5f, p.z),
                                new Vector3(2.4f, pierH, 2.4f), yaw,
                                C(0.58f, 0.58f, 0.57f));
                        }
                    }
                    matte.Box(new Vector3(c.x, elev - 1.9f, c.z),
                        new Vector3(bedWidth - 0.4f, 1.1f, 2.6f), yaw,
                        C(0.58f, 0.58f, 0.57f));
                }
            }
            else if (form == 3)
            {
                // cutting / 掘割: formation below ground, concrete
                // retaining walls rising past the railhead with a
                // coping + fence on top, grass slope above where the
                // wall is low. No piers, no fill above formation.
                float formTop = elev - 0.42f;
                matte.SetTexture(TokaidoMeshBuilder.TexGround);
                Vector3 fa = TokaidoRoute.Pos(s, bedCentre);
                Vector3 fb = TokaidoRoute.Pos(s + 25f, bedCentre);
                fa.y = formTop; fb.y = formTop;
                matte.Ribbon(fa, fb, bedWidth + 1.2f, 0f,
                    C(0.46f, 0.47f, 0.42f));
                float wallTop = Math.Max(ground + 0.4f, elev + 1.2f);
                for (int side = 0; side < 2; side++)
                {
                    float lat = side == 0 ? southEdge + 0.4f
                        : northEdge - 0.4f;
                    Vector3 e = TokaidoRoute.Pos(mid, lat);
                    float wallH = Math.Max(1f, wallTop - formTop);
                    matte.SetTexture(TokaidoMeshBuilder.TexConcrete);
                    matte.Box(new Vector3(e.x, formTop + wallH * 0.5f,
                        e.z), new Vector3(0.7f, wallH, 25.4f), yaw,
                        C(0.56f, 0.55f, 0.52f));
                    matte.Box(new Vector3(e.x, wallTop + 0.12f, e.z),
                        new Vector3(1.1f, 0.24f, 25.4f), yaw,
                        C(0.62f, 0.62f, 0.6f));
                    matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
                    matte.Box(new Vector3(e.x, wallTop + 0.75f, e.z),
                        new Vector3(0.1f, 1.1f, 25.4f), yaw,
                        C(0.48f, 0.54f, 0.52f));
                    // grass slope from wall top out to terrain
                    float latOut = lat + (side == 0 ? 5f : -5f);
                    Vector3 i0 = TokaidoRoute.Pos(s, lat);
                    Vector3 i1 = TokaidoRoute.Pos(s + 25f, lat);
                    Vector3 o0 = TokaidoRoute.GroundPos(s, latOut);
                    Vector3 o1 = TokaidoRoute.GroundPos(s + 25f, latOut);
                    i0.y = wallTop; i1.y = wallTop;
                    o0.y = Math.Max(o0.y, wallTop - 0.3f);
                    o1.y = Math.Max(o1.y, wallTop - 0.3f);
                    matte.SetTexture(TokaidoMeshBuilder.TexGround);
                    if (side == 0)
                        matte.QuadPublic(i0, o0, o1, i1,
                            C(0.42f, 0.54f, 0.34f));
                    else
                        matte.QuadPublic(o0, i0, i1, o1,
                            C(0.42f, 0.54f, 0.34f));
                }
            }
            else if (form == 2)
            {
                // embankment: grassed trapezoid fill, slope run
                // grows with height, toe drainage ditch, fence on
                // the crest edge. No piers, no vertical box sides.
                float formTop = elev - 0.42f;
                float embH = Math.Max(0.5f, formTop - ground);
                matte.SetTexture(TokaidoMeshBuilder.TexGround);
                Vector3 fa = TokaidoRoute.Pos(s, bedCentre);
                Vector3 fb = TokaidoRoute.Pos(s + 25f, bedCentre);
                fa.y = formTop; fb.y = formTop;
                matte.Ribbon(fa, fb, bedWidth + 0.8f, 0f,
                    C(0.48f, 0.52f, 0.38f));
                float run = 2.5f + embH * 1.35f;
                for (int side = 0; side < 2; side++)
                {
                    float latIn = side == 0 ? southEdge : northEdge;
                    float latOut = latIn + (side == 0 ? run : -run);
                    Vector3 i0 = TokaidoRoute.Pos(s, latIn);
                    Vector3 i1 = TokaidoRoute.Pos(s + 25f, latIn);
                    Vector3 o0 = TokaidoRoute.GroundPos(s, latOut);
                    Vector3 o1 = TokaidoRoute.GroundPos(s + 25f, latOut);
                    i0.y = formTop; i1.y = formTop;
                    o0.y = Math.Min(o0.y, ground) - 0.6f;
                    o1.y = Math.Min(o1.y, ground) - 0.6f;
                    matte.SetTexture(TokaidoMeshBuilder.TexGround);
                    if (side == 0)
                        matte.QuadPublic(i0, o0, o1, i1,
                            C(0.4f, 0.53f, 0.33f));
                    else
                        matte.QuadPublic(o0, i0, i1, o1,
                            C(0.4f, 0.53f, 0.33f));
                    // toe ditch + crest fence
                    Vector3 da = TokaidoRoute.GroundPos(s, latOut);
                    Vector3 db = TokaidoRoute.GroundPos(s + 25f, latOut);
                    da.y = ground + 0.04f; db.y = ground + 0.04f;
                    matte.SetTexture(TokaidoMeshBuilder.TexConcrete);
                    matte.Ribbon(da, db, 1.1f, 0f, C(0.5f, 0.52f, 0.5f));
                    Vector3 fe = TokaidoRoute.Pos(mid, latIn);
                    matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
                    matte.Box(new Vector3(fe.x, elev + 0.55f, fe.z),
                        new Vector3(0.1f, 1.1f, 25.4f), yaw,
                        C(0.5f, 0.55f, 0.53f));
                    // retaining wall only where fill is tall/urban
                    if (embH > 5.5f)
                    {
                        float wLat = latIn + (side == 0 ? 1.6f : -1.6f);
                        Vector3 w = TokaidoRoute.Pos(mid, wLat);
                        float wH = embH * 0.55f;
                        matte.SetTexture(TokaidoMeshBuilder.TexConcrete);
                        matte.Box(new Vector3(w.x,
                            ground + wH * 0.5f, w.z),
                            new Vector3(0.7f, wH, 25.4f), yaw,
                            C(0.55f, 0.54f, 0.5f));
                    }
                }
            }
            else
            {
                // ground level: flat gravel formation + side ditches
                float formTop = elev - 0.42f;
                matte.SetTexture(TokaidoMeshBuilder.TexGround);
                Vector3 fa = TokaidoRoute.Pos(s, bedCentre);
                Vector3 fb = TokaidoRoute.Pos(s + 25f, bedCentre);
                fa.y = formTop; fb.y = formTop;
                matte.Ribbon(fa, fb, bedWidth + 2.4f, 0f,
                    C(0.5f, 0.5f, 0.44f));
                for (int side = 0; side < 2; side++)
                {
                    float lat = side == 0 ? southEdge + 1.6f
                        : northEdge - 1.6f;
                    Vector3 da = TokaidoRoute.Pos(s, lat);
                    Vector3 db = TokaidoRoute.Pos(s + 25f, lat);
                    da.y = formTop - 0.25f; db.y = formTop - 0.25f;
                    matte.SetTexture(TokaidoMeshBuilder.TexConcrete);
                    matte.Ribbon(da, db, 1f, 0f, C(0.52f, 0.53f, 0.5f));
                }
            }
            // abutment where the structure form changes
            if (!river && s > s0 &&
                TokaidoMapData.StructureFormAt(mid - 25f) != form)
            {
                matte.SetTexture(TokaidoMeshBuilder.TexConcrete);
                Vector3 ab = TokaidoRoute.Pos(s, bedCentre);
                float abTop = elev - 0.4f;
                float abH = Math.Max(1.2f, abTop - ground + 0.6f);
                matte.Box(new Vector3(ab.x, abTop - abH * 0.5f, ab.z),
                    new Vector3(bedWidth + 1.6f, abH, 2.2f), yaw,
                    C(0.57f, 0.56f, 0.54f));
            }
            // separate freight bed where the bypass swings away
            float bypass = TokaidoRoute.FreightBypass(mid);
            if (bypass < -40f)
            {
                Vector3 fc = TokaidoRoute.Pos(mid, bypass - 18.8f);
                matte.Box(new Vector3(fc.x, elev - 1.0f, fc.z),
                    new Vector3(13f, 1.3f, 25.4f), yaw, C(0.58f, 0.58f, 0.57f));
                if (((int)(s / 25f)) % 2 == 0)
                {
                    Vector3 p = TokaidoRoute.GroundPos(mid, bypass - 18.8f);
                    float pierTop = elev - 1.5f;
                    float pierH = Math.Max(1f, pierTop - p.y);
                    matte.Box(new Vector3(p.x, p.y + pierH * 0.5f, p.z),
                        new Vector3(2.4f, pierH, 2.4f), yaw,
                        C(0.56f, 0.56f, 0.55f));
                }
            }
        }
    }

    private void BuildTracks(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder shiny, float s0, float s1)
    {
        shiny.SetTexture(TokaidoMeshBuilder.TexPlain);
        float[] offsets = TokaidoRoute.AllTrackOffsets;
        for (int t = 0; t < offsets.Length; t++)
        {
            bool freight = t >= 4;
            for (float s = s0; s < s1; s += 20f)
            {
                float latA = TokaidoRoute.TrackLateralAt(t, s) +
                    (freight ? TokaidoRoute.FreightBypass(s) : 0f);
                float latB = TokaidoRoute.TrackLateralAt(t, s + 20f) +
                    (freight ? TokaidoRoute.FreightBypass(s + 20f) : 0f);
                Vector3 a = TokaidoRoute.Pos(s, latA);
                Vector3 b = TokaidoRoute.Pos(s + 20f, latB);
                a.y += TokaidoRoute.TrackHeightAt(t, s);
                b.y += TokaidoRoute.TrackHeightAt(t, s + 20f);
                float cant = TokaidoRoute.CantRollDeg(s + 10f);
                // v1.6 track bed: ballast crown with sleeper bands
                // baked into the texture (u across, v along at real
                // 0.65 m sleeper pitch), plus sloped shoulders
                matte.SetTexture(TokaidoMeshBuilder.TexBallast);
                matte.RibbonUv(a, b, 3.9f, -0.2f,
                    freight ? C(0.62f, 0.58f, 0.52f)
                            : C(0.78f, 0.76f, 0.72f),
                    cant, s / 0.65f, (s + 20f) / 0.65f);
                for (int sh = 0; sh < 2; sh++)
                {
                    float sign = sh == 0 ? 1f : -1f;
                    Vector3 ia = TokaidoRoute.Pos(s, latA + sign * 1.95f);
                    Vector3 ib = TokaidoRoute.Pos(s + 20f, latB + sign * 1.95f);
                    Vector3 oa = TokaidoRoute.Pos(s, latA + sign * 2.6f);
                    Vector3 ob = TokaidoRoute.Pos(s + 20f, latB + sign * 2.6f);
                    ia.y -= 0.2f; ib.y -= 0.2f; oa.y -= 0.48f; ob.y -= 0.48f;
                    if (sh == 0)
                        matte.QuadPublic(ia, oa, ob, ib, C(0.5f, 0.48f, 0.44f));
                    else
                        matte.QuadPublic(oa, ia, ib, ob, C(0.5f, 0.48f, 0.44f));
                }
                // cable trough along the outer side of each pair
                if (t == 1 || t == 3 || t == 5)
                {
                    float troughLat = t == 1 ? 4.9f : t == 3 ? -4.9f : -2.9f;
                    Vector3 ta = TokaidoRoute.Pos(s, latA + troughLat);
                    Vector3 tb = TokaidoRoute.Pos(s + 20f, latB + troughLat);
                    matte.SetTexture(TokaidoMeshBuilder.TexConcrete);
                    matte.Ribbon(ta, tb, 0.45f, -0.3f, C(0.6f, 0.6f, 0.58f));
                }
                for (int r = 0; r < 2; r++)
                {
                    float off = r == 0 ? -0.72f : 0.72f;
                    Vector3 ra = TokaidoRoute.Pos(s, latA + off);
                    Vector3 rb = TokaidoRoute.Pos(s + 20f, latB + off);
                    ra.y += TokaidoRoute.CantHeight(s, off) +
                        TokaidoRoute.TrackHeightAt(t, s);
                    rb.y += TokaidoRoute.CantHeight(s + 20f, off) +
                        TokaidoRoute.TrackHeightAt(t, s + 20f);
                    shiny.Ribbon(ra, rb, 0.11f, 0.06f, C(0.86f, 0.89f, 0.92f));
                    // rusty rail web as a vertical band + foot
                    matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
                    matte.RibbonVertical(ra, rb, 0.15f, -0.03f,
                        C(0.42f, 0.3f, 0.22f));
                    matte.Ribbon(ra, rb, 0.17f, -0.11f, C(0.36f, 0.27f, 0.2f));
                }
            }
            // sleepers (concrete on passenger lines, wood on freight)
            matte.SetTexture(freight
                ? TokaidoMeshBuilder.TexWood
                : TokaidoMeshBuilder.TexConcrete);
            for (float s = s0; s < s1; s += 3.25f)
            {
                float lat = TokaidoRoute.TrackLateralAt(t, s) +
                    (freight ? TokaidoRoute.FreightBypass(s) : 0f);
                Vector3 p = TokaidoRoute.Pos(s, lat);
                p.y += TokaidoRoute.TrackHeightAt(t, s);
                matte.Box(new Vector3(p.x, p.y - 0.1f, p.z),
                    new Vector3(2.5f, 0.14f, 0.62f),
                    TokaidoRoute.YawAt(s, lat),
                    -TokaidoRoute.PitchDegAt(s),
                    TokaidoRoute.CantRollDeg(s),
                    freight ? C(0.3f, 0.25f, 0.2f) : C(0.34f, 0.33f, 0.32f),
                    true);
            }
        }
        // v1.9 extra station tracks (through / passing / centre /
        // turnback / siding) from the researched layouts, tapering
        // into the nearest running line at the station throats
        // (turnouts), plus crossovers beyond the platform ends.
        for (int i = 0; i < TokaidoRoute.Stations.Length; i++)
        {
            float ss = TokaidoRoute.Stations[i].S;
            var layout = TokaidoRoute.LayoutFor(i);
            if (layout == null || layout.ExtraTracks == null) continue;
            if (ss + 340f < s0 || ss - 340f >= s1) continue;
            for (int e = 0; e < layout.ExtraTracks.Length; e++)
            {
                float extraLat = layout.ExtraTracks[e] +
                    TokaidoRoute.StationShift(i);
                // merge target: nearest running-line lateral
                float mergeLat = offsets[0];
                float bestDist = 1e9f;
                for (int t2 = 0; t2 < offsets.Length; t2++)
                {
                    float cand = TokaidoRoute.TrackLateralAt(t2, ss);
                    float dd = Math.Abs(cand - extraLat);
                    if (dd < bestDist) { bestDist = dd; mergeLat = cand; }
                }
                if (Math.Abs(layout.ExtraTracks[e]) < 0.1f)
                    mergeLat = TokaidoRoute.IsLoop ? -12f
                        : TokaidoRoute.ShiftAt(ss);
                for (float s = Math.Max(s0, ss - 300f);
                     s < Math.Min(s1, ss + 300f); s += 15f)
                {
                    Func<float, float> latAt = delegate(float x)
                    {
                        float f = TokaidoRoute.StationZoneFactor(x, ss);
                        return TokaidoRoute.Lerp(mergeLat, extraLat, f);
                    };
                    float latA = latAt(s), latB = latAt(s + 15f);
                    Vector3 a = TokaidoRoute.Pos(s, latA);
                    Vector3 b = TokaidoRoute.Pos(s + 15f, latB);
                    matte.SetTexture(TokaidoMeshBuilder.TexBallast);
                    matte.RibbonUv(a, b, 3.9f, -0.2f,
                        C(0.72f, 0.7f, 0.66f),
                        TokaidoRoute.CantRollDeg(s + 7f),
                        s / 0.65f, (s + 15f) / 0.65f);
                    for (int r = 0; r < 2; r++)
                    {
                        float off = r == 0 ? -0.72f : 0.72f;
                        Vector3 ra = TokaidoRoute.Pos(s, latA + off);
                        Vector3 rb = TokaidoRoute.Pos(s + 15f, latB + off);
                        shiny.Ribbon(ra, rb, 0.11f, 0.06f,
                            C(0.86f, 0.89f, 0.92f));
                        matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
                        matte.RibbonVertical(ra, rb, 0.15f, -0.03f,
                            C(0.42f, 0.3f, 0.22f));
                    }
                    // contact wire over the extra track
                    matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
                    Vector3 wa = TokaidoRoute.Pos(s, latA);
                    Vector3 wb = TokaidoRoute.Pos(s + 15f, latB);
                    matte.RibbonVertical(wa, wb, 0.07f,
                        TokaidoRoute.WireHeight, C(0.16f, 0.16f, 0.17f));
                }
                // sleepers on the extra track
                matte.SetTexture(TokaidoMeshBuilder.TexConcrete);
                for (float s = Math.Max(s0, ss - 290f);
                     s < Math.Min(s1, ss + 290f); s += 3.25f)
                {
                    float f = TokaidoRoute.StationZoneFactor(s, ss);
                    float lat = TokaidoRoute.Lerp(mergeLat, extraLat, f);
                    Vector3 pp = TokaidoRoute.Pos(s, lat);
                    matte.Box(new Vector3(pp.x, pp.y - 0.1f, pp.z),
                        new Vector3(2.5f, 0.14f, 0.62f),
                        TokaidoRoute.YawAt(s, lat),
                        -TokaidoRoute.PitchDegAt(s),
                        TokaidoRoute.CantRollDeg(s),
                        C(0.34f, 0.33f, 0.32f), true);
                }
            }
        }
        // crossovers near stations, beyond the platform ends so they
        // never cut through a platform (Tokaido inner<->outer; loop
        // inner<->outer scissors at layout stations with extra tracks)
        for (int i = 0; i < TokaidoRoute.Stations.Length; i++)
        {
            float ss = TokaidoRoute.Stations[i].S;
            var layout2 = TokaidoRoute.LayoutFor(i);
            bool hasExtra = layout2 != null &&
                layout2.ExtraTracks != null &&
                layout2.ExtraTracks.Length > 0;
            if (!hasExtra && TokaidoRoute.Stations[i].Urban < 2) continue;
            for (int side = 0; side < 2; side++)
            {
                float from, to;
                if (TokaidoRoute.IsLoop)
                {
                    if (side == 1) continue;
                    from = TokaidoRoute.TrackLateralAt(0, ss);
                    to = TokaidoRoute.TrackLateralAt(1, ss);
                }
                else
                {
                    float sh = TokaidoRoute.ShiftAt(ss);
                    from = (side == 0 ? TokaidoRoute.DownInner
                        : TokaidoRoute.UpInner) + sh;
                    to = (side == 0 ? TokaidoRoute.DownOuter
                        : TokaidoRoute.UpOuter) + sh;
                }
                for (int k = 0; k < 2; k++)
                {
                    float startS = ss + (k == 0 ? -240f : 150f);
                    if (startS + 90f < s0 || startS >= s1) continue;
                    for (int step = 0; step < 6; step++)
                    {
                        float t0 = step / 6f, t1 = (step + 1) / 6f;
                        float lat0 = TokaidoRoute.Lerp(from, to,
                            TokaidoRoute.Smooth01(t0));
                        float lat1 = TokaidoRoute.Lerp(from, to,
                            TokaidoRoute.Smooth01(t1));
                        Vector3 a = TokaidoRoute.Pos(startS + t0 * 90f, lat0);
                        Vector3 b = TokaidoRoute.Pos(startS + t1 * 90f, lat1);
                        float xc = TokaidoRoute.CantRollDeg(startS + t0 * 90f);
                        shiny.Ribbon(a, b, 1.5f, 0.03f, C(0.7f, 0.73f, 0.76f), xc);
                        matte.SetTexture(TokaidoMeshBuilder.TexBallast);
                        matte.Ribbon(a, b, 3.6f, -0.16f, C(0.42f, 0.4f, 0.38f), xc);
                    }
                }
            }
        }
    }

    private void BuildCatenary(TokaidoMeshBuilder matte, float s0, float s1)
    {
        matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
        float[] offsets = TokaidoRoute.AllTrackOffsets;
        for (int t = 0; t < offsets.Length; t++)
        {
            bool freight = t >= 4;
            for (float s = s0; s < s1; s += 25f)
            {
                float latA = TokaidoRoute.TrackLateralAt(t, s) +
                    (freight ? TokaidoRoute.FreightBypass(s) : 0f);
                float latB = TokaidoRoute.TrackLateralAt(t, s + 25f) +
                    (freight ? TokaidoRoute.FreightBypass(s + 25f) : 0f);
                Vector3 a = TokaidoRoute.Pos(s, latA);
                Vector3 b = TokaidoRoute.Pos(s + 25f, latB);
                // v1.6: vertical bands so wires are visible from
                // below (horizontal ribbons were culled), with
                // stagger zigzag and messenger sag
                float stagA = ((int)(s / 50f) % 2 == 0) ? 0.2f : -0.2f;
                Vector3 wa = TokaidoRoute.Pos(s, latA + stagA);
                Vector3 wb = TokaidoRoute.Pos(s + 25f, latB - stagA);
                matte.RibbonVertical(wa, wb, 0.07f,
                    TokaidoRoute.WireHeight, C(0.16f, 0.16f, 0.17f));
                Vector3 ma = TokaidoRoute.Pos(s, latA);
                Vector3 mm = TokaidoRoute.Pos(s + 12.5f,
                    (latA + latB) * 0.5f);
                Vector3 mb = TokaidoRoute.Pos(s + 25f, latB);
                matte.RibbonVertical(ma, mm, 0.06f,
                    TokaidoRoute.WireHeight + 0.62f, C(0.2f, 0.2f, 0.21f));
                matte.RibbonVertical(mm, mb, 0.06f,
                    TokaidoRoute.WireHeight + 0.62f, C(0.2f, 0.2f, 0.21f));
                // droppers between messenger and contact wire
                for (int h = 1; h < 4; h++)
                {
                    float hs = s + h * 6.25f;
                    float hLat = TokaidoRoute.TrackLateralAt(t, hs) +
                        (freight ? TokaidoRoute.FreightBypass(hs) : 0f);
                    Vector3 hp = TokaidoRoute.Pos(hs, hLat);
                    matte.Beam(
                        new Vector3(hp.x, hp.y + TokaidoRoute.WireHeight + 0.8f, hp.z),
                        new Vector3(hp.x, hp.y + TokaidoRoute.WireHeight, hp.z),
                        0.035f, C(0.25f, 0.25f, 0.26f));
                }
            }
        }
        // portal gantries every 50 m; posts outside the vehicle gauge.
        // Where the freight line bypasses Osaka it gets its own portals.
        for (float s = Math.Max(s0, (float)Math.Ceiling(s0 / 50f) * 50f);
             s < s1; s += 50f)
        {
            if (InRiverSpan(s)) continue; // truss carries the wires
            float yaw = TokaidoRoute.YawAt(s, 0f);
            float bypass = TokaidoRoute.FreightBypass(s);
            // portal steel varies by section (galvanised / painted /
            // weathered) so the rhythm is not identical everywhere
            int section = (int)(s / 4000f) % 3;
            Color steel = section == 0 ? C(0.42f, 0.45f, 0.48f)
                : section == 1 ? C(0.36f, 0.44f, 0.42f)
                : C(0.5f, 0.46f, 0.42f);
            float extS, extN;
            TokaidoRoute.StationExtentAt(s, out extS, out extN);
            float portalSouth = Math.Max(
                TokaidoRoute.PortalSouthLateral, extS + 0.6f);
            float portalNorth = Math.Min(
                TokaidoRoute.PortalNorthLateral, extN - 0.6f);
            if (TokaidoRoute.IsLoop)
            {
                BuildPortal(matte, s, yaw, portalSouth, portalNorth,
                    steel, new[] { 0, 1 });
            }
            else if (bypass < -40f)
            {
                BuildPortal(matte, s, yaw, portalSouth,
                    -14.8f, steel, new[] { 0, 1, 2, 3 });
                BuildPortal(matte, s, yaw, bypass - 13.2f, bypass - 24.8f,
                    steel, new[] { 4, 5 });
            }
            else
            {
                BuildPortal(matte, s, yaw, portalSouth, portalNorth,
                    steel, new[] { 0, 1, 2, 3, 4, 5 });
            }
        }
    }

    private void BuildPortal(TokaidoMeshBuilder matte, float s, float yaw,
        float southLat, float northLat, Color steel, int[] tracks)
    {
        float[] offsets = TokaidoRoute.AllTrackOffsets;
        Vector3 south = TokaidoRoute.Pos(s, southLat);
        Vector3 north = TokaidoRoute.Pos(s, northLat);
        matte.Box(new Vector3(south.x, south.y + 3.4f, south.z),
            new Vector3(0.4f, 6.8f, 0.4f), yaw, steel);
        matte.Box(new Vector3(north.x, north.y + 3.4f, north.z),
            new Vector3(0.4f, 6.8f, 0.4f), yaw, steel);
        Vector3 beamA = new Vector3(south.x, south.y + 6.7f, south.z);
        Vector3 beamB = new Vector3(north.x, north.y + 6.7f, north.z);
        matte.Beam(beamA, beamB, 0.32f, steel);
        matte.Beam(
            new Vector3(beamA.x, beamA.y - 0.85f, beamA.z),
            new Vector3(beamB.x, beamB.y - 0.85f, beamB.z), 0.2f, steel);
        // lattice diagonals between the two portal chords
        float span = Math.Abs(northLat - southLat);
        int braces = Math.Max(2, (int)(span / 6f));
        for (int i = 0; i < braces; i++)
        {
            float t0 = i / (float)braces, t1 = (i + 1) / (float)braces;
            Vector3 p0 = TokaidoRoute.Pos(s,
                TokaidoRoute.Lerp(southLat, northLat, t0));
            Vector3 p1 = TokaidoRoute.Pos(s,
                TokaidoRoute.Lerp(southLat, northLat, t1));
            matte.Beam(new Vector3(p0.x, p0.y + 5.85f, p0.z),
                new Vector3(p1.x, p1.y + 6.7f, p1.z), 0.09f, steel);
        }
        for (int i = 0; i < tracks.Length; i++)
        {
            int t = tracks[i];
            float lat = TokaidoRoute.TrackLateralAt(t, s) +
                (t >= 4 ? TokaidoRoute.FreightBypass(s) : 0f);
            Vector3 p = TokaidoRoute.Pos(s, lat);
            matte.Beam(new Vector3(p.x, p.y + 6.7f, p.z),
                new Vector3(p.x, p.y + TokaidoRoute.WireHeight + 0.05f, p.z),
                0.09f, steel);
        }
    }

    private void BuildBarriers(TokaidoMeshBuilder matte, float s0, float s1)
    {
        matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
        for (float s = s0; s < s1; s += 25f)
        {
            float mid = s + 12.5f;
            if (TokaidoRoute.UrbanAt(mid) < 2) continue;
            if (NearStation(mid, 150f) || NearRiver(mid, 10f)) continue;
            float yaw = TokaidoRoute.YawAt(mid, 0f);
            float barExtS, barExtN;
            TokaidoRoute.StationExtentAt(mid, out barExtS, out barExtN);
            for (int side = 0; side < 2; side++)
            {
                // station throats with extra tracks push the barrier
                // out instead of crossing the turnout taper (v1.9)
                float lat = side == 0
                    ? Math.Max(TokaidoRoute.BarrierSouthLateral,
                        barExtS + 0.3f)
                    : Math.Min(TokaidoRoute.BarrierNorthLateral,
                        barExtN - 0.3f);
                if (side == 1 && !NorthSideClear(mid)) continue;
                if (side == 1 && TokaidoRoute.FreightBypass(mid) < -40f)
                    continue;
                Vector3 p = TokaidoRoute.Pos(mid, lat);
                int bSection = (int)(mid / 3000f) % 4;
                Color panel = bSection == 0 ? C(0.72f, 0.76f, 0.72f)
                    : bSection == 1 ? C(0.68f, 0.72f, 0.78f)
                    : bSection == 2 ? C(0.76f, 0.72f, 0.64f)
                    : C(0.62f, 0.7f, 0.66f);
                float bH = bSection == 2 ? 2.9f : 2.3f;
                matte.Box(new Vector3(p.x, p.y + 0.2f + bH * 0.5f, p.z),
                    new Vector3(0.18f, bH, 25.4f), yaw,
                    side == 0 ? panel
                        : TokaidoRoute.Shade(panel, 0.92f));
                matte.Box(new Vector3(p.x, p.y + 0.28f + bH, p.z),
                    new Vector3(0.3f, 0.18f, 25.4f), yaw, C(0.5f, 0.54f, 0.52f));
                // posts every 25 m
                matte.Box(new Vector3(p.x, p.y + 0.2f + bH * 0.5f, p.z),
                    new Vector3(0.34f, bH + 0.15f, 0.34f), yaw,
                    C(0.44f, 0.47f, 0.48f));
            }
        }
    }

    private void BuildRivers(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder shiny, TokaidoMeshBuilder water,
        float s0, float s1)
    {
        for (int i = 0; i < TokaidoRoute.RiverKm.Length; i++)
        {
            float rs = TokaidoRoute.RiverKm[i] * TokaidoRoute.MetresPerKm;
            float width = TokaidoRoute.RiverWidths[i];
            if (rs < s0 || rs >= s1) continue; // built once, centre chunk
            Vector3 c = TokaidoRoute.GroundPos(rs, -40f);
            float yaw = TokaidoRoute.YawAt(rs, 0f);
            float waterY = TokaidoRoute.TerrainHeight(rs, 0f) - 1.6f;
            c.y = waterY;
            water.SetTexture(TokaidoMeshBuilder.TexWater);
            water.Box(new Vector3(c.x, waterY, c.z),
                new Vector3(1100f, 0.25f, width), yaw, C(0.14f, 0.36f, 0.52f));
            for (int side = 0; side < 2; side++)
            {
                float off = (width * 0.5f + 9f) * (side == 0 ? 1f : -1f);
                Vector3 bank = Offset(c, yaw, 0f, 0f, off);
                matte.SetTexture(TokaidoMeshBuilder.TexGround);
                matte.Box(new Vector3(bank.x, waterY + 0.55f, bank.z),
                    new Vector3(1100f, 1.1f, 16f), yaw, C(0.5f, 0.58f, 0.38f));
                Vector3 path = Offset(c, yaw, 0f, 0f, off * 0.86f);
                matte.SetTexture(TokaidoMeshBuilder.TexAsphalt);
                matte.Box(new Vector3(path.x, waterY + 1.15f, path.z),
                    new Vector3(1100f, 0.12f, 3.5f), yaw, C(0.68f, 0.66f, 0.6f));
            }
            // a parallel road bridge for the big rivers, clear of the line
            if (width > 100f && !TokaidoRoute.IsLoop)
            {
                Vector3 bc = TokaidoRoute.GroundPos(rs, 78f);
                float deckY = TokaidoRoute.Elevation(rs) - 1.5f;
                bc.y = deckY;
                matte.SetTexture(TokaidoMeshBuilder.TexAsphalt);
                matte.Box(new Vector3(bc.x, deckY, bc.z),
                    new Vector3(11f, 0.8f, width + 90f), yaw,
                    C(0.52f, 0.53f, 0.55f));
                for (int side = 0; side < 2; side++)
                {
                    Vector3 rail = Offset(bc, yaw, side == 0 ? 5.2f : -5.2f,
                        0.8f, 0f);
                    matte.Box(rail, new Vector3(0.3f, 1f, width + 90f), yaw,
                        C(0.7f, 0.72f, 0.74f));
                }
                for (int pierI = -1; pierI <= 1; pierI++)
                {
                    Vector3 pier = Offset(bc, yaw, 0f, 0f,
                        pierI * width * 0.3f);
                    float pierH = Math.Max(1f, deckY - waterY);
                    matte.Box(new Vector3(pier.x,
                        waterY + pierH * 0.5f, pier.z),
                        new Vector3(3f, pierH, 3f), yaw,
                        C(0.54f, 0.54f, 0.53f));
                }
            }
        }
    }

    private static readonly Color[] BuildingPalette =
    {
        C(0.78f, 0.74f, 0.68f), C(0.66f, 0.68f, 0.72f), C(0.82f, 0.78f, 0.72f),
        C(0.58f, 0.62f, 0.68f), C(0.76f, 0.66f, 0.56f), C(0.7f, 0.72f, 0.7f),
        C(0.62f, 0.58f, 0.54f), C(0.8f, 0.8f, 0.82f), C(0.54f, 0.6f, 0.66f),
        C(0.72f, 0.6f, 0.52f)
    };

    // Landmark towers: (km, lateral, height, palette index). Lateral is
    // in the second building row; random second-row buildings keep away.
    private static readonly float[,] Landmarks =
    {
        { 0.2f, 118f, 62f, 0 },   // Kyoto station building side
        { 0.4f, -122f, 48f, 1 },
        { 21.6f, 112f, 58f, 2 },  // Takatsuki
        { 39.0f, -128f, 72f, 3 }, // Shin-Osaka
        { 39.3f, 124f, 64f, 4 },
        { 42.8f, 118f, 118f, 5 }, // Umeda towers
        { 42.5f, -126f, 96f, 6 },
        { 43.2f, 138f, 132f, 7 },
        { 50.5f, 112f, 60f, 8 },  // Amagasaki
        { 58.2f, 108f, 54f, 9 },  // Nishinomiya
        { 62.0f, 106f, 48f, 0 },  // Ashiya
        { 73.4f, 114f, 92f, 1 },  // Sannomiya
        { 73.7f, -118f, 76f, 2 },
        { 75.9f, -112f, 68f, 3 }, // Kobe
    };

    private static bool NearLandmark(float s, float sign)
    {
        for (int i = 0; i < Landmarks.GetLength(0); i++)
        {
            if (Math.Sign(Landmarks[i, 1]) != (int)sign) continue;
            if (Math.Abs(Landmarks[i, 0] * 1000f - s) < 55f) return true;
        }
        return false;
    }

    private bool BuildBuildings(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder emissive, TokaidoMeshBuilder glass,
        TokaidoTrainModel.StructureBatchBuilder pack,
        TokaidoTrainModel.StructureBatchBuilder packFallback,
        TokaidoTrainModel.StructureBatchBuilder packAll,
        TokaidoBuildingData.PackStats packStats,
        float s0, float s1, ref TokaidoRoute.Rng rng)
    {
        // Real building footprints (OpenStreetMap, ODbL) within
        // ~300 m of the line. v1.8: every one of them wears a
        // structure-pack image (near = pack model, else pack-image
        // prism); rows below only fill the background skyline, also
        // with pack images, and never on top of a real building.
        bool mapped = TokaidoBuildingData.BuildChunkBuildings(matte,
            pack, packFallback, packAll, s0, s1, PackRange,
            packStats);
        for (int side = 0; side < 2; side++)
        {
            float sign = side == 0 ? 1f : -1f;
            float s = s0 + rng.Range(0f, 20f);
            while (s < s1)
            {
                float step = rng.Range(34f, 58f);
                float mid = s + step * 0.5f;
                s += step;
                if (NearRiver(mid, 40f)) continue;
                int urban = TokaidoRoute.UrbanAt(mid);
                if (side == 1 && !NorthSideClear(mid)) continue;
                if (!TokaidoRoute.IsLoop && side == 0 && mid > 72500f)
                    continue; // Kobe port/sea
                if (mapped)
                {
                    // background skyline beyond the mapped band: two
                    // staggered rows with varied heights/roofs so it
                    // does not read as a row of identical boxes
                    if (rng.Chance(0.85f) && !NearLandmark(mid, sign))
                    {
                        float latBg = sign * rng.Range(325f, 420f);
                        if (!TokaidoBuildingData.IsOccupied(mid, latBg,
                                20f))
                            BuildOneBuilding(matte, emissive, glass, mid,
                                latBg, urban, ref rng);
                    }
                    if (rng.Chance(0.45f) && !NearLandmark(mid, sign))
                    {
                        float latBg2 = sign * rng.Range(460f, 600f);
                        float mid2 = mid + rng.Range(-16f, 16f);
                        if (!TokaidoBuildingData.IsOccupied(mid2, latBg2,
                                20f))
                            BuildOneBuilding(matte, emissive, glass,
                                mid2, latBg2, urban, ref rng);
                    }
                    continue;
                }
                // Row 1 facade clear of road, barrier and the
                // external camera orbit (45 m Tokaido, 14 m loop).
                float lat = TokaidoRoute.IsLoop
                    ? sign * rng.Range(24f, 40f)
                    : sign * rng.Range(57f, 76f);
                if (NearStation(mid, 90f))
                    lat = sign * (Math.Abs(lat) + 16f);
                BuildOneBuilding(matte, emissive, glass, mid, lat, urban,
                    ref rng);
                // second row behind, clear of row 1 and of landmarks
                if (rng.Chance(urban >= 2 ? 0.85f : 0.45f) &&
                    !NearLandmark(mid, sign))
                {
                    float lat2 = TokaidoRoute.IsLoop
                        ? sign * rng.Range(58f, 96f)
                        : sign * rng.Range(102f, 146f);
                    BuildOneBuilding(matte, emissive, glass,
                        mid + rng.Range(-12f, 12f), lat2, urban, ref rng);
                }
            }
        }
        BuildLandmarks(matte, emissive, glass, s0, s1, ref rng);
        return mapped;
    }

    // Background / fallback building (v1.8): the body always wears
    // a structure-pack facade image chosen by urban density and
    // height; only rooftop plant boxes are procedural.
    private void BuildOneBuilding(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder emissive, TokaidoMeshBuilder glass,
        float s, float lateral, int urban, ref TokaidoRoute.Rng rng)
    {
        // v1.9: background heights were uniform-random and then
        // multiplied 1.15-1.8x beyond 95 m, which filled suburbs
        // with 30-90 m towers. Use a low-rise-centred distribution
        // per urban grade; tall blocks are rare and city-only.
        float skew = rng.Next();
        skew *= skew;
        float height;
        if (urban >= 3) height = 10f + skew * 32f;
        else if (urban == 2) height = 7.5f + skew * 17.5f;
        else if (urban == 1) height = 6f + skew * 10f;
        else height = 5f + skew * 6f;
        float width = urban <= 1 ? rng.Range(10f, 20f)
            : rng.Range(16f, 32f);
        float depth = urban <= 1 ? rng.Range(8f, 15f)
            : rng.Range(12f, 24f);
        Vector3 p = TokaidoRoute.GroundPos(s, lateral);
        float yaw = TokaidoRoute.YawAt(s, lateral) + rng.Range(-3f, 3f);
        Color col = BuildingPalette[rng.Int(0, BuildingPalette.Length)];
        col = TokaidoRoute.Shade(col, rng.Range(0.92f, 1.06f));
        string[] houses =
        {
            "house-10x10-h9-c01", "house-10x10-h9-c04",
            "house-10x10-h9-c07", "house-10x10-h9-c10",
            "house-10x10-h9-c13", "apartment-low-21x10-h7-c02"
        };
        string[] offices =
        {
            "office-10x10-h11-c02", "office-10x10-h11-c05",
            "office-10x10-h16-c01", "office-10x10-h20-c101",
            "building-wide-40x20-h14"
        };
        string[] towers =
        {
            "mansion-18x20-h40-c04", "mansion-50x15-h45-c08",
            "building-tower-40x20-h32", "mansion-36x20-h48-c01",
            "office-10x10-h20-c102"
        };
        string name;
        if (height > 34f) name = towers[rng.Int(0, towers.Length)];
        else if (urban >= 2 || height > 15f)
            name = offices[rng.Int(0, offices.Length)];
        else if (urban == 0 && rng.Chance(0.3f))
            name = "warehouse-26x64-h17-c02";
        else name = houses[rng.Int(0, houses.Length)];
        bool houseLike = name.StartsWith("house-") ||
            name.StartsWith("apartment-low-");
        // Box axes: width runs along the line (local Z), depth
        // across it (local X), matching the old procedural box.
        // Shape follows the texture: gabled houses, set-back top
        // floor and a ground-floor band on taller blocks.
        PackBox(name, p, depth, width, height, yaw, col,
            houseLike && height <= 13f ? 1 : 0,
            height >= 20f, !houseLike && height >= 12f);
        // stepped upper floors on taller background blocks, also
        // pack-image, sitting on the roof (no wall overlap)
        if (height > 34f && rng.Chance(0.4f))
        {
            float stepH = rng.Range(3f, 7f);
            PackBox(name, new Vector3(p.x, p.y + height, p.z),
                depth * 0.72f, width * 0.78f, stepH, yaw,
                TokaidoRoute.Shade(col, 1.04f));
        }
        matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
        int roofBoxes = rng.Int(1, 4);
        for (int i = 0; i < roofBoxes; i++)
        {
            Vector3 rp = Offset(p, yaw, rng.Range(-depth * 0.3f, depth * 0.3f),
                height + rng.Range(0.7f, 1.3f), rng.Range(-width * 0.32f, width * 0.32f));
            matte.Box(rp, new Vector3(rng.Range(1.8f, 3.8f),
                rng.Range(0.8f, 1.8f), rng.Range(1.8f, 3.8f)), yaw,
                C(0.62f, 0.64f, 0.66f));
        }
    }

    private void BuildLandmarks(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder emissive, TokaidoMeshBuilder glass,
        float s0, float s1, ref TokaidoRoute.Rng rng)
    {
        if (TokaidoRoute.IsLoop)
        {
            BuildLoopLandmarks(matte, emissive, glass, s0, s1, ref rng);
            return;
        }
        for (int i = 0; i < Landmarks.GetLength(0); i++)
        {
            float s = Landmarks[i, 0] * TokaidoRoute.MetresPerKm;
            if (s < s0 || s >= s1) continue;
            float lat = Landmarks[i, 1];
            float h = Landmarks[i, 2];
            Vector3 p = TokaidoRoute.GroundPos(s, lat);
            float yaw = TokaidoRoute.YawAt(s, lat);
            Color col = BuildingPalette[(int)Landmarks[i, 3] %
                BuildingPalette.Length];
            PackBox(h > 60f ? "mansion-36x20-h48-c01"
                    : "office-10x10-h20-c101",
                p, 34f, 40f, h, yaw, col);
            matte.SetTexture(TokaidoMeshBuilder.TexConcrete);
            matte.Box(new Vector3(p.x, p.y + h + 1.2f, p.z),
                new Vector3(22f, 2.4f, 26f), yaw, TokaidoRoute.Shade(col, 0.8f));
            emissive.Box(new Vector3(p.x, p.y + h + 3f, p.z),
                new Vector3(0.7f, 0.7f, 0.7f), yaw, C(1f, 0.15f, 0.12f));
        }
        // Kyoto Tower (131 m, south of Kyoto station)
        float ks = 150f;
        if (ks >= s0 && ks < s1)
        {
            matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
            Vector3 p = TokaidoRoute.GroundPos(ks, 128f);
            matte.Box(new Vector3(p.x, p.y + 52f, p.z),
                new Vector3(4.5f, 104f, 4.5f), 0f, C(0.9f, 0.9f, 0.92f));
            matte.Box(new Vector3(p.x, p.y + 112f, p.z),
                new Vector3(10f, 12f, 10f), 0f, C(0.85f, 0.3f, 0.25f));
            matte.Box(new Vector3(p.x, p.y + 124f, p.z),
                new Vector3(1.2f, 14f, 1.2f), 0f, C(0.85f, 0.3f, 0.25f));
            emissive.Box(new Vector3(p.x, p.y + 131f, p.z),
                new Vector3(1f, 2f, 1f), 0f, C(1f, 0.4f, 0.3f));
        }
        // port cranes near Kobe, on the quay clear of the sea ribbon
        if (s0 > 73000f)
        {
            for (int i = 0; i < 3; i++)
            {
                float s = s0 + 60f + i * 110f;
                if (s >= s1) break;
                Vector3 p = TokaidoRoute.GroundPos(s, 118f);
                float yaw = TokaidoRoute.YawAt(s, 118f);
                matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
                Color crane = C(0.75f, 0.32f, 0.24f);
                for (int leg = 0; leg < 2; leg++)
                {
                    Vector3 lp = Offset(p, yaw, leg == 0 ? -11f : 11f, 16f, 0f);
                    lp.y = p.y + 16f;
                    matte.Box(lp, new Vector3(1.6f, 32f, 1.6f), yaw, crane);
                }
                Vector3 boom = Offset(p, yaw, 0f, 33f, 0f);
                matte.Box(boom, new Vector3(54f, 1.8f, 1.8f), yaw, crane);
                Vector3 cab = Offset(p, yaw, 10f, 30f, 0f);
                glass.Box(cab, new Vector3(3.4f, 3f, 3.4f), yaw,
                    C(0.4f, 0.55f, 0.68f));
            }
        }
    }

    // Osaka Loop landmarks at their real positions (projected from
    // published coordinates): Osaka Castle keep, Tsutenkaku,
    // Abeno Harukas, Kyocera Dome, Umeda towers.
    private void BuildLoopLandmarks(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder emissive, TokaidoMeshBuilder glass,
        float s0, float s1, ref TokaidoRoute.Rng rng)
    {
        // (lat, lon, kind) kind: 0 castle 1 tsutenkaku 2 harukas
        // 3 dome 4 umeda sky building
        double[,] marks =
        {
            { 34.6874875, 135.5258873, 0 },
            { 34.6525393, 135.5063099, 1 },
            { 34.6457437, 135.5144183, 2 },
            { 34.6693015, 135.4760931, 3 },
            { 34.7053, 135.4897, 4 },
        };
        for (int i = 0; i < marks.GetLength(0); i++)
        {
            float x, z;
            TokaidoRoute.Project(marks[i, 0], marks[i, 1], out x, out z);
            // build once: in the chunk nearest the landmark's route s
            float nearestS = TokaidoRoute.Stations[
                TokaidoRoute.NearestStationIndex(
                    NearestSForPoint(x, z))].S;
            if (nearestS < s0 || nearestS >= s1) continue;
            float groundY = 0f;
            int kind = (int)marks[i, 2];
            if (kind == 0)
            {
                // Osaka Castle: stone base, white tiers, green roofs
                groundY = 6f;
                matte.SetTexture(TokaidoMeshBuilder.TexBrick);
                matte.Box(new Vector3(x, groundY + 7f, z),
                    new Vector3(46f, 14f, 46f), 0f, C(0.5f, 0.48f, 0.44f));
                matte.SetTexture(TokaidoMeshBuilder.TexPlain);
                float[] tierW = { 30f, 26f, 22f, 18f, 15f };
                float y = groundY + 14f;
                for (int tier = 0; tier < 5; tier++)
                {
                    matte.Box(new Vector3(x, y + 3f, z),
                        new Vector3(tierW[tier], 6f, tierW[tier]), 0f,
                        C(0.93f, 0.92f, 0.88f));
                    matte.SetTexture(TokaidoMeshBuilder.TexRoof);
                    matte.Roof(new Vector3(x, y + 6f, z),
                        tierW[tier] + 5f, tierW[tier] + 5f, 2.6f, 0f,
                        C(0.24f, 0.5f, 0.42f));
                    matte.SetTexture(TokaidoMeshBuilder.TexPlain);
                    y += 7.2f;
                }
                emissive.Box(new Vector3(x, y + 3.4f, z),
                    new Vector3(0.8f, 6.8f, 0.8f), 0f, C(0.95f, 0.8f, 0.3f));
                // castle park trees around the keep
                matte.SetTexture(TokaidoMeshBuilder.TexFoliage);
                for (int t = 0; t < 26; t++)
                {
                    float tx = x + rng.Range(-150f, 150f);
                    float tz = z + rng.Range(-150f, 150f);
                    if (Math.Abs(tx - x) < 42f && Math.Abs(tz - z) < 42f)
                        continue;
                    matte.Box(new Vector3(tx, groundY + 5f, tz),
                        new Vector3(9f, 8f, 9f), rng.Range(0f, 45f),
                        C(0.3f, 0.48f, 0.32f));
                }
            }
            else if (kind == 1)
            {
                // Tsutenkaku: lattice tower, observation deck, spire
                groundY = 4f;
                matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
                Color steel = C(0.72f, 0.74f, 0.76f);
                for (int leg = 0; leg < 4; leg++)
                {
                    float lx = (leg % 2 == 0 ? -7f : 7f);
                    float lz = (leg < 2 ? -7f : 7f);
                    matte.Beam(new Vector3(x + lx, groundY, z + lz),
                        new Vector3(x + lx * 0.32f, groundY + 62f,
                            z + lz * 0.32f), 1.1f, steel);
                }
                for (float hy = 12f; hy < 62f; hy += 12.5f)
                {
                    float half = 7f - hy * 0.075f;
                    matte.Box(new Vector3(x, groundY + hy, z),
                        new Vector3(half * 2f, 0.8f, half * 2f), 0f, steel);
                }
                matte.Box(new Vector3(x, groundY + 68f, z),
                    new Vector3(13f, 11f, 13f), 0f, C(0.85f, 0.8f, 0.7f));
                glass.Box(new Vector3(x, groundY + 69f, z),
                    new Vector3(13.4f, 5f, 13.4f), 0f, C(0.4f, 0.56f, 0.7f));
                matte.Box(new Vector3(x, groundY + 79f, z),
                    new Vector3(2.2f, 12f, 2.2f), 0f, steel);
                emissive.Box(new Vector3(x, groundY + 86f, z),
                    new Vector3(1.4f, 2.4f, 1.4f), 0f, C(1f, 0.5f, 0.2f));
            }
            else if (kind == 2)
            {
                // Abeno Harukas: 300 m slab over Tennoji station
                groundY = 10f;
                PackBox("mansion-40x40-h62-c02",
                    new Vector3(x, groundY, z), 52f, 52f, 300f, 8f,
                    C(0.92f, 0.95f, 1f));
                emissive.Box(new Vector3(x, groundY + 302f, z),
                    new Vector3(8f, 3f, 8f), 8f, C(1f, 0.3f, 0.2f));
            }
            else if (kind == 3)
            {
                // Kyocera Dome Osaka: wide drum + shallow dome roof
                groundY = 0.5f;
                matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
                matte.Cylinder(new Vector3(x, groundY + 16f, z),
                    105f, 32f, 1, 28, C(0.8f, 0.8f, 0.82f));
                matte.Cylinder(new Vector3(x, groundY + 38f, z),
                    88f, 14f, 1, 28, C(0.72f, 0.74f, 0.78f));
                matte.Cylinder(new Vector3(x, groundY + 47f, z),
                    58f, 8f, 1, 24, C(0.78f, 0.8f, 0.84f));
                glass.Box(new Vector3(x, groundY + 22f, z),
                    new Vector3(212f, 7f, 212f), 0f, C(0.4f, 0.55f, 0.68f));
            }
            else
            {
                // Umeda Sky Building: twin towers + floating garden
                groundY = 0f;
                for (int side = 0; side < 2; side++)
                {
                    float tx = x + (side == 0 ? -26f : 26f);
                    PackBox("office-10x10-h20-c102",
                        new Vector3(tx, groundY, z), 34f, 34f, 173f,
                        0f, C(0.9f, 0.94f, 1f));
                }
                matte.Box(new Vector3(x, groundY + 168f, z),
                    new Vector3(86f, 14f, 40f), 0f, C(0.7f, 0.74f, 0.8f));
                glass.Box(new Vector3(x, groundY + 168f, z),
                    new Vector3(87f, 8f, 41f), 0f, C(0.38f, 0.54f, 0.68f));
                emissive.Box(new Vector3(x, groundY + 177f, z),
                    new Vector3(10f, 2.4f, 10f), 0f, C(0.5f, 0.85f, 1f));
            }
        }
        // Umeda / Tennoji / Kyobashi tower clusters (background)
        float[,] towers =
        {
            { 0.3f, 150f, 150f }, { 0.6f, -140f, 120f },
            { 11.0f, 130f, 90f }, { 17.5f, -130f, 110f },
            { 14.0f, 140f, 80f }, { 5.2f, -150f, 70f },
        };
        for (int i = 0; i < towers.GetLength(0); i++)
        {
            float s = towers[i, 0] * TokaidoRoute.MetresPerKm;
            if (s < s0 || s >= s1) continue;
            float lat = towers[i, 1];
            float h = towers[i, 2];
            Vector3 p = TokaidoRoute.GroundPos(s, lat);
            float yaw = TokaidoRoute.YawAt(s, lat);
            Color col = BuildingPalette[i % BuildingPalette.Length];
            PackBox("mansion-18x20-h40-c05", p, 36f, 42f, h, yaw,
                col);
            emissive.Box(new Vector3(p.x, p.y + h + 2f, p.z),
                new Vector3(0.8f, 0.8f, 0.8f), yaw, C(1f, 0.15f, 0.12f));
        }
    }

    // Approximate route distance of the centreline point nearest to
    // a world XZ (coarse scan; used to place landmarks once).
    private static float NearestSForPoint(float x, float z)
    {
        float bestS = 0f;
        float bestD = float.MaxValue;
        for (float s = 0f; s < TokaidoRoute.TotalLength; s += 200f)
        {
            Vector3 p = TokaidoRoute.Pos(s, 0f);
            float d = (p.x - x) * (p.x - x) + (p.z - z) * (p.z - z);
            if (d < bestD) { bestD = d; bestS = s; }
        }
        return bestS;
    }

    private void BuildTrees(TokaidoMeshBuilder matte, float s0, float s1,
        ref TokaidoRoute.Rng rng)
    {
        for (float s = s0; s < s1; s += rng.Range(16f, 34f))
        {
            int urban = TokaidoRoute.UrbanAt(s);
            float density = urban >= 3 ? 0.3f : urban == 2 ? 0.55f : 0.9f;
            if (!rng.Chance(density)) continue;
            if (NearRiver(s, 10f)) continue;
            if (NearStation(s, 140f)) continue;
            float sign = rng.Chance(0.5f) ? 1f : -1f;
            // between barrier and road, canopy clear of both
            float lat = sign > 0f
                ? TokaidoRoute.TreeSouthLateral + rng.Range(-1f, 1f)
                : (TokaidoRoute.IsLoop
                    ? TokaidoRoute.TreeNorthLateral
                    : -28.5f) + rng.Range(-1f, 1f); // clear of freight
            if (sign < 0f && !NorthSideClear(s)) continue;
            float treeExtS, treeExtN;
            TokaidoRoute.StationExtentAt(s, out treeExtS, out treeExtN);
            if (lat < treeExtS + 2f && lat > treeExtN - 2f) continue;
            if (!TokaidoRoute.IsLoop && sign > 0f && s > 72500f) continue;
            // v1.8: never plant a tree inside a real building
            if (TokaidoBuildingData.IsOccupied(s, lat, 2.5f)) continue;
            Vector3 p = TokaidoRoute.GroundPos(s, lat);
            if (TokaidoMapData.NearOtherRail(p.x, p.z, 4f)) continue;
            float form = rng.Range(0f, 1f);
            matte.SetTexture(TokaidoMeshBuilder.TexFoliage);
            if (form < 0.18f)
            {
                // clipped hedge instead of a tree
                matte.Box(new Vector3(p.x, p.y + 0.8f, p.z),
                    new Vector3(1.2f, 1.6f, rng.Range(7f, 12f)),
                    TokaidoRoute.YawAt(s, lat),
                    C(0.24f, 0.44f, 0.28f));
                continue;
            }
            float h = rng.Range(4.2f, 7f);
            matte.SetTexture(TokaidoMeshBuilder.TexWood);
            matte.Box(new Vector3(p.x, p.y + h * 0.5f, p.z),
                new Vector3(0.36f, h, 0.36f), 0f, C(0.36f, 0.27f, 0.2f));
            matte.SetTexture(TokaidoMeshBuilder.TexFoliage);
            if (form < 0.42f)
            {
                // pine: layered flat canopy pads
                Color pine = C(0.18f, 0.36f, 0.26f);
                for (int layer = 0; layer < 3; layer++)
                {
                    float lw = 4.4f - layer * 1.1f;
                    matte.Box(new Vector3(p.x, p.y + h - 0.6f +
                        layer * 1.15f, p.z),
                        new Vector3(lw, 0.85f, lw),
                        rng.Range(0f, 45f),
                        TokaidoRoute.Shade(pine, 1f + layer * 0.09f));
                }
            }
            else
            {
                Color leaf = form > 0.93f
                    ? C(0.94f, 0.78f, 0.82f)
                    : C(rng.Range(0.2f, 0.34f), rng.Range(0.42f, 0.58f),
                        rng.Range(0.2f, 0.3f));
                matte.Box(new Vector3(p.x, p.y + h, p.z),
                    new Vector3(rng.Range(3f, 4.2f),
                        rng.Range(2.4f, 3.6f),
                        rng.Range(3f, 4.2f)), rng.Range(0f, 45f), leaf);
                matte.Box(new Vector3(p.x, p.y + h + 1.4f, p.z),
                    new Vector3(2.4f, 1.9f, 2.4f), rng.Range(0f, 45f),
                    TokaidoRoute.Shade(leaf, 1.12f));
            }
        }
    }

    private void BuildMountains(TokaidoMeshBuilder matte, float s0, float s1,
        ref TokaidoRoute.Rng rng)
    {
        if (TokaidoRoute.IsLoop) return; // flat city basin
        matte.SetTexture(TokaidoMeshBuilder.TexFoliage);
        for (float s = s0; s < s1; s += 160f)
        {
            float mid = s + 80f;
            float km = mid / TokaidoRoute.MetresPerKm;
            float northH = 0f;
            if (km > 56f) northH = 130f + (km - 56f) * 4f;   // Rokko range
            else if (km > 18f && km < 27.4f) northH = 70f;   // Takatsuki hills
            else if (km < 16f) northH = 80f;                  // Kyoto hills
            if (northH > 0f)
            {
                // ridges clear of the second building row (far edge -158)
                Vector3 p = TokaidoRoute.GroundPos(mid, -340f);
                float h = northH * rng.Range(0.8f, 1.25f);
                matte.Roof(new Vector3(p.x, p.y - 4f, p.z), 230f, 170f, h,
                    TokaidoRoute.YawAt(mid, -340f),
                    C(0.3f, 0.44f, 0.34f));
                Vector3 p2 = TokaidoRoute.GroundPos(mid, -245f);
                matte.Roof(new Vector3(p2.x, p2.y - 4f, p2.z), 140f, 170f, h * 0.55f,
                    TokaidoRoute.YawAt(mid, -245f), C(0.36f, 0.5f, 0.36f));
            }
            // Mt. Tenno / southern hills near Yamazaki-Shimamoto
            if (km > 11f && km < 17f)
            {
                Vector3 p = TokaidoRoute.GroundPos(mid, 270f);
                matte.Roof(new Vector3(p.x, p.y - 4f, p.z), 190f, 170f,
                    rng.Range(60f, 95f), TokaidoRoute.YawAt(mid, 270f),
                    C(0.32f, 0.46f, 0.34f));
            }
        }
    }

    private void BuildStation(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder emissive, TokaidoMeshBuilder glass,
        TokaidoMeshBuilder shiny, TokaidoRoute.Station station,
        ref TokaidoRoute.Rng rng)
    {
        float ss = station.S;
        float yaw = TokaidoRoute.YawAt(ss, 0f);
        bool major = station.Urban >= 3;
        emissive.SetTexture(TokaidoMeshBuilder.TexPlain);
        glass.SetTexture(TokaidoMeshBuilder.TexPlain, yaw);
        // real platform lengths: 240 m at major stations, 210 m else
        // (loop: 8-car platforms, about 170 m)
        bool loop = TokaidoRoute.IsLoop;
        float platLen = loop ? 180f : (major ? 240f : 210f);
        // v1.6: real platform length/width from OSM platform shapes
        int stationIdx = Array.IndexOf(TokaidoRoute.Stations, station);
        var realPlats = TokaidoMapData.PlatformsFor(stationIdx);
        if (realPlats != null)
        {
            float bestLen = 0f;
            for (int i = 0; i < realPlats.Count; i++)
            {
                if (realPlats[i].Length > bestLen)
                {
                    bestLen = realPlats[i].Length;
                }
            }
            if (bestLen > 80f)
                platLen = TokaidoRoute.Clamp(bestLen, 140f, 280f);
            // platform width now comes from the v1.9 layout spec
        }
        // v1.9: platform bodies from the researched per-station
        // layout (face count / island vs side / centre tracks).
        var platSpecs = TokaidoRoute.PlatformSpecsFor(stationIdx);
        for (int side = 0; side < platSpecs.Length; side++)
        {
            float lat = platSpecs[side].Lateral;
            float specWidth = platSpecs[side].Width;
            int specFaces = platSpecs[side].Faces;
            float specH = platSpecs[side].Height;
            float specArc = platSpecs[side].ArcOffset;
            float platW = specWidth;
            // platform body in segments so it follows the curve
            for (float d = -platLen * 0.5f; d < platLen * 0.5f; d += 20f)
            {
                Vector3 a = TokaidoRoute.Pos(ss + specArc + d, lat); a.y += specH;
                Vector3 b = TokaidoRoute.Pos(ss + specArc + d + 20f, lat); b.y += specH;
                matte.SetTexture(TokaidoMeshBuilder.TexPlatform);
                matte.Ribbon(a, b, platW, 1.1f,
                    C(0.78f, 0.78f, 0.76f));
                matte.SetTexture(TokaidoMeshBuilder.TexConcrete);
                matte.Ribbon(a, b, platW, 0.55f,
                    C(0.62f, 0.62f, 0.6f));
                // platform side walls down to the track bed
                for (int e = 0; e < 2; e++)
                {
                    float wallLat = lat + (e == 0
                        ? -platW * 0.5f : platW * 0.5f);
                    Vector3 wa = TokaidoRoute.Pos(ss + specArc + d, wallLat); wa.y += specH;
                    Vector3 wb = TokaidoRoute.Pos(ss + specArc + d + 20f, wallLat); wb.y += specH;
                    matte.RibbonVertical(wa, wb, 1.15f, 0.55f,
                        C(0.58f, 0.58f, 0.56f));
                }
                // white safety line inside the tactile paving,
                // on each platform face of this layout
                for (int e = 0; e < 2; e++)
                {
                    if ((specFaces & (e == 0 ? 2 : 1)) == 0) continue;
                    float lineLat = lat + (e == 0 ? -1f : 1f) *
                        Math.Max(0.6f, platW * 0.5f - 0.75f);
                    Vector3 la = TokaidoRoute.Pos(ss + specArc + d, lineLat); la.y += specH;
                    Vector3 lb = TokaidoRoute.Pos(ss + specArc + d + 20f, lineLat); lb.y += specH;
                    matte.SetTexture(TokaidoMeshBuilder.TexPlain);
                    matte.Ribbon(la, lb, 0.14f, 1.13f, C(0.94f, 0.94f, 0.92f));
                }
                // yellow tactile paving near the platform edge(s)
                for (int e = 0; e < 2; e++)
                {
                    if ((specFaces & (e == 0 ? 2 : 1)) == 0) continue;
                    float edgeLat = lat + (e == 0 ? -1f : 1f) *
                        Math.Max(0.45f, platW * 0.5f - 0.45f);
                    Vector3 ea = TokaidoRoute.Pos(ss + specArc + d, edgeLat); ea.y += specH;
                    Vector3 eb = TokaidoRoute.Pos(ss + specArc + d + 20f, edgeLat); eb.y += specH;
                    matte.SetTexture(TokaidoMeshBuilder.TexTactile);
                    matte.Ribbon(ea, eb, 0.42f, 1.14f, C(0.95f, 0.8f, 0.2f));
                }
            }
            // canopy roof on centre columns, clear of both trains;
            // colour and flat/pitched form vary by station (v1.7)
            matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
            Color[] canopyCols =
            {
                C(0.42f, 0.48f, 0.54f), C(0.55f, 0.58f, 0.6f),
                C(0.4f, 0.52f, 0.46f), C(0.58f, 0.5f, 0.44f),
                C(0.46f, 0.5f, 0.62f)
            };
            Color canopyCol = canopyCols[
                Math.Abs(stationIdx) % canopyCols.Length];
            bool pitchedCanopy = stationIdx % 3 == 1;
            for (float d = -platLen * 0.39f; d < platLen * 0.39f; d += 20f)
            {
                Vector3 mid = TokaidoRoute.Pos(ss + specArc + d + 10f, lat); mid.y += specH;
                float canYaw = TokaidoRoute.YawAt(ss + specArc + d + 10f, lat);
                if (pitchedCanopy)
                    matte.Roof(new Vector3(mid.x, mid.y + 4.75f, mid.z),
                        Math.Max(2.2f, platW - 0.7f), 20.4f, 0.85f, canYaw,
                        canopyCol);
                else
                    matte.Box(new Vector3(mid.x, mid.y + 4.9f, mid.z),
                        new Vector3(Math.Max(2f, platW - 0.8f), 0.22f, 20.4f),
                        canYaw, canopyCol);
            }
            for (float d = -platLen * 0.36f; d <= platLen * 0.36f; d += 18f)
            {
                Vector3 col = TokaidoRoute.Pos(ss + specArc + d, lat); col.y += specH;
                float colYaw = TokaidoRoute.YawAt(ss + specArc + d, lat);
                matte.Box(new Vector3(col.x, col.y + 3f, col.z),
                    new Vector3(0.34f, 3.8f, 0.34f), colYaw,
                    C(0.5f, 0.52f, 0.54f));
                if (((int)(d / 18f)) % 2 == 0)
                {
                    Vector3 sign = TokaidoRoute.Pos(ss + specArc + d, lat); sign.y += specH;
                    matte.Box(new Vector3(sign.x, sign.y + 4.15f, sign.z),
                        new Vector3(0.12f, 0.75f, 3.6f), colYaw,
                        C(0.95f, 0.96f, 0.97f));
                    emissive.Box(new Vector3(sign.x, sign.y + 4.42f, sign.z),
                        new Vector3(0.16f, 0.2f, 3.6f), colYaw,
                        C(0.1f, 0.35f, 0.75f));
                }
                emissive.Box(new Vector3(col.x, col.y + 4.68f, col.z),
                    new Vector3(0.5f, 0.12f, 1.8f), colYaw, C(1f, 0.94f, 0.8f));
            }
            // support columns under an elevated platform (Imamiya 4)
            if (specH > 1f)
            {
                matte.SetTexture(TokaidoMeshBuilder.TexConcrete);
                for (float d = -platLen * 0.45f; d <= platLen * 0.45f;
                     d += 18f)
                {
                    Vector3 sup = TokaidoRoute.Pos(ss + specArc + d, lat);
                    matte.Box(new Vector3(sup.x,
                        sup.y + 1.1f + specH * 0.5f, sup.z),
                        new Vector3(1.1f, specH, 1.1f),
                        TokaidoRoute.YawAt(ss + specArc + d, lat),
                        C(0.58f, 0.57f, 0.55f));
                }
            }
            // platform clock + departure board on the centre line
            {
                Vector3 clockP = TokaidoRoute.Pos(ss + specArc + platLen * 0.12f, lat); clockP.y += specH;
                float clockYaw = TokaidoRoute.YawAt(ss + specArc + platLen * 0.12f, lat);
                matte.SetTexture(TokaidoMeshBuilder.TexPlain);
                matte.Cylinder(new Vector3(clockP.x, clockP.y + 3.9f, clockP.z),
                    0.42f, 0.16f, 0, 16, C(0.94f, 0.94f, 0.92f));
                matte.Box(new Vector3(clockP.x, clockP.y + 3.9f, clockP.z),
                    new Vector3(0.05f, 0.3f, 0.05f), clockYaw,
                    C(0.12f, 0.12f, 0.13f));
                Vector3 board = TokaidoRoute.Pos(ss + specArc - platLen * 0.12f, lat); board.y += specH;
                float boardYaw = TokaidoRoute.YawAt(ss + specArc - platLen * 0.12f, lat);
                matte.Box(new Vector3(board.x, board.y + 3.8f, board.z),
                    new Vector3(0.18f, 1.1f, 4.4f), boardYaw,
                    C(0.1f, 0.11f, 0.13f));
                for (int row = 0; row < 3; row++)
                    emissive.Box(new Vector3(board.x, board.y + 4.1f - row * 0.3f,
                        board.z), new Vector3(0.22f, 0.13f, 3.9f), boardYaw,
                        row == 0 ? C(1f, 0.62f, 0.18f) : C(0.55f, 0.9f, 0.6f));
            }
            // benches, vending machines on the platform centre line
            matte.SetTexture(TokaidoMeshBuilder.TexWood);
            for (int i = 0; i < 6; i++)
            {
                float d = -platLen * 0.32f + i * platLen * 0.128f;
                Vector3 bench = TokaidoRoute.Pos(ss + specArc + d, lat); bench.y += specH;
                float benchYaw = TokaidoRoute.YawAt(ss + specArc + d, lat);
                matte.Box(new Vector3(bench.x, bench.y + 1.45f, bench.z),
                    new Vector3(0.7f, 0.14f, 3.2f), benchYaw,
                    C(0.45f, 0.34f, 0.24f));
                matte.Box(new Vector3(bench.x, bench.y + 1.25f, bench.z),
                    new Vector3(0.5f, 0.4f, 3f), benchYaw, C(0.4f, 0.42f, 0.44f));
            }
            matte.SetTexture(TokaidoMeshBuilder.TexPlain);
            Vector3 vend = TokaidoRoute.Pos(ss + specArc + platLen * 0.22f, lat); vend.y += specH;
            matte.Box(new Vector3(vend.x, vend.y + 2.1f, vend.z),
                new Vector3(0.9f, 1.9f, 1.4f), yaw, C(0.75f, 0.2f, 0.18f));
            emissive.Box(new Vector3(vend.x, vend.y + 2.2f, vend.z),
                new Vector3(0.96f, 1.2f, 1.1f), yaw, C(0.9f, 0.95f, 1f));
            // waiting passengers, kept inside the platform edges
            int people = (major ? 30 : 16) / Math.Max(1, platSpecs.Length - 1);
            for (int i = 0; i < people; i++)
            {
                float d = rng.Range(-platLen * 0.44f, platLen * 0.44f);
                float platLat = lat + rng.Range(-1f, 1f) * Math.Max(0.3f, platW * 0.5f - 0.8f);
                Vector3 pp = TokaidoRoute.Pos(ss + specArc + d, platLat); pp.y += specH;
                Color clothes = BuildingPalette[rng.Int(0, BuildingPalette.Length)];
                matte.Box(new Vector3(pp.x, pp.y + 1.95f, pp.z),
                    new Vector3(0.42f, 1.05f, 0.3f), rng.Range(0f, 180f),
                    clothes);
                matte.Box(new Vector3(pp.x, pp.y + 2.72f, pp.z),
                    new Vector3(0.3f, 0.34f, 0.3f), 0f, C(0.92f, 0.76f, 0.64f));
                matte.Box(new Vector3(pp.x, pp.y + 1.28f, pp.z),
                    new Vector3(0.36f, 0.55f, 0.26f), 0f, C(0.25f, 0.26f, 0.3f));
            }
        }
        // station building (south side), clear of road and platform;
        // v1.8: pack facade image like every other building
        Vector3 sb = TokaidoRoute.GroundPos(ss, loop ? 26f : 44f);
        // station building size/colour/sign vary by station (v1.7)
        float sbH = (major ? 16f : 10f) + (stationIdx % 3 - 1) * 1.6f;
        float sbLen = (major ? 90f : 56f) + (stationIdx % 4 - 1.5f) * 7f;
        Color[] stationCols =
        {
            C(0.72f, 0.72f, 0.74f), C(0.78f, 0.74f, 0.68f),
            C(0.7f, 0.66f, 0.6f), C(0.66f, 0.72f, 0.74f),
            C(0.8f, 0.76f, 0.72f), C(0.64f, 0.62f, 0.66f)
        };
        Color stationCol = stationCols[
            Math.Abs(stationIdx) % stationCols.Length];
        PackBox(major ? "building-wide-49x14-h21"
                : "apartment-low-21x10-h7-c03",
            sb, 13f, sbLen, sbH, yaw, stationCol);
        matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
        if (stationIdx % 3 == 2 && !major)
            matte.Roof(new Vector3(sb.x, sb.y + sbH, sb.z),
                14.5f, sbLen + 1f, 2.6f, yaw, C(0.38f, 0.34f, 0.32f));
        else
            matte.Box(new Vector3(sb.x, sb.y + sbH + 0.4f, sb.z),
                new Vector3(14f, 0.8f, sbLen + 1f), yaw,
                C(0.4f, 0.44f, 0.48f));
        Color[] signCols2 =
        {
            C(0.12f, 0.4f, 0.8f), C(0.1f, 0.55f, 0.35f),
            C(0.85f, 0.45f, 0.12f), C(0.2f, 0.3f, 0.6f)
        };
        emissive.Box(Offset(sb, yaw, -6.8f, sbH - 1.2f, 0f),
            new Vector3(0.24f, 1.1f, major ? 34f : 20f), yaw,
            signCols2[Math.Abs(stationIdx) % signCols2.Length]);
        // footbridge across all tracks: deck clears catenary portals,
        // stairs land outside the barriers
        float extSouth, extNorth;
        TokaidoRoute.StationExtentAt(ss, out extSouth, out extNorth);
        float fbCentre = (extSouth + extNorth) * 0.5f;
        Vector3 fb = TokaidoRoute.Pos(ss, fbCentre);
        float deckY = fb.y + 7.6f;
        float fbSpan = (extSouth - extNorth) + 14f;
        // footbridge material varies: concrete / brick / steel / glass
        int fbKind = Math.Abs(stationIdx) % 4;
        matte.SetTexture(fbKind == 1
            ? TokaidoMeshBuilder.TexBrick
            : fbKind == 2 ? TokaidoMeshBuilder.TexMetalPanel
            : TokaidoMeshBuilder.TexConcrete);
        Color fbCol = fbKind == 1 ? C(0.62f, 0.44f, 0.38f)
            : fbKind == 2 ? C(0.44f, 0.52f, 0.5f)
            : fbKind == 3 ? C(0.68f, 0.72f, 0.74f)
            : C(0.6f, 0.62f, 0.64f);
        matte.Box(new Vector3(fb.x, deckY, fb.z),
            new Vector3(fbSpan, 0.6f, 4.2f), yaw, fbCol);
        if (fbKind == 3)
            glass.Box(new Vector3(fb.x, deckY + 1.05f, fb.z),
                new Vector3(fbSpan, 1.5f, 4.35f), yaw,
                C(0.42f, 0.58f, 0.7f));
        matte.Box(new Vector3(fb.x, deckY + 1.7f, fb.z),
            new Vector3(fbSpan, 0.3f, 4.6f), yaw,
            TokaidoRoute.Shade(fbCol, 0.82f));
        for (int side = 0; side < 2; side++)
        {
            float lat = side == 0 ? extSouth + 4f : extNorth - 4f;
            Vector3 stair = TokaidoRoute.GroundPos(ss, lat);
            float stairH = Math.Max(1f, deckY - stair.y);
            matte.SetTexture(TokaidoMeshBuilder.TexBrick);
            matte.Box(new Vector3(stair.x, stair.y + stairH * 0.5f,
                stair.z), new Vector3(2.8f, stairH, 4.2f), yaw,
                C(0.66f, 0.66f, 0.64f));
            glass.Box(new Vector3(stair.x, deckY + 0.85f, stair.z),
                new Vector3(3.6f, 1.1f, 5.1f), yaw, C(0.42f, 0.58f, 0.7f));
        }
        emissive.Box(new Vector3(fb.x, deckY - 0.9f, fb.z),
            new Vector3(7f, 0.8f, 0.3f), yaw, C(1f, 0.72f, 0.25f));
    }

    // Miyara depot: storage tracks north of the passenger line, sheds
    // further north, arrival track kept completely clear.
    private void BuildYard(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder shiny, TokaidoMeshBuilder emissive,
        TokaidoMeshBuilder glass, float s0, float s1,
        ref TokaidoRoute.Rng rng)
    {
        float yardS = TokaidoRoute.YardS;
        matte.SetTexture(TokaidoMeshBuilder.TexAsphalt);
        // apron under the yard
        for (float s = Math.Max(s0, yardS - 460f);
             s < Math.Min(s1, yardS + 460f); s += 40f)
        {
            Vector3 a = TokaidoRoute.GroundPos(s, -168f); a.y = 2.0f;
            Vector3 b = TokaidoRoute.GroundPos(s + 40f, -168f); b.y = 2.0f;
            matte.Ribbon(a, b, 150f, 0f, C(0.5f, 0.51f, 0.48f));
        }
        for (int track = 0; track < TokaidoRoute.YardTrackCount; track++)
        {
            float lat = TokaidoRoute.YardLateral -
                track * TokaidoRoute.YardTrackSpacing;
            BuildYardTrack(matte, shiny, s0, s1, yardS - 430f, yardS + 430f,
                lat, 2.65f);
        }
        // depot leads: inbound (from Higashi-Yodogawa side) and outbound
        // (toward Shin-Osaka), matching the player's lateral path
        BuildDepotLead(matte, shiny, s0, s1, true);
        BuildDepotLead(matte, shiny, s0, s1, false);
        // sheds / office / parked trains once, in the centre chunk
        if (yardS < s0 || yardS >= s1) return;
        float yaw = TokaidoRoute.YawAt(yardS, TokaidoRoute.YardLateral);
        for (int shed = 0; shed < 2; shed++)
        {
            float lat = shed == 0 ? -212f : -250f;
            float width = shed == 0 ? 34f : 30f;
            Vector3 c = TokaidoRoute.GroundPos(yardS + 40f, lat);
            PackBox("warehouse-26x64-h17-c02",
                new Vector3(c.x, 7.9f, c.z), width, 260f, 11.2f, yaw,
                C(0.9f, 0.92f, 0.94f));
            matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
            matte.Roof(new Vector3(c.x, 12.1f, c.z), width + 1f, 262f, 3.6f,
                yaw, C(0.42f, 0.48f, 0.54f));
            Vector3 mouth = TokaidoRoute.GroundPos(yardS - 92f, lat);
            matte.Box(new Vector3(mouth.x, 5.5f, mouth.z),
                new Vector3(width - 4f, 9.2f, 1.2f), yaw, C(0.12f, 0.13f, 0.15f));
            emissive.Box(new Vector3(mouth.x, 11.1f, mouth.z),
                new Vector3(width - 8f, 1f, 0.4f), yaw, C(0.15f, 0.45f, 0.85f));
        }
        // office / crew building south of the arrival track
        Vector3 office = TokaidoRoute.GroundPos(yardS - 260f, -108f);
        PackBox("office-10x10-h16-c01",
            new Vector3(office.x, 0.9f, office.z), 16f, 44f, 14f, yaw,
            C(0.95f, 0.93f, 0.9f));
        matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
        // floodlight masts clear of the tracks
        for (int i = 0; i < 6; i++)
        {
            float s = yardS - 320f + i * 130f;
            Vector3 p = TokaidoRoute.GroundPos(s, -112f);
            matte.Box(new Vector3(p.x, 8.4f, p.z),
                new Vector3(0.4f, 15f, 0.4f), yaw, C(0.45f, 0.47f, 0.5f));
            emissive.Box(new Vector3(p.x, 16.2f, p.z),
                new Vector3(2.6f, 0.7f, 0.7f), yaw, C(1f, 0.95f, 0.82f));
            Vector3 p2 = TokaidoRoute.GroundPos(s + 60f, -188f);
            matte.Box(new Vector3(p2.x, 8.4f, p2.z),
                new Vector3(0.4f, 15f, 0.4f), yaw, C(0.45f, 0.47f, 0.5f));
            emissive.Box(new Vector3(p2.x, 16.2f, p2.z),
                new Vector3(2.6f, 0.7f, 0.7f), yaw, C(1f, 0.95f, 0.82f));
        }
        // parked trains on storage tracks (arrival track clear).
        // Built once: chunk rebuilds must not duplicate them (v1.7).
        if (!stabledBuilt.Contains("yard"))
        {
            stabledBuilt.Add("yard");
            int[] kinds = { 0, 4, 5, 32, 25, 33 };
            int[] counts = { 8, 8, 6, 8, 8, 4 };
            int[] tracks = { 2, 4, 6, 1, 3, 5 };
            for (int i = 0; i < kinds.Length; i++)
            {
                float lat = TokaidoRoute.YardLateral -
                    tracks[i] * TokaidoRoute.YardTrackSpacing;
                List<Transform> cars = BuildTrain(transform, kinds[i],
                    counts[i]);
                PlaceCarsFixedY(cars, yardS + 150f - i * 55f,
                    delegate(float s) { return lat; }, 1, 2.65f);
            }
        }
    }

    private void BuildYardTrack(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder shiny, float s0, float s1,
        float fromS, float toS, float lat, float y)
    {
        for (float s = Math.Max(s0, fromS); s < Math.Min(s1, toS); s += 20f)
        {
            Vector3 a = TokaidoRoute.GroundPos(s, lat); a.y = y;
            Vector3 b = TokaidoRoute.GroundPos(s + 20f, lat); b.y = y;
            matte.SetTexture(TokaidoMeshBuilder.TexBallast);
            matte.Ribbon(a, b, 4.2f, -0.2f, C(0.42f, 0.4f, 0.37f));
            for (int r = 0; r < 2; r++)
            {
                float off = r == 0 ? -0.72f : 0.72f;
                Vector3 ra = TokaidoRoute.GroundPos(s, lat + off); ra.y = y;
                Vector3 rb = TokaidoRoute.GroundPos(s + 20f, lat + off);
                rb.y = y;
                shiny.Ribbon(ra, rb, 0.11f, 0.05f, C(0.8f, 0.83f, 0.86f));
            }
        }
        matte.SetTexture(TokaidoMeshBuilder.TexWood);
        for (float s = Math.Max(s0, fromS); s < Math.Min(s1, toS); s += 6f)
        {
            Vector3 p = TokaidoRoute.GroundPos(s, lat);
            matte.Box(new Vector3(p.x, y - 0.1f, p.z),
                new Vector3(2.5f, 0.16f, 0.55f),
                TokaidoRoute.YawAt(s, lat), C(0.36f, 0.32f, 0.28f));
        }
    }

    // Depot lead geometry. Inbound: km 37.6 -> 38.6, down inner line to
    // the yard arrival track. Outbound: km 38.7 -> 38.98 back to the
    // down inner line toward Shin-Osaka.
    public static float DepotLeadLateral(float s, bool inbound)
    {
        if (inbound)
        {
            float t = TokaidoRoute.Clamp01((s - 37600f) / 1000f);
            return TokaidoRoute.Lerp(TokaidoRoute.DownInner,
                TokaidoRoute.YardLateral, TokaidoRoute.Smooth01(t));
        }
        float t2 = TokaidoRoute.Clamp01((s - 38700f) / 280f);
        return TokaidoRoute.Lerp(TokaidoRoute.YardLateral,
            TokaidoRoute.DownInner, TokaidoRoute.Smooth01(t2));
    }

    public static float DepotLeadY(float s, bool inbound)
    {
        float t = inbound
            ? TokaidoRoute.Clamp01((s - 37600f) / 1000f)
            : TokaidoRoute.Clamp01((s - 38700f) / 280f);
        float yardY = 2.65f;
        float mainY = TokaidoRoute.Elevation(s);
        return inbound
            ? TokaidoRoute.Lerp(mainY, yardY, TokaidoRoute.Smooth01(t))
            : TokaidoRoute.Lerp(yardY, mainY, TokaidoRoute.Smooth01(t));
    }

    private void BuildDepotLead(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder shiny, float s0, float s1, bool inbound)
    {
        float fromS = inbound ? 37600f : 38700f;
        float toS = inbound ? 38600f : 38980f;
        for (float s = Math.Max(s0, fromS); s < Math.Min(s1, toS); s += 20f)
        {
            float latA = DepotLeadLateral(s, inbound);
            float latB = DepotLeadLateral(s + 20f, inbound);
            Vector3 a = TokaidoRoute.Pos(s, latA);
            Vector3 b = TokaidoRoute.Pos(s + 20f, latB);
            a.y = DepotLeadY(s, inbound);
            b.y = DepotLeadY(s + 20f, inbound);
            matte.SetTexture(TokaidoMeshBuilder.TexBallast);
            matte.Ribbon(a, b, 4.4f, -0.22f, C(0.43f, 0.41f, 0.38f));
            for (int r = 0; r < 2; r++)
            {
                float off = r == 0 ? -0.72f : 0.72f;
                Vector3 ra = TokaidoRoute.Pos(s, latA + off);
                Vector3 rb = TokaidoRoute.Pos(s + 20f, latB + off);
                ra.y = a.y; rb.y = b.y;
                shiny.Ribbon(ra, rb, 0.11f, 0.05f, C(0.82f, 0.85f, 0.88f));
            }
            matte.Ribbon(a, b, 0.06f, TokaidoRoute.WireHeight,
                C(0.18f, 0.18f, 0.19f));
        }
    }

    public static float Smooth01(float t)
    {
        return TokaidoRoute.Smooth01(t);
    }

    public const float CarLength = 20.0f;

    // Vehicle kinds operated between Kyoto and Kobe (researched 2026-12):
    // local 207/321, rapid & special rapid 223/225 (+221 on rapid),
    // limited express 281/271 Haruka, 287/289 Kuroshio & Konotori,
    // 283 Kuroshio, 681/683 Thunderbird, HOT7000 Super Hakuto,
    // KiHa189 Hamakaze, 285 Sunrise, HC85 Hida (Osaka workings),
    // freight EF210 / EF66-100 / EF510 + Koki container wagons,
    // M250 Super Rail Cargo, shunters HD300 (Suita/Osaka freight
    // terminals) and DD200 (Suita based, vehicle transport).
    public static readonly string[] VehicleNames =
    {
        "225系（新快速・快速）", "321系（普通）", "EF210形＋コキ（貨物）",
        "207系（普通）", "223系（新快速・快速）", "221系（快速）",
        "281系（はるか）", "271系（はるか）", "287系（くろしお・こうのとり）",
        "289系（くろしお・こうのとり）", "681系（サンダーバード）",
        "683系（サンダーバード）", "HOT7000系（スーパーはくと）",
        "EF66形100番台＋コキ", "EF510形＋コキ", "HD300形（入換）",
        "DD200形（入換・甲種輸送）", "283系（くろしお）",
        "キハ189系（はまかぜ）", "285系（サンライズ）",
        "M250系（スーパーレールカーゴ）", "HC85系（ひだ）",
        "521系 AK04（あいの風とやま鉄道色・試運転）",
        "521系 G30（北陸本線色・試運転）",
        // v1.5 structure-pack stock + loop line stock
        "223系2000番台（快速・新快速）",
        "103系 森ノ宮色オレンジ（臨時・試運転）",
        "103系 日根野色スカイブルー（臨時・試運転）",
        "103系 奈良色ウグイス（臨時・試運転）",
        "103系 カナリア色（臨時・試運転）",
        "EF210形＋14系客車 国鉄色（臨時）",
        "EF210形＋14系客車 なにわ色（臨時）",
        "323系（大阪環状線）",
        // v1.7 structure-pack variations
        "223系2500番台（関空・紀州路快速）",
        "223系6000番台（普通・快速）",
        "EF210形＋14・15系寝台客車（臨時）",
        "EF210形＋14系客車 ML色（臨時）"
    };
    public static int VehicleCount { get { return VehicleNames.Length; } }

    public static bool IsFreightKind(int kind)
    {
        return kind == 2 || kind == 13 || kind == 14 || kind == 15 ||
            kind == 16 || kind == 20;
    }

    // v1.11: every kind carries its own researched exterior spec
    // (photo / official-data survey in
    // workspace/projects/tokaido-v111-train-research.md): body and
    // stripe colours, dimensions, cab/front shape, window and door
    // arrangement, roof equipment, pantograph type and light layout.
    // Model kinds (Blender / structure pack) keep their real geometry;
    // this spec drives their fallback, interior and diagnostic, and
    // the procedural kinds are built entirely from it, so no kind is
    // a recoloured copy of another.
    private struct VehicleSpec
    {
        public Color Body, Stripe, Stripe2, Front, Skirt, Roof, Seat;
        public int Doors;       // per side
        public int CabStyle;    // 0 gangway flat, 1 streamlined,
                                // 2 limited flat, 3 commuter flat with
                                // black window surround (207/321/323),
                                // 4 panorama (283), 5 black-front
                                // curved (HC85), 6 inverse nose
                                // (281/271), 7 high-cab gangway
                                // (287/289)
        public int SeatStyle;   // 0 long, 1 cross, 2 reclining, 3 sleeper
        public bool Pantograph;
        public float BodyW;     // design metres
        public float BodyH;     // railhead to roof top
        public float StripeY;   // main stripe centre height
        public float StripeH;
        public float WindowY;   // side window centre height
        public float WindowH;
        public float DoorW;     // clear door width
        public int WindowStyle; // 0 band, 1 large individual,
                                // 2 small square, 3 panoramic,
                                // 4 sleeper small, 5 coach
        public int RoofStyle;   // 0 single AC, 1 low twin AC,
                                // 2 diesel exhaust, 3 sleeper/coach,
                                // 4 loco
        public int PantoStyle;  // 0 single-arm, 1 diamond, 2 none
        public int LightStyle;  // 0 paired round, 1 vertical pair,
                                // 2 slim LED bar, 3 upper+lower
        public float NoseLen;   // streamlined nose length factor
    }

    private static VehicleSpec SpecFor(int kind)
    {
        var s = new VehicleSpec
        {
            Body = C(0.88f, 0.89f, 0.91f), Stripe = C(0.08f, 0.3f, 0.68f),
            Stripe2 = C(0.34f, 0.62f, 0.86f), Front = C(0.88f, 0.89f, 0.91f),
            Skirt = C(0.3f, 0.31f, 0.33f), Roof = C(0.56f, 0.57f, 0.59f),
            Seat = C(0.24f, 0.42f, 0.6f),
            Doors = 3, CabStyle = 0, SeatStyle = 1, Pantograph = true,
            BodyW = 2.9f, BodyH = 3.64f, StripeY = 1.3f, StripeH = 0.5f,
            WindowY = 2.58f, WindowH = 0.92f, DoorW = 1.3f,
            WindowStyle = 0, RoofStyle = 0, PantoStyle = 0,
            LightStyle = 0, NoseLen = 1f
        };
        switch (kind)
        {
            case 0: // 225-0 Blender model; fallback spec
                s.CabStyle = 3; s.StripeY = 1.24f; s.StripeH = 0.42f;
                s.WindowStyle = 1; s.LightStyle = 2; break;
            case 1: // 321: stainless, blue+orange, 4 doors, long seats
                s.Body = C(0.8f, 0.82f, 0.84f); s.Front = s.Body;
                s.Doors = 4; s.CabStyle = 3; s.SeatStyle = 0;
                s.Stripe = C(0.1f, 0.33f, 0.72f);
                s.Stripe2 = C(0.9f, 0.48f, 0.13f);
                s.StripeY = 1.92f; s.StripeH = 0.34f; s.BodyW = 2.95f; s.BodyH = 3.63f;
                s.WindowStyle = 1; s.LightStyle = 2;
                s.Seat = C(0.2f, 0.36f, 0.58f); break;
            case 2: // EF210 blue/white
                s.Body = C(0.15f, 0.32f, 0.6f); s.Front = s.Body;
                s.Stripe = C(0.9f, 0.9f, 0.92f); s.Doors = 0;
                s.CabStyle = 2; s.RoofStyle = 4; s.WindowStyle = 2;
                s.LightStyle = 1; break;
            case 3: // 207: stainless, blue bands, 4 doors
                s.Body = C(0.82f, 0.83f, 0.85f); s.Front = s.Body;
                s.Doors = 4; s.CabStyle = 3; s.SeatStyle = 0;
                s.Stripe = C(0.11f, 0.28f, 0.64f);
                s.Stripe2 = C(0.52f, 0.68f, 0.86f);
                s.StripeY = 1.95f; s.StripeH = 0.2f; s.BodyW = 2.95f;
                s.WindowStyle = 1; s.LightStyle = 0;
                s.BodyH = 3.6f; break;
            case 4: // 223-2500 Blender model; fallback spec
                s.StripeY = 1.28f; s.WindowStyle = 0; break;
            case 5: // 221 pack model; fallback white/blue/brown
                s.Stripe = C(0.13f, 0.28f, 0.6f);
                s.Stripe2 = C(0.52f, 0.36f, 0.22f);
                s.StripeY = 1.34f; s.PantoStyle = 1; break;
            case 6: // 281 Haruka: white, dark grey roof band, blue skirt,
                    // inverse nose, square-dot motif
                s.Stripe = C(0.1f, 0.3f, 0.64f);
                s.Stripe2 = C(0.3f, 0.34f, 0.4f);
                s.Skirt = C(0.12f, 0.3f, 0.62f);
                s.Roof = C(0.32f, 0.35f, 0.4f);
                s.Doors = 1; s.DoorW = 1.0f; s.CabStyle = 6;
                s.SeatStyle = 2; s.Seat = C(0.42f, 0.34f, 0.28f);
                s.WindowStyle = 2; s.WindowY = 2.66f; s.WindowH = 0.78f;
                s.StripeY = 1.06f; s.StripeH = 0.4f;
                s.PantoStyle = 1; s.LightStyle = 3; s.NoseLen = 0.9f;
                s.BodyH = 3.72f; break;
            case 7: // 271 Haruka: 287-based body, 281 colours/inverse nose
                s.Stripe = C(0.11f, 0.32f, 0.68f);
                s.Stripe2 = C(0.34f, 0.38f, 0.44f);
                s.Skirt = C(0.13f, 0.32f, 0.66f);
                s.Roof = C(0.34f, 0.37f, 0.42f);
                s.Doors = 1; s.DoorW = 1.0f; s.CabStyle = 7;
                s.SeatStyle = 2; s.Seat = C(0.44f, 0.36f, 0.3f);
                s.WindowStyle = 2; s.WindowY = 2.68f; s.WindowH = 0.8f;
                s.StripeY = 1.08f; s.StripeH = 0.42f;
                s.LightStyle = 3; s.NoseLen = 0.95f; s.BodyH = 3.76f;
                break;
            case 8: // 287 Kuroshio: white, ocean-green band under windows
                s.Stripe = C(0.05f, 0.42f, 0.4f);
                s.Stripe2 = C(0.3f, 0.34f, 0.4f);
                s.Roof = C(0.36f, 0.39f, 0.44f);
                s.Doors = 1; s.DoorW = 1.0f; s.CabStyle = 7;
                s.SeatStyle = 2; s.Seat = C(0.3f, 0.4f, 0.58f);
                s.WindowStyle = 2; s.WindowY = 2.68f; s.WindowH = 0.8f;
                s.StripeY = 2.02f; s.StripeH = 0.34f;
                s.LightStyle = 3; s.BodyH = 3.78f; break;
            case 9: // 289: ex-683 body, ocean-green band, streamlined
                s.Stripe = C(0.06f, 0.44f, 0.42f);
                s.Stripe2 = C(0.42f, 0.5f, 0.6f);
                s.Doors = 1; s.DoorW = 1.0f; s.CabStyle = 1;
                s.SeatStyle = 2; s.Seat = C(0.32f, 0.42f, 0.6f);
                s.WindowStyle = 2; s.WindowY = 2.66f; s.WindowH = 0.78f;
                s.StripeY = 2.0f; s.StripeH = 0.34f;
                s.PantoStyle = 1; s.LightStyle = 3; s.BodyH = 3.74f;
                break;
            case 10: // 681 Thunderbird: white, blue/grey bands
                s.Stripe = C(0.11f, 0.28f, 0.6f);
                s.Stripe2 = C(0.5f, 0.55f, 0.62f);
                s.Doors = 1; s.DoorW = 1.0f; s.CabStyle = 1;
                s.SeatStyle = 2; s.WindowStyle = 2;
                s.WindowY = 2.64f; s.WindowH = 0.76f;
                s.StripeY = 1.98f; s.StripeH = 0.32f;
                s.PantoStyle = 1; s.LightStyle = 3; s.BodyH = 3.72f;
                break;
            case 11: // 683 Thunderbird: 681 successor, cleaner bands
                s.Stripe = C(0.1f, 0.3f, 0.64f);
                s.Stripe2 = C(0.56f, 0.62f, 0.7f);
                s.Doors = 1; s.DoorW = 1.0f; s.CabStyle = 1;
                s.SeatStyle = 2; s.WindowStyle = 2;
                s.WindowY = 2.66f; s.WindowH = 0.78f;
                s.StripeY = 2.0f; s.StripeH = 0.34f;
                s.PantoStyle = 1; s.LightStyle = 3; s.BodyH = 3.74f;
                s.NoseLen = 1.08f; break;
            case 12: // HOT7000 Super Hakuto: white/red/blue diesel
                s.Stripe = C(0.74f, 0.15f, 0.15f);
                s.Stripe2 = C(0.13f, 0.28f, 0.62f);
                s.Doors = 1; s.DoorW = 1.0f; s.CabStyle = 1;
                s.SeatStyle = 2; s.Pantograph = false; s.PantoStyle = 2;
                s.RoofStyle = 2; s.WindowStyle = 2;
                s.WindowY = 2.7f; s.WindowH = 0.82f;
                s.StripeY = 1.9f; s.StripeH = 0.3f;
                s.LightStyle = 0; s.BodyW = 2.82f; s.BodyH = 3.58f; s.NoseLen = 0.85f;
                break;
            case 13: // EF66-100 blue/white, diamond pantographs
                s.Body = C(0.13f, 0.28f, 0.55f); s.Front = s.Body;
                s.Stripe = C(0.86f, 0.87f, 0.89f); s.Doors = 0;
                s.CabStyle = 2; s.RoofStyle = 4; s.WindowStyle = 2;
                s.PantoStyle = 1; s.LightStyle = 1; break;
            case 14: // EF510 red/silver
                s.Body = C(0.72f, 0.17f, 0.15f); s.Front = s.Body;
                s.Stripe = C(0.84f, 0.85f, 0.87f); s.Doors = 0;
                s.CabStyle = 2; s.RoofStyle = 4; s.WindowStyle = 2;
                s.LightStyle = 1; break;
            case 15: // HD300 hybrid shunter, green/grey centre cab
                s.Body = C(0.72f, 0.18f, 0.16f); s.Front = s.Body;
                s.Stripe = C(0.78f, 0.8f, 0.82f); s.Doors = 0;
                s.CabStyle = 2; s.RoofStyle = 4; s.WindowStyle = 1;
                s.Pantograph = false; s.PantoStyle = 2;
                s.LightStyle = 0; s.BodyH = 3.9f; break;
            case 16: // DD200 diesel shunter, red/grey centre cab
                s.Body = C(0.58f, 0.19f, 0.17f); s.Front = s.Body;
                s.Stripe = C(0.8f, 0.81f, 0.83f); s.Doors = 0;
                s.CabStyle = 2; s.RoofStyle = 4; s.WindowStyle = 1;
                s.Pantograph = false; s.PantoStyle = 2;
                s.LightStyle = 0; s.BodyH = 3.92f; break;
            case 17: // 283 Ocean Arrow: panorama cab, dolphin motif,
                     // ocean-green/blue wave
                s.Stripe = C(0.06f, 0.44f, 0.48f);
                s.Stripe2 = C(0.2f, 0.5f, 0.78f);
                s.Doors = 1; s.DoorW = 1.0f; s.CabStyle = 4;
                s.SeatStyle = 2; s.WindowStyle = 3;
                s.WindowY = 2.72f; s.WindowH = 0.95f;
                s.StripeY = 1.72f; s.StripeH = 0.44f;
                s.PantoStyle = 1; s.LightStyle = 3;
                s.BodyW = 2.85f; s.BodyH = 3.52f; s.NoseLen = 1.15f; break;
            case 18: // KiHa189 Hamakaze: white/green, flat high cab
                s.Stripe = C(0.14f, 0.46f, 0.3f);
                s.Stripe2 = C(0.45f, 0.66f, 0.46f);
                s.Doors = 1; s.DoorW = 1.0f; s.CabStyle = 2;
                s.SeatStyle = 2; s.Pantograph = false; s.PantoStyle = 2;
                s.RoofStyle = 2; s.WindowStyle = 2;
                s.WindowY = 2.66f; s.WindowH = 0.8f;
                s.StripeY = 1.86f; s.StripeH = 0.36f;
                s.LightStyle = 3; s.BodyH = 3.78f; break;
            case 19: // 285 Sunrise: cream/blue sleeper, small windows
                s.Body = C(0.88f, 0.84f, 0.76f); s.Front = s.Body;
                s.Stripe = C(0.13f, 0.26f, 0.54f);
                s.Stripe2 = C(0.68f, 0.28f, 0.22f);
                s.Doors = 1; s.DoorW = 0.9f; s.CabStyle = 1;
                s.SeatStyle = 3; s.Seat = C(0.5f, 0.4f, 0.32f);
                s.WindowStyle = 4; s.WindowY = 2.7f; s.WindowH = 0.62f;
                s.StripeY = 1.7f; s.StripeH = 0.4f;
                s.RoofStyle = 3; s.PantoStyle = 1;
                s.LightStyle = 3; s.BodyW = 2.94f; s.BodyH = 3.98f; break;
            case 20: // M250 Super Rail Cargo: white/red/blue freight EMU
                s.Body = C(0.86f, 0.87f, 0.88f); s.Front = s.Body;
                s.Stripe = C(0.72f, 0.18f, 0.16f);
                s.Stripe2 = C(0.14f, 0.3f, 0.62f);
                s.Doors = 0; s.CabStyle = 1; s.SeatStyle = 2;
                s.WindowStyle = 2; s.StripeY = 1.36f; s.StripeH = 0.55f;
                s.LightStyle = 2; s.BodyH = 3.9f; break;
            case 21: // HC85 Hida: white, black front, orange curve band,
                     // brown upper front
                s.Body = C(0.87f, 0.87f, 0.86f);
                s.Front = C(0.1f, 0.1f, 0.11f);
                s.Stripe = C(0.9f, 0.45f, 0.1f);
                s.Stripe2 = C(0.42f, 0.26f, 0.18f);
                s.Doors = 1; s.DoorW = 1.0f; s.CabStyle = 5;
                s.SeatStyle = 2; s.Seat = C(0.36f, 0.4f, 0.52f);
                s.Pantograph = false; s.PantoStyle = 2;
                s.RoofStyle = 2; s.WindowStyle = 1;
                s.WindowY = 2.66f; s.WindowH = 0.88f;
                s.StripeY = 3.06f; s.StripeH = 0.2f;
                s.LightStyle = 2; s.BodyH = 3.76f; s.NoseLen = 0.95f;
                break;
            case 22: // 521 AK04 Blender model; fallback spec
                s.Body = C(0.84f, 0.85f, 0.86f); s.Front = s.Body;
                s.Stripe = C(0.12f, 0.42f, 0.62f);
                s.Stripe2 = C(0.2f, 0.6f, 0.44f);
                s.Doors = 3; s.CabStyle = 3; s.SeatStyle = 1; break;
            case 23: // 521 G30 Blender model; fallback spec
                s.Body = C(0.84f, 0.85f, 0.86f); s.Front = s.Body;
                s.Stripe = C(0.14f, 0.34f, 0.66f);
                s.Stripe2 = C(0.72f, 0.3f, 0.2f);
                s.Doors = 3; s.CabStyle = 3; s.SeatStyle = 1; break;
            case 24: // 223-2000 pack model; fallback spec
                s.StripeY = 1.28f; break;
            case 25: case 26: case 27: case 28: // 103 pack models;
                // fallback liveries, 4 doors, long seats, diamond panto
                s.Doors = 4; s.SeatStyle = 0; s.CabStyle = 0;
                s.Body = kind == 25 ? C(0.86f, 0.42f, 0.1f)
                    : kind == 26 ? C(0.34f, 0.58f, 0.8f)
                    : kind == 27 ? C(0.42f, 0.58f, 0.28f)
                    : C(0.9f, 0.74f, 0.14f);
                s.Front = s.Body;
                s.Stripe = C(0.88f, 0.88f, 0.88f);
                s.Stripe2 = s.Stripe; s.StripeY = 1.2f; s.StripeH = 0.24f;
                s.WindowStyle = 1; s.PantoStyle = 1;
                s.BodyW = 2.8f; s.BodyH = 3.62f; s.LightStyle = 0;
                break;
            case 29: case 30: case 34: case 35: // 14-series pack coaches
                s.Body = kind == 29 || kind == 34
                    ? C(0.15f, 0.28f, 0.58f)
                    : kind == 30 ? C(0.18f, 0.2f, 0.24f)
                    : C(0.22f, 0.24f, 0.3f);
                s.Front = s.Body;
                s.Stripe = C(0.88f, 0.88f, 0.86f);
                s.Stripe2 = C(0.7f, 0.19f, 0.15f);
                s.Doors = 1; s.DoorW = 0.85f; s.SeatStyle = 1;
                s.Pantograph = false; s.PantoStyle = 2;
                s.WindowStyle = 5; s.RoofStyle = 3;
                s.WindowY = 2.62f; s.WindowH = 0.8f;
                s.StripeY = 1.78f; s.StripeH = 0.2f; s.BodyH = 3.68f;
                break;
            case 31: // 323 Loop: stainless, orange + brown, 3 doors,
                     // large windows, orange door surrounds
                s.Body = C(0.81f, 0.83f, 0.85f); s.Front = s.Body;
                s.Doors = 3; s.CabStyle = 3; s.SeatStyle = 0;
                s.Stripe = C(0.9f, 0.42f, 0.08f);
                s.Stripe2 = C(0.42f, 0.28f, 0.18f);
                s.StripeY = 1.98f; s.StripeH = 0.3f; s.BodyW = 2.95f; s.BodyH = 3.65f;
                s.WindowStyle = 1; s.WindowY = 2.62f; s.WindowH = 1.0f;
                s.LightStyle = 2; s.Seat = C(0.3f, 0.36f, 0.3f);
                break;
            case 32: // 223-2500 pack model; fallback spec
                s.StripeY = 1.28f; s.Stripe = C(0.08f, 0.3f, 0.66f);
                break;
            case 33: // 223-6000 pack model; fallback spec
                s.StripeY = 1.28f; s.Stripe = C(0.08f, 0.3f, 0.66f);
                s.Stripe2 = C(0.5f, 0.36f, 0.22f); break;
        }
        return s;
    }

    // v1.11 diagnostics / validation hooks.
    public static string ModelDiagnostic(int kind)
    {
        VehicleSpec spec = SpecFor(kind);
        string src = TokaidoTrainModel.IsModelKind(kind)
            ? "実モデル" : "専用生成";
        return "車両" + src + " 前面" + spec.CabStyle +
            " 窓" + spec.WindowStyle + " 帯Y" +
            spec.StripeY.ToString("0.0");
    }

    public static string ModelSignature(int kind)
    {
        VehicleSpec s = SpecFor(kind);
        return kind + ":" +
            s.Body.r.ToString("0.00") + "," + s.Body.g.ToString("0.00") +
            "," + s.Body.b.ToString("0.00") + "/" +
            s.Stripe.r.ToString("0.00") + "," +
            s.Stripe.g.ToString("0.00") + "," +
            s.Stripe.b.ToString("0.00") + "/" + s.Doors + "/" +
            s.CabStyle + "/" + s.WindowStyle + "/" + s.RoofStyle +
            "/" + s.PantoStyle + "/" + s.LightStyle + "/" +
            s.BodyW.ToString("0.00") + "/" + s.BodyH.ToString("0.00") +
            "/" + s.StripeY.ToString("0.00") + "/" +
            (TokaidoTrainModel.AssetIdForKind(kind) ?? "proc");
    }

    public static float BodyLuminance(int kind)
    {
        Color b = SpecFor(kind).Body;
        return 0.299f * b.r + 0.587f * b.g + 0.114f * b.b;
    }

    // Estimated peak daylight luminance after the v1.11 exposure,
    // albedo cap and soft knee; validation asserts it stays below
    // saturation for every kind.
    public static float PeakDaylightLuminance(int kind)
    {
        float albedo = Math.Min(BodyLuminance(kind), 0.86f);
        float lit = albedo * (0.92f + 0.37f) * 0.92f;
        float over = Math.Max(lit - 0.72f, 0f);
        return Math.Min(lit, 0.72f) + over / (1f + over * 2.6f) * 0.24f;
    }

    public static int SeatStyleFor(int kind)
    {
        return SpecFor(kind).SeatStyle;
    }


    public static List<Transform> BuildTrain(Transform parent, int kind,
        int carCount)
    {
        return BuildTrain(parent, kind, carCount, false);
    }

    // detailed=true builds the full Blender-model groups with door /
    // bogie / wheel / pantograph mechanisms (player train); false uses
    // the merged exterior LOD (opposing and parked trains). Kinds
    // without a Blender model keep the procedural body either way.
    public static List<Transform> BuildTrain(Transform parent, int kind,
        int carCount, bool detailed)
    {
        var cars = new List<Transform>();
        int setSize = TokaidoTrainModel.SetSizeForKind(kind);
        for (int i = 0; i < carCount; i++)
        {
            bool locoHauled = kind == 29 || kind == 30 ||
                kind == 34 || kind == 35;
            // 14-series: EF210 locomotive hauling structure-pack
            // coaches (the coaches have no cab of their own)
            if (locoHauled && i > 0)
            {
                Transform coach = TokaidoTrainModel.BuildCar(parent,
                    kind, (i - 1) % setSize, detailed, i < 2);
                if (coach != null)
                {
                    cars.Add(coach);
                    continue;
                }
            }
            if (setSize > 0 && !locoHauled)
            {
                int carIndex = i % setSize;
                // 103 set is Tc-M-MP-T-Tc2: build 8 as
                // Tc-M-MP-T-M-MP-T-Tc2, 4 as Tc-M-MP-Tc2 (v1.7)
                if (kind >= 25 && kind <= 28)
                {
                    int[] pattern8 = { 0, 1, 2, 3, 1, 2, 3, 4 };
                    int[] pattern4 = { 0, 1, 2, 4 };
                    if (carCount >= 8)
                        carIndex = pattern8[i % 8];
                    else if (carCount == 4)
                        carIndex = pattern4[i];
                    else
                        carIndex = i == carCount - 1 ? 4 : i % 4;
                }
                Transform modelCar = TokaidoTrainModel.BuildCar(parent,
                    kind, carIndex, detailed, i < 2);
                if (modelCar != null)
                {
                    cars.Add(modelCar);
                    continue;
                }
            }
            var carRoot = new GameObject("Car" + i);
            carRoot.transform.SetParent(parent, false);
            var matte = new TokaidoMeshBuilder();
            var paint = new TokaidoMeshBuilder();
            var emissive = new TokaidoMeshBuilder();
            var glass = new TokaidoMeshBuilder();
            if (locoHauled)
            {
                BuildLocomotive(matte, paint, emissive, glass, 2);
            }
            else if (IsFreightKind(kind))
            {
                if (kind == 20)
                {
                    BuildWagon(matte, paint, i);
                    if (i == 0 || i == carCount - 1)
                        BuildM250Cab(matte, paint, emissive, glass, i == 0);
                }
                else if (i == 0)
                    BuildLocomotive(matte, paint, emissive, glass, kind);
                else BuildWagon(matte, paint, i);
            }
            else
            {
                BuildPassengerCar(matte, paint, emissive, glass, kind,
                    i == 0, i == carCount - 1, i);
            }
            TokaidoMaterials.MeshObject("Body", carRoot.transform, matte,
                TokaidoMaterials.Matte, true);
            TokaidoMaterials.MeshObject("Paint", carRoot.transform, paint,
                TokaidoMaterials.Paint, true);
            TokaidoMaterials.MeshObject("Lights", carRoot.transform, emissive,
                TokaidoMaterials.Emissive, false);
            TokaidoMaterials.MeshObject("Windows", carRoot.transform, glass,
                TokaidoMaterials.Glass, false);
            cars.Add(carRoot.transform);
        }
        return cars;
    }

    private static readonly Color DarkGlass = new Color(0.1f, 0.17f, 0.26f, 0.96f);
    private static readonly Color SideGlass = new Color(0.14f, 0.24f, 0.36f, 0.96f);
    private static readonly Color UnderGrey = C(0.16f, 0.17f, 0.19f);
    private static readonly Color BogieBlack = C(0.11f, 0.11f, 0.13f);
    private static readonly Color RoofGrey = C(0.58f, 0.59f, 0.61f);

    // Detailed bogie: sideframes, bolster, air springs, axleboxes, coil
    // springs, brake discs and flanged wheels (discs, not boxes).
    private static void BuildBogie(TokaidoMeshBuilder matte, float z,
        bool powered)
    {
        for (int side = 0; side < 2; side++)
        {
            float x = side == 0 ? 0.98f : -0.98f;
            // sideframe with a dropped centre
            matte.Box(new Vector3(x, 0.52f, z), new Vector3(0.22f, 0.42f, 2.7f),
                0f, BogieBlack);
            matte.Box(new Vector3(x, 0.34f, z), new Vector3(0.24f, 0.3f, 1.1f),
                0f, BogieBlack);
            for (int w = 0; w < 2; w++)
            {
                float wz = z + (w == 0 ? -0.92f : 0.92f);
                // wheel + hub + brake disc
                matte.Cylinder(new Vector3(side == 0 ? 0.72f : -0.72f, 0.42f, wz),
                    0.42f, 0.14f, 0, 24, C(0.16f, 0.16f, 0.18f));
                matte.Cylinder(new Vector3(side == 0 ? 0.8f : -0.8f, 0.42f, wz),
                    0.17f, 0.2f, 0, 16, C(0.3f, 0.31f, 0.33f));
                matte.Cylinder(new Vector3(side == 0 ? 0.58f : -0.58f, 0.42f, wz),
                    0.3f, 0.07f, 0, 20, C(0.42f, 0.43f, 0.45f));
                // axlebox + coil spring stack
                matte.Box(new Vector3(x, 0.42f, wz),
                    new Vector3(0.3f, 0.44f, 0.5f), 0f, C(0.18f, 0.18f, 0.2f));
                for (int coil = 0; coil < 3; coil++)
                    matte.Cylinder(new Vector3(x, 0.68f + coil * 0.11f, wz),
                        0.17f, 0.07f, 1, 14, C(0.36f, 0.37f, 0.39f));
            }
            // v1.11: yaw damper, brake cylinder, sand box, sensor
            matte.Beam(new Vector3(x, 0.72f, z - 1.15f),
                new Vector3(x * 0.8f, 0.95f, z + 0.4f), 0.09f,
                C(0.38f, 0.39f, 0.41f));
            matte.Cylinder(new Vector3(x * 0.86f, 0.58f, z + 1.05f),
                0.16f, 0.62f, 2, 14, C(0.3f, 0.31f, 0.33f));
            matte.Box(new Vector3(x, 0.78f, z - 1.32f),
                new Vector3(0.26f, 0.4f, 0.34f), 0f, C(0.24f, 0.25f, 0.27f));
            matte.Box(new Vector3(x, 0.42f, z + 0.92f),
                new Vector3(0.34f, 0.2f, 0.2f), 0f, C(0.44f, 0.3f, 0.18f));
            // air spring bellows
            matte.Cylinder(new Vector3(side == 0 ? 0.82f : -0.82f, 0.86f, z),
                0.34f, 0.34f, 1, 18, C(0.14f, 0.14f, 0.16f));
        }
        // bolster + traction motor / gearbox on powered bogies
        matte.Box(new Vector3(0f, 0.78f, z), new Vector3(2.0f, 0.34f, 0.9f),
            0f, BogieBlack);
        if (powered)
        {
            matte.Cylinder(new Vector3(0f, 0.48f, z - 0.45f), 0.34f, 1.5f,
                0, 18, C(0.24f, 0.25f, 0.27f));
            matte.Box(new Vector3(0.45f, 0.48f, z + 0.55f),
                new Vector3(0.8f, 0.62f, 0.8f), 0f, C(0.26f, 0.27f, 0.29f));
        }
        // axles
        for (int w = 0; w < 2; w++)
            matte.Cylinder(new Vector3(0f, 0.42f, z + (w == 0 ? -0.92f : 0.92f)),
                0.09f, 1.5f, 0, 12, C(0.34f, 0.35f, 0.37f));
    }

    // Single-arm pantograph (225/223/321/207 and most modern stock) or
    // diamond pantograph (older / limited-express stock), with base
    // insulators and a contact strip with end horns.
    private static void BuildPantograph(TokaidoMeshBuilder matte, float z,
        bool singleArm, float roofY)
    {
        Color frame = C(0.22f, 0.23f, 0.25f);
        for (int i = 0; i < 4; i++)
        {
            float ix = (i % 2 == 0) ? 0.62f : -0.62f;
            float iz = z + (i < 2 ? -0.85f : 0.85f);
            matte.Cylinder(new Vector3(ix, roofY + 0.12f, iz), 0.11f, 0.24f,
                1, 12, C(0.5f, 0.36f, 0.3f));
        }
        matte.Box(new Vector3(0f, roofY + 0.26f, z),
            new Vector3(1.5f, 0.1f, 2.0f), 0f, frame);
        float topY = 5.18f;
        if (singleArm)
        {
            // lower arm rises diagonally, upper arm folds back to the strip
            for (int side = 0; side < 2; side++)
            {
                float x = side == 0 ? 0.55f : -0.55f;
                matte.Beam(new Vector3(x, roofY + 0.3f, z - 0.85f),
                    new Vector3(x * 0.7f, 4.45f, z + 0.55f), 0.11f, frame);
                matte.Beam(new Vector3(x * 0.7f, 4.45f, z + 0.55f),
                    new Vector3(x * 0.8f, topY - 0.12f, z - 0.15f), 0.09f, frame);
            }
            matte.Beam(new Vector3(-0.4f, 4.45f, z + 0.55f),
                new Vector3(0.4f, 4.45f, z + 0.55f), 0.09f, frame);
            // balance rod
            matte.Beam(new Vector3(0f, roofY + 0.35f, z + 0.8f),
                new Vector3(0f, 4.5f, z + 0.5f), 0.06f, frame);
        }
        else
        {
            for (int side = 0; side < 2; side++)
            {
                float x = side == 0 ? 0.62f : -0.62f;
                matte.Beam(new Vector3(x, roofY + 0.3f, z - 0.95f),
                    new Vector3(x, 4.35f, z), 0.09f, frame);
                matte.Beam(new Vector3(x, roofY + 0.3f, z + 0.95f),
                    new Vector3(x, 4.35f, z), 0.09f, frame);
                matte.Beam(new Vector3(x, 4.35f, z),
                    new Vector3(x * 0.85f, topY - 0.1f, z - 0.55f), 0.08f, frame);
                matte.Beam(new Vector3(x, 4.35f, z),
                    new Vector3(x * 0.85f, topY - 0.1f, z + 0.55f), 0.08f, frame);
            }
        }
        // v1.11: insulator sheds, air pipe, strip carbon segments
        for (int i = 0; i < 4; i++)
        {
            float ix = (i % 2 == 0) ? 0.62f : -0.62f;
            float iz = z + (i < 2 ? -0.85f : 0.85f);
            matte.Cylinder(new Vector3(ix, roofY + 0.2f, iz), 0.16f,
                0.06f, 1, 12, C(0.56f, 0.42f, 0.36f));
        }
        matte.Beam(new Vector3(0.3f, roofY + 0.3f, z + 0.9f),
            new Vector3(0.3f, roofY + 0.62f, z + 0.2f), 0.05f,
            C(0.36f, 0.37f, 0.39f));
        for (int seg = 0; seg < 4; seg++)
            matte.Box(new Vector3(-0.72f + seg * 0.48f, topY + 0.06f, z),
                new Vector3(0.42f, 0.05f, 0.3f), 0f, C(0.24f, 0.24f, 0.26f));
        // contact strip with horns
        matte.Box(new Vector3(0f, topY, z), new Vector3(1.95f, 0.09f, 0.42f),
            0f, C(0.16f, 0.16f, 0.18f));
        for (int side = 0; side < 2; side++)
        {
            float x = side == 0 ? 1.02f : -1.02f;
            matte.Beam(new Vector3(x * 0.92f, topY, z),
                new Vector3(x, topY - 0.22f, z), 0.07f, frame);
        }
    }

    private static void BuildPassengerCar(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder paint, TokaidoMeshBuilder emissive,
        TokaidoMeshBuilder glass, int kind, bool head, bool tail, int carIndex)
    {
        VehicleSpec spec = SpecFor(kind);
        Color body = spec.Body;
        Color stripe = spec.Stripe;
        Color stripe2 = spec.Stripe2;
        bool stainless = kind == 1 || kind == 3 || kind == 22 ||
            kind == 23 || kind == 31;
        bool singleArm = spec.PantoStyle == 0;
        float len = CarLength - 0.5f;
        float hl = len * 0.5f;
        float hw = spec.BodyW * 0.5f;
        float shellTop = spec.BodyH - 0.36f;
        float roofY = spec.BodyH - 0.09f;

        // --- body shell (v1.11: per-kind width/height/roof colour) ---
        paint.Box(new Vector3(0f, (0.87f + shellTop) * 0.5f, 0f),
            new Vector3(spec.BodyW - 0.02f, shellTop - 0.87f, len),
            0f, body);
        // lower bodyside taper + skirt in the kind's skirt colour
        paint.TaperBox(new Vector3(0f, 0.98f, 0f),
            new Vector3(spec.BodyW - 0.02f, 0.5f, len), 1f, 1f, 1f, 0f,
            spec.Skirt);
        matte.Box(new Vector3(0f, 0.66f, 0f),
            new Vector3(spec.BodyW - 0.28f, 0.42f, len * 0.98f),
            0f, UnderGrey);
        for (int side = 0; side < 2; side++)
        {
            float x = side == 0 ? hw - 0.05f : -(hw - 0.05f);
            // chamfer strips along the cantrail and solebar
            paint.Box(new Vector3(x, shellTop - 0.05f, 0f),
                new Vector3(0.3f, 0.3f, len), 0f, 0f, 45f, body, true);
            paint.Box(new Vector3(x, 0.92f, 0f), new Vector3(0.26f, 0.26f, len),
                0f, 0f, 45f, TokaidoRoute.Shade(body, 0.92f), true);
            // rain gutter
            matte.Box(new Vector3(side == 0 ? hw + 0.02f : -(hw + 0.02f),
                shellTop + 0.05f, 0f), new Vector3(0.09f, 0.1f, len), 0f,
                spec.Roof);
        }
        matte.ArcRoof(new Vector3(0f, shellTop, 0f), spec.BodyW - 0.28f,
            len, 0.36f, spec.Roof);
        // roof equipment by kind: AC boxes with fan grilles, diesel
        // exhausts, or low coach/sleeper units; plus antenna + beacon
        if (spec.RoofStyle == 2)
        {
            for (int i = 0; i < 2; i++)
            {
                matte.Box(new Vector3(0f, roofY + 0.1f, -2.6f + i * 5.2f),
                    new Vector3(1.7f, 0.34f, 3.4f), 0f,
                    C(0.58f, 0.59f, 0.61f));
                matte.Cylinder(new Vector3(0.45f, roofY + 0.38f,
                    -2.6f + i * 5.2f), 0.22f, 0.34f, 1, 16,
                    C(0.3f, 0.3f, 0.32f));
                matte.Cylinder(new Vector3(-0.45f, roofY + 0.34f,
                    -2.6f + i * 5.2f), 0.34f, 0.1f, 1, 18,
                    C(0.36f, 0.37f, 0.39f));
            }
        }
        else
        {
            int acCount = spec.RoofStyle == 1 ? 2 : 1;
            for (int a = 0; a < acCount; a++)
            {
                float az = acCount == 1 ? 0f : -3.4f + a * 6.8f;
                float acLen = spec.RoofStyle == 3 ? 6.2f : 4.9f;
                matte.Box(new Vector3(0f, roofY + 0.08f, az),
                    new Vector3(1.85f, 0.3f, acLen), 0f,
                    C(0.6f, 0.61f, 0.63f));
                matte.Box(new Vector3(0f, roofY + 0.25f, az),
                    new Vector3(1.7f, 0.06f, acLen - 0.3f), 0f,
                    C(0.5f, 0.51f, 0.53f));
                for (int f = 0; f < 3; f++)
                    matte.Cylinder(new Vector3(0f, roofY + 0.3f,
                        az - 1.5f + f * 1.5f), 0.52f, 0.07f, 1, 20,
                        C(0.34f, 0.35f, 0.37f));
                for (int rib = 0; rib < 6; rib++)
                    matte.Box(new Vector3(0f, roofY + 0.29f,
                        az - acLen * 0.4f + rib * acLen * 0.16f),
                        new Vector3(1.74f, 0.05f, 0.09f), 0f,
                        C(0.44f, 0.45f, 0.47f));
            }
        }
        for (int side = 0; side < 2; side++)
            matte.Box(new Vector3(side == 0 ? 0.95f : -0.95f, roofY - 0.04f, 0f),
                new Vector3(0.07f, 0.16f, len * 0.9f), 0f,
                TokaidoRoute.Shade(spec.Roof, 0.94f));
        // radio antenna + GPS dome near the cab end
        matte.Box(new Vector3(0.55f, roofY + 0.16f, hl * 0.78f),
            new Vector3(0.1f, 0.34f, 0.5f), 0f, C(0.3f, 0.31f, 0.33f));
        matte.Cylinder(new Vector3(-0.55f, roofY + 0.1f, hl * 0.72f),
            0.24f, 0.18f, 1, 16, C(0.82f, 0.83f, 0.84f));
        if (!head && !tail && spec.Pantograph && carIndex % 2 == 1)
            BuildPantograph(matte, hl * 0.52f, singleArm, roofY);
        if (spec.Pantograph && (head || tail) && carIndex == 1)
            BuildPantograph(matte, 0f, singleArm, roofY);

        // --- underfloor equipment (v1.11: kind-specific boxes,
        // cooling fins, reservoirs, battery and brake units) ---
        bool poweredCar = carIndex % 2 == 0;
        matte.Box(new Vector3(0f, 0.52f, -1.8f), new Vector3(2.1f, 0.62f, 3.4f),
            0f, UnderGrey);
        matte.Box(new Vector3(0.5f, 0.5f, 1.6f), new Vector3(1.2f, 0.58f, 2.6f),
            0f, C(0.26f, 0.27f, 0.29f));
        matte.Cylinder(new Vector3(-0.72f, 0.52f, 2.4f), 0.3f, 2.4f, 2, 18,
            C(0.38f, 0.39f, 0.41f));
        matte.Cylinder(new Vector3(0.78f, 0.52f, -3.6f), 0.26f, 1.8f, 2, 18,
            C(0.34f, 0.35f, 0.37f));
        for (int i = 0; i < 7; i++)
            matte.Box(new Vector3(0f, 0.44f, -3.2f + i * 0.42f),
                new Vector3(2.2f, 0.1f, 0.2f), 0f, C(0.3f, 0.31f, 0.33f));
        if (poweredCar)
        {
            // VVVF inverter box with fin stack + transformer tank
            matte.Box(new Vector3(-0.45f, 0.5f, 4.6f),
                new Vector3(1.5f, 0.6f, 2.2f), 0f, C(0.3f, 0.32f, 0.36f));
            for (int fin = 0; fin < 6; fin++)
                matte.Box(new Vector3(-1.22f, 0.5f, 3.8f + fin * 0.32f),
                    new Vector3(0.06f, 0.5f, 0.16f), 0f,
                    C(0.42f, 0.44f, 0.47f));
            matte.Cylinder(new Vector3(0.72f, 0.52f, 4.8f), 0.34f, 1.9f,
                2, 18, C(0.28f, 0.3f, 0.34f));
        }
        else
        {
            matte.Box(new Vector3(0f, 0.5f, 4.7f),
                new Vector3(1.9f, 0.58f, 2.4f), 0f, C(0.27f, 0.28f, 0.3f));
            for (int cell = 0; cell < 4; cell++)
                matte.Box(new Vector3(-0.72f + cell * 0.48f, 0.5f, 5.92f),
                    new Vector3(0.36f, 0.44f, 0.08f), 0f,
                    C(0.36f, 0.37f, 0.39f));
        }
        if (spec.RoofStyle == 2)
            matte.Cylinder(new Vector3(0f, 0.48f, 0.2f), 0.4f, 3.2f, 2, 18,
                C(0.24f, 0.25f, 0.27f)); // diesel fuel tank

        // --- sides: stripes, window band, doors, details ---
        for (int side = 0; side < 2; side++)
        {
            float x = side == 0 ? hw + 0.005f : -(hw + 0.005f);
            float xo = side == 0 ? hw + 0.03f : -(hw + 0.03f);
            // main + secondary stripe at the kind's researched height
            paint.Box(new Vector3(x, spec.StripeY, 0f),
                new Vector3(0.07f, spec.StripeH, len), 0f, stripe);
            paint.Box(new Vector3(x, spec.StripeY + spec.StripeH * 0.5f + 0.13f, 0f),
                new Vector3(0.07f, 0.18f, len), 0f, stripe2);
            paint.Box(new Vector3(x, spec.StripeY - spec.StripeH * 0.5f - 0.08f, 0f),
                new Vector3(0.07f, 0.09f, len), 0f,
                TokaidoRoute.Shade(stripe, 0.75f));
            // v1.11 panel seams + rivet rows so flat sides read at
            // close range instead of as one smooth slab
            for (float pz = -hl * 0.94f; pz <= hl * 0.94f; pz += 2.45f)
                matte.Box(new Vector3(xo, 2.0f, pz),
                    new Vector3(0.04f, 2.3f, 0.045f), 0f,
                    TokaidoRoute.Shade(body, 0.8f));
            for (float pz = -hl * 0.94f; pz <= hl * 0.94f; pz += 0.82f)
            {
                matte.Box(new Vector3(xo, 1.02f, pz),
                    new Vector3(0.045f, 0.07f, 0.07f), 0f,
                    C(0.44f, 0.45f, 0.47f));
                matte.Box(new Vector3(xo, shellTop - 0.22f, pz),
                    new Vector3(0.045f, 0.07f, 0.07f), 0f,
                    C(0.44f, 0.45f, 0.47f));
            }
            // v1.9: grime line along the solebar and a darker
            // cantrail shadow strip, so flat sides read as a vehicle
            matte.Box(new Vector3(x, 0.86f, 0f),
                new Vector3(0.06f, 0.16f, len * 0.99f), 0f,
                C(0.3f, 0.29f, 0.27f));
            matte.Box(new Vector3(x, shellTop - 0.14f, 0f),
                new Vector3(0.06f, 0.12f, len * 0.99f), 0f,
                TokaidoRoute.Shade(body, 0.78f));
            if (stainless)
                for (int rib = 0; rib < 4; rib++)
                    matte.Box(new Vector3(x, 1.92f + rib * 0.14f, 0f),
                        new Vector3(0.05f, 0.05f, len * 0.98f), 0f,
                        C(0.62f, 0.64f, 0.66f));
            // side windows in the kind's researched arrangement:
            // band / large individual / small square / panoramic /
            // sleeper small / coach, each with rubber seals and frames
            float winTop = spec.WindowY + spec.WindowH * 0.5f;
            float winBot = spec.WindowY - spec.WindowH * 0.5f;
            glass.Box(new Vector3(x, spec.WindowY, 0f),
                new Vector3(0.07f, spec.WindowH, len * 0.95f), 0f,
                SideGlass);
            matte.Box(new Vector3(xo, winTop + 0.05f, 0f),
                new Vector3(0.05f, 0.09f, len * 0.95f), 0f,
                C(0.26f, 0.27f, 0.29f));
            matte.Box(new Vector3(xo, winBot - 0.05f, 0f),
                new Vector3(0.05f, 0.09f, len * 0.95f), 0f,
                C(0.26f, 0.27f, 0.29f));
            float pillarStep = spec.WindowStyle == 2 ? 1.05f
                : spec.WindowStyle == 3 ? 2.1f
                : spec.WindowStyle == 4 ? 1.45f
                : spec.WindowStyle == 1 ? 1.55f : 1.32f;
            float pillarW = spec.WindowStyle == 4 ? 0.85f
                : spec.WindowStyle == 2 ? 0.34f
                : spec.WindowStyle == 3 ? 0.16f : 0.22f;
            for (float z = -hl * 0.92f; z <= hl * 0.92f; z += pillarStep)
            {
                paint.Box(new Vector3(xo, spec.WindowY, z),
                    new Vector3(0.06f, spec.WindowH, pillarW), 0f, body);
                matte.Box(new Vector3(xo, spec.WindowY, z + pillarW * 0.5f),
                    new Vector3(0.065f, spec.WindowH, 0.05f), 0f,
                    C(0.24f, 0.25f, 0.27f));
            }
            if (spec.WindowStyle == 2 || spec.WindowStyle == 4)
                matte.Box(new Vector3(xo, spec.WindowY, 0f),
                    new Vector3(0.05f, 0.07f, len * 0.95f), 0f,
                    C(0.3f, 0.31f, 0.33f)); // centre sash bar
            if (spec.WindowStyle == 4)
            {
                // 285 Sunrise: second row of small berth windows
                glass.Box(new Vector3(x, spec.WindowY - 0.95f, 0f),
                    new Vector3(0.07f, 0.5f, len * 0.9f), 0f, SideGlass);
                for (float z = -hl * 0.88f; z <= hl * 0.88f; z += 1.45f)
                    paint.Box(new Vector3(xo, spec.WindowY - 0.95f, z),
                        new Vector3(0.06f, 0.5f, 0.8f), 0f, body);
            }
            // doors: recessed pocket, twin leaves, windows, stripe through
            for (int d = 0; d < spec.Doors; d++)
            {
                float frac = spec.Doors == 1 ? -0.38f
                    : -0.4f + 0.8f * d / (spec.Doors - 1);
                float z = len * frac;
                float doorW = spec.DoorW + 0.2f;
                // 323: orange door surrounds are its signature
                Color surround = kind == 31 ? stripe
                    : C(0.3f, 0.31f, 0.33f);
                matte.Box(new Vector3(x, 1.98f, z),
                    new Vector3(0.06f, 2.24f, doorW), 0f, surround);
                for (int leaf = 0; leaf < 2; leaf++)
                {
                    float lz = z + (leaf == 0 ? -spec.DoorW * 0.27f
                        : spec.DoorW * 0.27f);
                    float leafW = spec.DoorW * 0.52f;
                    paint.Box(new Vector3(xo, 1.98f, lz),
                        new Vector3(0.07f, 2.16f, leafW), 0f,
                        TokaidoRoute.Shade(body, 0.96f));
                    // door window with rubber seal + lower kick plate
                    matte.Box(new Vector3(xo, 2.56f, lz),
                        new Vector3(0.085f, 0.9f, leafW * 0.78f), 0f,
                        C(0.22f, 0.23f, 0.25f));
                    glass.Box(new Vector3(xo, 2.56f, lz),
                        new Vector3(0.095f, 0.8f, leafW * 0.66f), 0f,
                        SideGlass);
                    paint.Box(new Vector3(xo, spec.StripeY, lz),
                        new Vector3(0.09f, spec.StripeH, leafW), 0f, stripe);
                    paint.Box(new Vector3(xo,
                        spec.StripeY + spec.StripeH * 0.5f + 0.13f, lz),
                        new Vector3(0.09f, 0.18f, leafW), 0f, stripe2);
                    matte.Box(new Vector3(xo, 1.02f, lz),
                        new Vector3(0.09f, 0.22f, leafW * 0.9f), 0f,
                        C(0.52f, 0.53f, 0.55f));
                }
                // step, handrails and door-edge warning stripe
                matte.Box(new Vector3(xo, 0.84f, z),
                    new Vector3(0.34f, 0.09f, doorW * 0.92f), 0f,
                    C(0.4f, 0.41f, 0.43f));
                for (int hr = 0; hr < 2; hr++)
                    matte.Beam(new Vector3(xo, 1.15f,
                        z + (hr == 0 ? -doorW * 0.58f : doorW * 0.58f)),
                        new Vector3(xo, 2.75f,
                        z + (hr == 0 ? -doorW * 0.58f : doorW * 0.58f)),
                        0.055f, C(0.62f, 0.63f, 0.65f));
                matte.Box(new Vector3(xo, 1.98f, z - doorW * 0.52f),
                    new Vector3(0.08f, 2.1f, 0.07f), 0f,
                    C(0.92f, 0.72f, 0.14f));
                matte.Box(new Vector3(xo, 1.98f, z),
                    new Vector3(0.1f, 2.16f, 0.06f), 0f, C(0.24f, 0.25f, 0.27f));
                // door pocket rails + warning lamp
                matte.Box(new Vector3(xo, 3.12f, z),
                    new Vector3(0.06f, 0.08f, doorW + 0.5f), 0f,
                    C(0.4f, 0.41f, 0.43f));
                emissive.Box(new Vector3(xo, 3.2f, z),
                    new Vector3(0.07f, 0.12f, 0.3f), 0f, C(1f, 0.55f, 0.15f));
            }
            // destination LED (black housing, orange dots), car number,
            // JR-style logo plate, inspection marks
            float ledY = Math.Min(shellTop - 0.12f, winTop + 0.34f);
            matte.Box(new Vector3(xo, ledY, hl * 0.62f),
                new Vector3(0.07f, 0.36f, 1.7f), 0f, C(0.08f, 0.08f, 0.1f));
            // finer LED dot matrix (3 rows) so displays do not read
            // as six white blocks or blow out
            for (int row = 0; row < 3; row++)
                for (int dot = 0; dot < 10; dot++)
                    if ((dot + row) % 3 != 2)
                        emissive.Box(new Vector3(xo,
                            ledY - 0.1f + row * 0.1f,
                            hl * 0.62f - 0.72f + dot * 0.16f),
                            new Vector3(0.085f, 0.07f, 0.1f), 0f,
                            C(0.92f, 0.55f, 0.12f));
            // car-number plate with digit bars, logo plate in stripe
            // colour, small warning / inspection labels
            matte.Box(new Vector3(xo, 1.86f, -hl * 0.86f),
                new Vector3(0.06f, 0.3f, 1.05f), 0f, C(0.16f, 0.17f, 0.2f));
            for (int digit = 0; digit < 5; digit++)
                emissive.Box(new Vector3(xo, 1.86f,
                    -hl * 0.86f - 0.36f + digit * 0.18f),
                    new Vector3(0.075f, 0.18f, 0.1f), 0f,
                    C(0.88f, 0.89f, 0.9f));
            paint.Box(new Vector3(xo, 2.02f, hl * 0.88f),
                new Vector3(0.06f, 0.36f, 0.68f), 0f, stripe);
            emissive.Box(new Vector3(xo, 2.02f, hl * 0.88f),
                new Vector3(0.08f, 0.18f, 0.48f), 0f, C(0.9f, 0.91f, 0.92f));
            matte.Box(new Vector3(xo, 1.18f, hl * 0.9f),
                new Vector3(0.06f, 0.24f, 0.34f), 0f, C(0.92f, 0.74f, 0.16f));
            matte.Box(new Vector3(xo, 1.18f, -hl * 0.62f),
                new Vector3(0.06f, 0.2f, 0.5f), 0f, C(0.85f, 0.86f, 0.87f));
        }

        // --- gangway bellows at inner ends, couplers ---
        for (int end = 0; end < 2; end++)
        {
            float zSign = end == 0 ? 1f : -1f;
            bool cabEnd = (end == 0 && head) || (end == 1 && tail);
            if (!cabEnd)
            {
                for (int rib = 0; rib < 3; rib++)
                    matte.Box(new Vector3(0f, 2.05f,
                        zSign * (hl + 0.08f + rib * 0.09f)),
                        new Vector3(1.24f - rib * 0.05f, 2.3f - rib * 0.06f, 0.09f),
                        0f, C(0.18f, 0.18f, 0.2f));
                glass.Box(new Vector3(0f, 2.5f, zSign * (hl + 0.3f)),
                    new Vector3(0.72f, 0.85f, 0.06f), 0f, DarkGlass);
            }
            // coupler + air hoses
            matte.Box(new Vector3(0f, 0.82f, zSign * (hl + 0.32f)),
                new Vector3(0.34f, 0.3f, 0.66f), 0f, BogieBlack);
            matte.Beam(new Vector3(0.42f, 1.05f, zSign * hl),
                new Vector3(0.3f, 0.55f, zSign * (hl + 0.4f)), 0.09f,
                C(0.14f, 0.14f, 0.16f));
            matte.Beam(new Vector3(-0.42f, 1.05f, zSign * hl),
                new Vector3(-0.3f, 0.55f, zSign * (hl + 0.4f)), 0.09f,
                C(0.14f, 0.14f, 0.16f));
        }

        // --- cab ends (v1.11 per-kind front shapes) ---
        if (head || tail)
        {
            float zSign = head ? 1f : -1f;
            float z = zSign * hl;
            bool streamlined = spec.CabStyle == 1 || spec.CabStyle == 4 ||
                spec.CabStyle == 5 || spec.CabStyle == 6;
            float nose = spec.NoseLen;
            if (streamlined)
            {
                // tapering nose layers; panorama (283) is rounder and
                // lower, HC85 (5) wears a black front, Haruka (6) has
                // the recessed inverse lower nose
                Color noseCol = spec.CabStyle == 5 ? spec.Front : body;
                paint.TaperBox(new Vector3(0f, 1.72f, z + zSign * 0.95f * nose),
                    new Vector3(spec.BodyW - 0.08f, 1.95f, 2.0f * nose),
                    zSign, 0.78f, 0.72f, -0.24f, noseCol);
                paint.TaperBox(new Vector3(0f, 2.82f, z + zSign * 0.55f * nose),
                    new Vector3(spec.BodyW - 0.06f, 1.2f, 1.25f * nose),
                    zSign, 0.84f, 0.8f, -0.1f, noseCol);
                if (spec.CabStyle == 6)
                    paint.TaperBox(new Vector3(0f, 1.12f, z + zSign * 1.28f * nose),
                        new Vector3(2.3f, 0.9f, 0.9f * nose), zSign, 0.66f,
                        0.6f, -0.2f, spec.Skirt); // inverse recess
                else
                    paint.TaperBox(new Vector3(0f, 1.08f, z + zSign * 1.5f * nose),
                        new Vector3(2.5f, 0.85f, 1.1f * nose), zSign, 0.72f,
                        0.66f, -0.14f, stripe);
                // sloped wraparound windshield with black surround
                matte.Box(new Vector3(0f, 2.86f, z + zSign * 1.1f * nose),
                    new Vector3(2.42f, 1.12f, 0.09f), 0f, zSign * 24f,
                    C(0.12f, 0.13f, 0.15f), false);
                glass.Box(new Vector3(0f, 2.86f, z + zSign * 1.14f * nose),
                    new Vector3(spec.CabStyle == 4 ? 2.42f : 2.28f,
                        spec.CabStyle == 4 ? 1.12f : 1.0f, 0.1f), 0f,
                    zSign * 24f, DarkGlass, false);
                if (spec.CabStyle != 4)
                    paint.Box(new Vector3(0f, 2.86f, z + zSign * 1.18f * nose),
                        new Vector3(0.14f, 1.05f, 0.12f), 0f, zSign * 24f,
                        noseCol, true);
                if (spec.CabStyle == 5)
                    // brown upper front band (HC85)
                    paint.Box(new Vector3(0f, 3.42f, z + zSign * 0.72f * nose),
                        new Vector3(2.3f, 0.34f, 0.5f), 0f, zSign * 18f,
                        stripe2, true);
            }
            else
            {
                // flat fronts: 0 gangway, 2 limited, 3 commuter with
                // black window surround, 7 high-cab gangway (287/271)
                float frontTop = spec.CabStyle == 7 ? shellTop + 0.18f
                    : shellTop;
                paint.Box(new Vector3(0f, (0.87f + frontTop) * 0.5f,
                    z + zSign * 0.2f),
                    new Vector3(spec.BodyW - 0.04f, frontTop - 0.87f, 0.44f),
                    0f, spec.Front);
                paint.Box(new Vector3(0f, frontTop + 0.02f, z + zSign * 0.34f),
                    new Vector3(spec.BodyW - 0.2f, 0.22f, 0.6f), 0f,
                    spec.Front);
                if (spec.CabStyle == 3)
                    // black window surround wrapping the cab windows
                    matte.Box(new Vector3(0f, 2.82f, z + zSign * 0.43f),
                        new Vector3(spec.BodyW - 0.14f, 1.24f, 0.08f), 0f,
                        C(0.13f, 0.14f, 0.16f));
                bool gangway = spec.CabStyle == 0 || spec.CabStyle == 3 ||
                    spec.CabStyle == 7;
                if (gangway)
                {
                    matte.Box(new Vector3(0f, 2.02f, z + zSign * 0.46f),
                        new Vector3(1.18f, 2.26f, 0.12f), 0f,
                        C(0.2f, 0.2f, 0.22f));
                    paint.Box(new Vector3(0f, 2.02f, z + zSign * 0.52f),
                        new Vector3(1.02f, 2.12f, 0.08f), 0f,
                        TokaidoRoute.Shade(spec.Front, 0.96f));
                    glass.Box(new Vector3(0f, 2.62f, z + zSign * 0.57f),
                        new Vector3(0.72f, 0.88f, 0.07f), 0f, DarkGlass);
                    matte.Box(new Vector3(0.42f, 1.95f, z + zSign * 0.58f),
                        new Vector3(0.07f, 0.5f, 0.07f), 0f,
                        C(0.55f, 0.56f, 0.58f));
                    // gangway bellows frame + fall-prevention plate
                    matte.Box(new Vector3(0f, 3.2f, z + zSign * 0.5f),
                        new Vector3(1.3f, 0.14f, 0.14f), 0f,
                        C(0.24f, 0.25f, 0.27f));
                }
                float winY = spec.CabStyle == 7 ? 2.95f : 2.82f;
                for (int side = 0; side < 2; side++)
                {
                    float x = gangway
                        ? (side == 0 ? 0.98f : -0.98f)
                        : (side == 0 ? 0.72f : -0.72f);
                    glass.Box(new Vector3(x, winY, z + zSign * 0.47f),
                        new Vector3(gangway ? 0.8f : 1.3f, 1.0f, 0.09f),
                        0f, DarkGlass);
                    // cab side window
                    glass.Box(new Vector3(side == 0 ? hw + 0.02f
                        : -(hw + 0.02f), winY, z - zSign * 0.55f),
                        new Vector3(0.07f, 0.85f, 0.9f), 0f, SideGlass);
                }
                if (!gangway)
                    paint.Box(new Vector3(0f, winY, z + zSign * 0.48f),
                        new Vector3(0.16f, 1.04f, 0.1f), 0f, spec.Front);
            }
            float faceZ = z + zSign * (streamlined ? 1.98f * nose : 0.46f);
            float faceW = streamlined ? 1.95f : spec.BodyW - 0.04f;
            // stripe band across the front at the side stripe height
            paint.Box(new Vector3(0f, spec.StripeY, faceZ),
                new Vector3(faceW, spec.StripeH, 0.1f), 0f, stripe);
            paint.Box(new Vector3(0f,
                spec.StripeY + spec.StripeH * 0.5f + 0.13f, faceZ),
                new Vector3(faceW, 0.18f, 0.1f), 0f, stripe2);
            // skirt plough in the kind's skirt colour + coupler cover
            matte.TaperBox(new Vector3(0f, 0.52f, z + zSign * 0.42f),
                new Vector3(2.55f, 0.72f, 0.85f), zSign, 0.82f, 0.7f,
                -0.08f, spec.Skirt);
            matte.Box(new Vector3(0f, 0.85f, faceZ),
                new Vector3(0.62f, 0.42f, 0.12f), 0f, spec.Skirt);
            // destination LED above the windshield, fine dot matrix
            float ledZ = z + zSign * (streamlined ? 1.24f * nose : 0.48f);
            float ledY = streamlined ? 3.42f : shellTop - 0.02f;
            matte.Box(new Vector3(0f, ledY, ledZ),
                new Vector3(1.7f, 0.38f, 0.1f), 0f, C(0.08f, 0.08f, 0.1f));
            for (int row = 0; row < 3; row++)
                for (int dot = 0; dot < 10; dot++)
                    if ((dot + row) % 3 != 1)
                        emissive.Box(new Vector3(-0.72f + dot * 0.16f,
                            ledY - 0.1f + row * 0.1f,
                            ledZ + zSign * 0.05f),
                            new Vector3(0.1f, 0.07f, 0.07f), 0f,
                            C(0.92f, 0.55f, 0.12f));
            // head / tail lights by kind layout, with lens rings;
            // emissive colours are capped below white so they do not
            // blow out in daylight
            Color headCol = C(0.94f, 0.88f, 0.72f);
            Color tailCol = C(0.88f, 0.16f, 0.12f);
            for (int side = 0; side < 2; side++)
            {
                float x = side == 0 ? hw - 0.38f : -(hw - 0.38f);
                if (spec.LightStyle == 2)
                {
                    // slim LED bar (225/321/323/HC85/M250)
                    matte.Box(new Vector3(x, 2.02f, faceZ),
                        new Vector3(0.66f, 0.3f, 0.12f), 0f,
                        C(0.12f, 0.13f, 0.15f));
                    emissive.Box(new Vector3(x, 2.02f,
                        faceZ + zSign * 0.07f),
                        new Vector3(0.54f, 0.16f, 0.07f), 0f,
                        head ? headCol : tailCol);
                }
                else if (spec.LightStyle == 1 || spec.LightStyle == 3)
                {
                    // vertical pair / upper+lower (locos, limited)
                    matte.Box(new Vector3(x, 2.12f, faceZ),
                        new Vector3(0.44f, 0.86f, 0.12f), 0f,
                        C(0.13f, 0.14f, 0.16f));
                    emissive.Cylinder(new Vector3(x, 2.34f,
                        faceZ + zSign * 0.07f), 0.14f, 0.08f, 2, 18,
                        head ? headCol : tailCol);
                    emissive.Cylinder(new Vector3(x, 1.9f,
                        faceZ + zSign * 0.07f), 0.12f, 0.08f, 2, 18,
                        head ? C(0.9f, 0.82f, 0.62f) : tailCol);
                    if (spec.LightStyle == 3)
                        emissive.Cylinder(new Vector3(x * 0.55f, 3.3f,
                            ledZ + zSign * 0.02f), 0.1f, 0.08f, 2, 14,
                            head ? headCol : tailCol);
                }
                else
                {
                    matte.Box(new Vector3(x, 1.98f, faceZ),
                        new Vector3(0.62f, 0.42f, 0.12f), 0f,
                        C(0.13f, 0.14f, 0.16f));
                    emissive.Cylinder(new Vector3(x - 0.16f, 1.98f,
                        faceZ + zSign * 0.07f), 0.13f, 0.08f, 2, 18,
                        head ? headCol : tailCol);
                    emissive.Cylinder(new Vector3(x + 0.16f, 1.98f,
                        faceZ + zSign * 0.07f), 0.11f, 0.08f, 2, 18,
                        head ? C(0.9f, 0.82f, 0.62f) : tailCol);
                }
                // handrail beside the cab door + step
                matte.Beam(new Vector3(side == 0 ? hw - 0.04f : -(hw - 0.04f),
                    1.1f, z + zSign * 0.3f),
                    new Vector3(side == 0 ? hw - 0.04f : -(hw - 0.04f),
                    2.9f, z + zSign * 0.3f), 0.06f, C(0.6f, 0.61f, 0.63f));
                matte.Box(new Vector3(side == 0 ? hw - 0.1f : -(hw - 0.1f),
                    0.72f, z + zSign * 0.2f), new Vector3(0.4f, 0.08f, 0.7f),
                    0f, C(0.42f, 0.43f, 0.45f));
            }
            // wipers (323 also has a gangway-door wiper)
            for (int side = 0; side < 2; side++)
            {
                float x = side == 0 ? 0.72f : -0.72f;
                float wz = z + zSign * (streamlined ? 1.22f * nose : 0.54f);
                matte.Beam(new Vector3(x, 2.38f, wz),
                    new Vector3(x + (side == 0 ? -0.34f : 0.34f), 3.18f, wz),
                    0.055f, C(0.12f, 0.12f, 0.14f));
                matte.Beam(new Vector3(x, 2.38f, wz),
                    new Vector3(x + (side == 0 ? 0.1f : -0.1f), 2.2f, wz),
                    0.07f, C(0.2f, 0.2f, 0.22f));
            }
            if (kind == 31)
                matte.Beam(new Vector3(0.18f, 2.3f, z + zSign * 0.62f),
                    new Vector3(-0.16f, 3.05f, z + zSign * 0.62f), 0.05f,
                    C(0.12f, 0.12f, 0.14f));
            // number plate with digit bars + front logo plate
            matte.Box(new Vector3(0.95f, 0.98f, faceZ),
                new Vector3(0.85f, 0.27f, 0.08f), 0f, C(0.16f, 0.17f, 0.2f));
            for (int digit = 0; digit < 4; digit++)
                emissive.Box(new Vector3(0.68f + digit * 0.18f, 0.98f,
                    faceZ + zSign * 0.045f), new Vector3(0.1f, 0.17f, 0.05f),
                    0f, C(0.88f, 0.89f, 0.9f));
            paint.Box(new Vector3(-0.95f, 0.98f, faceZ),
                new Vector3(0.6f, 0.3f, 0.08f), 0f, stripe);
        }

        BuildBogie(matte, -len * 0.36f, carIndex % 2 == 0);
        BuildBogie(matte, len * 0.36f, carIndex % 2 == 1);
    }

    private static void BuildM250Cab(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder paint, TokaidoMeshBuilder emissive,
        TokaidoMeshBuilder glass, bool head)
    {
        float zSign = head ? 1f : -1f;
        float z = zSign * (CarLength * 0.5f - 0.55f);
        paint.TaperBox(new Vector3(0f, 2.18f, z),
            new Vector3(2.85f, 2.72f, 1.5f), zSign, 0.86f, 0.9f, -0.06f,
            C(0.88f, 0.89f, 0.9f));
        paint.Box(new Vector3(0f, 1.36f, z + zSign * 0.78f),
            new Vector3(2.5f, 0.6f, 0.1f), 0f, C(0.75f, 0.2f, 0.18f));
        glass.Box(new Vector3(0f, 2.92f, z + zSign * 0.74f),
            new Vector3(2.25f, 0.95f, 0.1f), 0f, zSign * 14f, DarkGlass, false);
        matte.Box(new Vector3(0f, 3.44f, z + zSign * 0.6f),
            new Vector3(1.5f, 0.34f, 0.1f), 0f, C(0.08f, 0.08f, 0.1f));
        for (int row = 0; row < 3; row++)
            for (int dot = 0; dot < 8; dot++)
                if ((dot + row) % 3 != 1)
                    emissive.Box(new Vector3(-0.56f + dot * 0.16f,
                        3.34f + row * 0.1f, z + zSign * 0.66f),
                        new Vector3(0.1f, 0.07f, 0.07f), 0f,
                        C(0.92f, 0.55f, 0.12f));
        for (int side = 0; side < 2; side++)
        {
            matte.Box(new Vector3(side == 0 ? 1.02f : -1.02f, 1.95f,
                z + zSign * 0.78f), new Vector3(0.6f, 0.34f, 0.1f), 0f,
                C(0.13f, 0.14f, 0.16f));
            emissive.Box(new Vector3(side == 0 ? 1.02f : -1.02f, 1.95f,
                z + zSign * 0.84f), new Vector3(0.48f, 0.18f, 0.07f), 0f,
                C(0.94f, 0.88f, 0.72f));
            // side cab window + blue lower band + wiper
            glass.Box(new Vector3(side == 0 ? 1.44f : -1.44f, 2.9f,
                z - zSign * 0.5f), new Vector3(0.07f, 0.8f, 0.85f), 0f,
                SideGlass);
            paint.Box(new Vector3(side == 0 ? 1.44f : -1.44f, 1.05f,
                z - zSign * 0.3f), new Vector3(0.07f, 0.3f, 1.6f), 0f,
                C(0.14f, 0.3f, 0.62f));
            matte.Beam(new Vector3(side == 0 ? 0.6f : -0.6f, 2.55f,
                z + zSign * 0.82f),
                new Vector3(side == 0 ? 0.3f : -0.3f, 3.3f,
                z + zSign * 0.82f), 0.055f, C(0.12f, 0.12f, 0.14f));
        }
        matte.TaperBox(new Vector3(0f, 0.52f, z + zSign * 0.55f),
            new Vector3(2.55f, 0.72f, 0.85f), zSign, 0.82f, 0.7f, -0.08f,
            C(0.3f, 0.31f, 0.33f));
        matte.ArcRoof(new Vector3(0f, 3.5f, z - zSign * 0.4f), 2.5f, 1.8f,
            0.3f, RoofGrey);
    }

    private static void BuildLocomotive(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder paint, TokaidoMeshBuilder emissive,
        TokaidoMeshBuilder glass, int kind)
    {
        bool shunter = kind == 15 || kind == 16; // HD300 / DD200
        float len = shunter ? CarLength * 0.72f : CarLength - 0.6f;
        float hl = len * 0.5f;
        VehicleSpec spec = SpecFor(kind);
        Color body = spec.Body;
        Color band = spec.Stripe;

        // main hood / body with chamfers and roof
        paint.Box(new Vector3(0f, 2.18f, 0f), new Vector3(2.88f, 2.62f, len),
            0f, body);
        for (int side = 0; side < 2; side++)
        {
            float x = side == 0 ? 1.4f : -1.4f;
            paint.Box(new Vector3(x, 3.42f, 0f), new Vector3(0.3f, 0.3f, len),
                0f, 0f, 45f, body, true);
            float xo = side == 0 ? 1.455f : -1.455f;
            paint.Box(new Vector3(xo, 1.52f, 0f), new Vector3(0.07f, 0.46f, len),
                0f, band);
            paint.Box(new Vector3(xo, 2.02f, 0f), new Vector3(0.07f, 0.14f, len),
                0f, TokaidoRoute.Shade(body, 0.7f));
            // bodyside grilles / louvres and access doors
            for (float z = -hl * 0.78f; z <= hl * 0.78f; z += 1.85f)
            {
                matte.Box(new Vector3(xo, 2.78f, z),
                    new Vector3(0.06f, 0.92f, 1.35f), 0f, C(0.13f, 0.2f, 0.32f));
                for (int louvre = 0; louvre < 4; louvre++)
                    matte.Box(new Vector3(xo, 2.48f + louvre * 0.2f, z),
                        new Vector3(0.08f, 0.07f, 1.3f), 0f,
                        C(0.3f, 0.38f, 0.5f));
            }
            // walkway + handrail stanchions
            matte.Box(new Vector3(side == 0 ? 1.52f : -1.52f, 1.02f, 0f),
                new Vector3(0.24f, 0.08f, len), 0f, C(0.3f, 0.31f, 0.33f));
            for (float z = -hl * 0.9f; z <= hl * 0.9f; z += 1.5f)
                matte.Beam(new Vector3(side == 0 ? 1.58f : -1.58f, 1.05f, z),
                    new Vector3(side == 0 ? 1.58f : -1.58f, 1.95f, z), 0.05f,
                    C(0.62f, 0.63f, 0.65f));
            matte.Beam(new Vector3(side == 0 ? 1.58f : -1.58f, 1.95f, -hl * 0.92f),
                new Vector3(side == 0 ? 1.58f : -1.58f, 1.95f, hl * 0.92f),
                0.05f, C(0.62f, 0.63f, 0.65f));
            // number plate with digit bars + logo panel + cab window
            matte.Box(new Vector3(xo, 2.2f, hl * 0.8f),
                new Vector3(0.06f, 0.34f, 1.15f), 0f, C(0.14f, 0.15f, 0.18f));
            for (int digit = 0; digit < 5; digit++)
                emissive.Box(new Vector3(xo, 2.2f,
                    hl * 0.8f - 0.4f + digit * 0.2f),
                    new Vector3(0.075f, 0.2f, 0.11f), 0f,
                    C(0.88f, 0.89f, 0.9f));
            paint.Box(new Vector3(xo, 2.24f, -hl * 0.55f),
                new Vector3(0.06f, 0.52f, 2.3f), 0f,
                TokaidoRoute.Shade(band, 0.96f));
            paint.Box(new Vector3(xo, 2.24f, -hl * 0.55f),
                new Vector3(0.075f, 0.3f, 1.9f), 0f,
                TokaidoRoute.Shade(body, 0.82f));
            if (!shunter)
                glass.Box(new Vector3(xo, 2.92f, hl * 0.86f),
                    new Vector3(0.07f, 0.85f, 0.95f), 0f, SideGlass);
            // bodyside panel seams
            for (float pz = -hl * 0.9f; pz <= hl * 0.9f; pz += 2.2f)
                matte.Box(new Vector3(xo, 2.2f, pz),
                    new Vector3(0.04f, 2.2f, 0.045f), 0f,
                    TokaidoRoute.Shade(body, 0.78f));
        }
        matte.ArcRoof(new Vector3(0f, 3.48f, 0f), 2.6f, len, 0.3f, RoofGrey);
        matte.Box(new Vector3(0f, 0.62f, 0f), new Vector3(2.66f, 0.52f, len),
            0f, UnderGrey);
        // roof equipment: resistor grids / fans / exhaust, plus
        // EF510 high-voltage bushings and insulator stacks
        for (int i = 0; i < 3; i++)
        {
            matte.Box(new Vector3(0f, 3.78f, -3.2f + i * 3.2f),
                new Vector3(1.8f, 0.26f, 2.4f), 0f, C(0.5f, 0.51f, 0.53f));
            matte.Cylinder(new Vector3(0f, 3.94f, -3.2f + i * 3.2f), 0.62f,
                0.08f, 1, 20, C(0.32f, 0.33f, 0.35f));
            for (int rib = 0; rib < 5; rib++)
                matte.Box(new Vector3(0f, 3.93f,
                    -4.1f + i * 3.2f + rib * 0.45f),
                    new Vector3(1.84f, 0.05f, 0.1f), 0f,
                    C(0.42f, 0.43f, 0.45f));
        }
        if (kind == 14)
            for (int i = 0; i < 3; i++)
            {
                matte.Cylinder(new Vector3(-0.6f + i * 0.6f, 4.05f, 0f),
                    0.14f, 0.5f, 1, 14, C(0.55f, 0.4f, 0.34f));
                matte.Cylinder(new Vector3(-0.6f + i * 0.6f, 4.18f, 0f),
                    0.2f, 0.08f, 1, 14, C(0.62f, 0.46f, 0.4f));
            }

        // cab ends
        for (int end = 0; end < 2; end++)
        {
            float zSign = end == 0 ? 1f : -1f;
            float z = zSign * hl;
            paint.TaperBox(new Vector3(0f, 2.2f, z + zSign * 0.24f),
                new Vector3(2.86f, 2.6f, 0.55f), zSign, 0.94f, 0.97f, 0f, body);
            for (int side = 0; side < 2; side++)
            {
                float x = side == 0 ? 0.66f : -0.66f;
                glass.Box(new Vector3(x, 2.92f, z + zSign * 0.54f),
                    new Vector3(1.12f, 0.92f, 0.09f), 0f, DarkGlass);
                matte.Beam(new Vector3(x, 2.52f, z + zSign * 0.6f),
                    new Vector3(x + (side == 0 ? -0.3f : 0.3f), 3.28f,
                    z + zSign * 0.6f), 0.05f, C(0.12f, 0.12f, 0.14f));
                float lx = side == 0 ? 1.08f : -1.08f;
                matte.Box(new Vector3(lx, 2.0f, z + zSign * 0.54f),
                    new Vector3(0.58f, 0.4f, 0.12f), 0f, C(0.14f, 0.14f, 0.16f));
                emissive.Cylinder(new Vector3(lx, 2.0f, z + zSign * 0.62f),
                    0.15f, 0.09f, 2, 18, C(0.94f, 0.88f, 0.72f));
                emissive.Cylinder(new Vector3(lx, 1.58f, z + zSign * 0.6f),
                    0.1f, 0.09f, 2, 14, C(0.88f, 0.18f, 0.14f));
            }
            paint.Box(new Vector3(0f, 1.52f, z + zSign * 0.54f),
                new Vector3(2.7f, 0.46f, 0.1f), 0f, band);
            matte.TaperBox(new Vector3(0f, 0.55f, z + zSign * 0.4f),
                new Vector3(2.6f, 0.75f, 0.8f), zSign, 0.85f, 0.72f, -0.08f,
                C(0.26f, 0.27f, 0.29f));
            // coupler + hoses + multiple-unit jumper
            matte.Box(new Vector3(0f, 0.85f, zSign * (hl + 0.55f)),
                new Vector3(0.36f, 0.32f, 0.7f), 0f, BogieBlack);
            matte.Beam(new Vector3(0.5f, 1.15f, zSign * hl),
                new Vector3(0.34f, 0.58f, zSign * (hl + 0.62f)), 0.09f,
                C(0.14f, 0.14f, 0.16f));
            matte.Beam(new Vector3(-0.5f, 1.15f, zSign * hl),
                new Vector3(-0.34f, 0.58f, zSign * (hl + 0.62f)), 0.09f,
                C(0.14f, 0.14f, 0.16f));
        }

        if (shunter)
        {
            // centre cab with all-round glazing, bonnets, exhaust stack,
            // warning-striped buffer beams
            paint.Box(new Vector3(0f, 3.3f, 0f), new Vector3(2.55f, 1.35f, 2.7f),
                0f, body);
            matte.ArcRoof(new Vector3(0f, 3.95f, 0f), 2.45f, 2.9f, 0.26f,
                RoofGrey);
            for (int end = 0; end < 2; end++)
            {
                float zs = end == 0 ? 1f : -1f;
                glass.Box(new Vector3(0f, 3.5f, zs * 1.37f),
                    new Vector3(2.15f, 0.8f, 0.09f), 0f, DarkGlass);
                matte.Box(new Vector3(0f, 0.78f, zs * (hl + 0.1f)),
                    new Vector3(2.75f, 0.72f, 0.26f), 0f, C(0.95f, 0.75f, 0.15f));
                for (int stripeI = 0; stripeI < 4; stripeI++)
                    matte.Box(new Vector3(-0.95f + stripeI * 0.63f, 0.78f,
                        zs * (hl + 0.25f)), new Vector3(0.3f, 0.72f, 0.06f),
                        0f, 0f, 32f, C(0.16f, 0.16f, 0.18f), false);
            }
            for (int side = 0; side < 2; side++)
                glass.Box(new Vector3(side == 0 ? 1.29f : -1.29f, 3.5f, 0f),
                    new Vector3(0.09f, 0.8f, 2.2f), 0f, DarkGlass);
            matte.Cylinder(new Vector3(0f, 4.05f, -2.1f), 0.3f, 0.85f, 1, 12,
                C(0.24f, 0.25f, 0.27f));
            emissive.Box(new Vector3(0f, 4.35f, 0f),
                new Vector3(0.34f, 0.24f, 0.34f), 0f, C(1f, 0.6f, 0.15f));
        }
        else
        {
            BuildPantograph(matte, -3.5f, spec.PantoStyle == 0, 3.72f);
            BuildPantograph(matte, 3.5f, spec.PantoStyle == 0, 3.72f);
        }

        // three powered bogies (EF class) / two for shunters
        if (shunter)
        {
            BuildBogie(matte, -len * 0.34f, true);
            BuildBogie(matte, len * 0.34f, true);
        }
        else
        {
            BuildBogie(matte, -len * 0.38f, true);
            BuildBogie(matte, 0f, true);
            BuildBogie(matte, len * 0.38f, true);
        }
        // fuel / battery boxes and air reservoirs
        matte.Cylinder(new Vector3(0.7f, 0.5f, 1.9f), 0.32f, 2.6f, 2, 12,
            C(0.36f, 0.37f, 0.39f));
        matte.Box(new Vector3(-0.55f, 0.52f, -1.9f),
            new Vector3(1.4f, 0.6f, 2.8f), 0f, UnderGrey);
    }

    private static void BuildWagon(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder paint, int index)
    {
        float len = CarLength - 0.7f;
        float hl = len * 0.5f;
        // underframe with solebars, brake cylinder and reservoir
        matte.Box(new Vector3(0f, 0.88f, 0f), new Vector3(2.66f, 0.34f, len),
            0f, C(0.26f, 0.27f, 0.29f));
        for (int side = 0; side < 2; side++)
            matte.Box(new Vector3(side == 0 ? 1.36f : -1.36f, 0.72f, 0f),
                new Vector3(0.14f, 0.5f, len), 0f, C(0.2f, 0.21f, 0.23f));
        matte.Cylinder(new Vector3(0.6f, 0.55f, 0f), 0.28f, 2.2f, 2, 12,
            C(0.34f, 0.35f, 0.37f));
        matte.Box(new Vector3(-0.6f, 0.55f, 1.8f),
            new Vector3(1.0f, 0.5f, 1.6f), 0f, UnderGrey);
        Color[] containerColors =
        {
            C(0.2f, 0.45f, 0.75f), C(0.75f, 0.4f, 0.18f), C(0.35f, 0.6f, 0.4f),
            C(0.7f, 0.7f, 0.72f), C(0.55f, 0.3f, 0.55f), C(0.78f, 0.68f, 0.28f)
        };
        // v1.11 loading patterns: 12ft x5 on alternate wagons,
        // 31ft x2 otherwise, as on Koki 107 workings
        int boxCount = index % 2 == 0 ? 5 : 2;
        for (int i = 0; i < boxCount; i++)
        {
            float z = boxCount == 5
                ? -len * 0.4f + i * len * 0.2f
                : (i == 0 ? -len * 0.26f : len * 0.26f);
            float clen = boxCount == 5 ? len * 0.185f : len * 0.46f;
            Color col = containerColors[(index + i) % containerColors.Length];
            paint.Box(new Vector3(0f, 2.18f, z),
                new Vector3(2.52f, 2.18f, clen), 0f, col);
            // corrugated sides, corner posts, door end with locking rods
            for (float rib = -clen * 0.44f; rib <= clen * 0.44f; rib += 0.42f)
                for (int side = 0; side < 2; side++)
                    paint.Box(new Vector3(side == 0 ? 1.28f : -1.28f, 2.18f,
                        z + rib), new Vector3(0.07f, 2.1f, 0.2f), 0f,
                        TokaidoRoute.Shade(col, 0.84f));
            for (int side = 0; side < 2; side++)
            {
                paint.Box(new Vector3(side == 0 ? 1.28f : -1.28f, 3.22f, z),
                    new Vector3(0.08f, 0.14f, clen), 0f,
                    TokaidoRoute.Shade(col, 0.78f));
                paint.Box(new Vector3(side == 0 ? 1.28f : -1.28f, 1.16f, z),
                    new Vector3(0.08f, 0.16f, clen), 0f,
                    TokaidoRoute.Shade(col, 0.78f));
                // white data panel + logo bars + top corner castings
                matte.Box(new Vector3(side == 0 ? 1.3f : -1.3f, 2.5f,
                    z - clen * 0.3f), new Vector3(0.05f, 0.62f, 1.1f), 0f,
                    C(0.88f, 0.89f, 0.9f));
                for (int bar = 0; bar < 3; bar++)
                    paint.Box(new Vector3(side == 0 ? 1.31f : -1.31f,
                        2.62f - bar * 0.22f, z + clen * 0.22f),
                        new Vector3(0.05f, 0.12f, clen * 0.42f), 0f,
                        TokaidoRoute.Shade(col, 0.72f));
            }
            for (int end = 0; end < 2; end++)
            {
                float ez = z + (end == 0 ? -clen * 0.5f : clen * 0.5f);
                for (int rod = 0; rod < 4; rod++)
                    matte.Beam(new Vector3(-0.9f + rod * 0.6f, 1.2f, ez),
                        new Vector3(-0.9f + rod * 0.6f, 3.16f, ez), 0.07f,
                        C(0.42f, 0.43f, 0.45f));
                matte.Box(new Vector3(0f, 2.18f, ez),
                    new Vector3(0.08f, 2.18f, 0.08f), 0f,
                    TokaidoRoute.Shade(col, 0.7f));
            }
            // twist locks
            for (int side = 0; side < 2; side++)
                for (int end = 0; end < 2; end++)
                    matte.Box(new Vector3(side == 0 ? 1.15f : -1.15f, 1.08f,
                        z + (end == 0 ? -clen * 0.46f : clen * 0.46f)),
                        new Vector3(0.24f, 0.2f, 0.24f), 0f, BogieBlack);
        }
        // couplers and hoses
        for (int end = 0; end < 2; end++)
        {
            float zSign = end == 0 ? 1f : -1f;
            matte.Box(new Vector3(0f, 0.85f, zSign * (hl + 0.3f)),
                new Vector3(0.34f, 0.3f, 0.62f), 0f, BogieBlack);
            matte.Beam(new Vector3(0.45f, 1.05f, zSign * hl),
                new Vector3(0.3f, 0.55f, zSign * (hl + 0.38f)), 0.09f,
                C(0.14f, 0.14f, 0.16f));
        }
        BuildBogie(matte, -len * 0.36f, false);
        BuildBogie(matte, len * 0.36f, false);
    }

    // ------------------------------------------------------------------
    // Train placement. Cars sit in the scaled world root, so positions
    // are local (design metres). Each car pitches/rolls from its two
    // bogie points, which is how gradient, curve and cant tilt appear.
    // ------------------------------------------------------------------
    public delegate Vector3 RoutePos(float s);
    public delegate float RouteRoll(float s);

    // Vehicle vibration scale from the player's shake setting
    // (weak 0.35 / standard 1 / strong 2.2). Set by the game.
    public static float ShakeScale = 0.35f;

    public static void PlaceCars(List<Transform> cars, float frontS,
        RoutePos posAt, RouteRoll rollAt, int direction, float speedKmh)
    {
        for (int i = 0; i < cars.Count; i++)
        {
            float carFront = frontS - direction * i * CarLength;
            float carCentre = carFront - direction * CarLength * 0.5f;
            float bogieA = carCentre + direction * CarLength * 0.34f;
            float bogieB = carCentre - direction * CarLength * 0.34f;
            Vector3 pa = posAt(bogieA);
            Vector3 pb = posAt(bogieB);
            Vector3 centre = (pa + pb) * 0.5f;
            Vector3 forward = pa - pb;
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            Quaternion rot = Quaternion.LookRotation(forward.normalized,
                Vector3.up);
            float roll = rollAt(carCentre);
            // Outward lean from speed on a curve: away from the curve
            // centre, so its sign follows the curvature sign (v1.4
            // always leaned the same way, which fought the cant on
            // one hand of curve and added a visible lurch).
            float v = speedKmh / 3.6f;
            float curvature = TokaidoRoute.CurvatureAt(carCentre);
            float outwardMag = TokaidoRoute.Clamp(
                v * v * Math.Abs(curvature) * 0.35f, 0f, 1.7f);
            float outward = curvature > 0f ? -outwardMag : outwardMag;
            // Local +Z is the travel direction; roof toward +lateral
            // needs +roll facing +s and -roll facing -s.
            rot = rot * Quaternion.Euler(0f, 0f,
                (roll + outward) * direction);
            // Joint-rhythm vibration: 25 m rail joints, a few mm at
            // speed (v1.4 was 20 mm at ~5 Hz, a main shake source).
            float vib = ShakeScale *
                Math.Min(0.006f, speedKmh * 0.00004f) *
                (float)Math.Sin(carCentre * 0.2513f + i * 0.7f);
            cars[i].localPosition = centre + new Vector3(0f, vib, 0f);
            cars[i].localRotation = rot;
            var anim = cars[i].gameObject.GetComponent<TokaidoTrainCarAnim>();
            if (anim != null)
                anim.UpdateTrack(carCentre,
                    TokaidoRoute.CurvatureAt(carCentre), direction);
        }
    }

    public static void PlaceCars(List<Transform> cars, float frontS,
        Func<float, float> lateralAt, int direction, float speedKmh)
    {
        PlaceCars(cars, frontS,
            delegate(float s) { return TokaidoRoute.Pos(s, lateralAt(s)); },
            delegate(float s) { return TokaidoRoute.CantRollDeg(s); },
            direction, speedKmh);
    }

    // yard placement at a fixed height
    public static void PlaceCarsFixedY(List<Transform> cars, float frontS,
        Func<float, float> lateralAt, int direction, float y)
    {
        PlaceCars(cars, frontS,
            delegate(float s)
            {
                Vector3 p = TokaidoRoute.GroundPos(s, lateralAt(s));
                p.y = y;
                return p;
            },
            delegate(float s) { return 0f; },
            direction, 0f);
    }

    public static void PlaceCarsTorikai(List<Transform> cars, float frontS,
        Func<float, float> lateralAt, int direction, float speedKmh)
    {
        PlaceCars(cars, frontS,
            delegate(float s)
            {
                return TokaidoRoute.TorikaiPos(s, lateralAt(s));
            },
            delegate(float s) { return 0f; },
            direction, speedKmh);
    }

    // ------------------------------------------------------------------
    // Other trains: up inner (ordinary), up outer (rapid / limited
    // express), freight on the freight pair. They wrap at the ends but
    // never reappear within sight of the player.
    // ------------------------------------------------------------------
    private void SpawnOtherTrains()
    {
        if (TokaidoRoute.IsLoop)
        {
            // Loop line: 323 ordinary both ways, 221/223/225 direct
            // rapids, a 103 in period orange as a special working.
            int[] innerKinds = { 31, 31, 33, 31, 5, 31, 26, 31 };
            int[] outerKinds = { 31, 24, 31, 27, 25, 31, 28, 32 };
            for (int i = 0; i < 8; i++)
            {
                otherTrains.Add(new OtherTrain
                {
                    Cars = BuildTrain(transform, innerKinds[i], 8),
                    S = 1200f + i * 2700f,
                    SpeedKmh = -72f,
                    Lateral = 2.3f, TrackIndex = 0,
                    Direction = -1
                });
                otherTrains.Add(new OtherTrain
                {
                    Cars = BuildTrain(transform, outerKinds[i], 8),
                    S = 2400f + i * 2700f,
                    SpeedKmh = 72f,
                    Lateral = -2.3f, TrackIndex = 1,
                    Direction = 1
                });
            }
        }
        else
        {
            int[] upInner = { 3, 33, 22, 3, 4, 23 };
            int[] upOuter = { 0, 32, 8, 2, 9, 32 };
            for (int i = 0; i < 6; i++)
            {
                otherTrains.Add(new OtherTrain
                {
                    Cars = BuildTrain(transform, upInner[i],
                        upInner[i] == 22 || upInner[i] == 23 ? 6
                        : (upInner[i] == 4 ? 8
                        : (upInner[i] == 33 ? 4 : 7))),
                    S = 4000f + i * 11500f,
                    SpeedKmh = 95f,
                    Lateral = TokaidoRoute.UpInner, TrackIndex = 2,
                    Direction = -1
                });
                otherTrains.Add(new OtherTrain
                {
                    Cars = BuildTrain(transform, upOuter[i], 8),
                    S = 9000f + i * 11000f,
                    SpeedKmh = 120f,
                    Lateral = TokaidoRoute.UpOuter, TrackIndex = 3,
                    Direction = -1
                });
            }
            int[] freightKinds = { 13, 34, 20, 35 };
            for (int i = 0; i < 4; i++)
            {
                otherTrains.Add(new OtherTrain
                {
                    Cars = BuildTrain(transform, freightKinds[i],
                        freightKinds[i] >= 34 ? 9 : 9),
                    S = 8000f + i * 17000f,
                    SpeedKmh = i % 2 == 0 ? 80f : -80f,
                    Lateral = i % 2 == 0
                        ? TokaidoRoute.FreightDown : TokaidoRoute.FreightUp,
                    TrackIndex = i % 2 == 0 ? 4 : 5,
                    Direction = i % 2 == 0 ? 1 : -1,
                    Freight = true
                });
            }
        }
        for (int i = 0; i < otherTrains.Count; i++)
            PlaceOther(otherTrains[i]);
    }

    private void PlaceOther(OtherTrain train)
    {
        float lat = train.Lateral;
        int trackIndex = train.TrackIndex;
        bool freight = train.Freight;
        PlaceCars(train.Cars, train.S,
            delegate(float s)
            {
                float baseLat = trackIndex >= 0
                    ? TokaidoRoute.TrackLateralAt(trackIndex, s) : lat;
                baseLat += freight ? TokaidoRoute.FreightBypass(s) : 0f;
                Vector3 pos = TokaidoRoute.Pos(s, baseLat);
                if (trackIndex >= 0)
                    pos.y += TokaidoRoute.TrackHeightAt(trackIndex, s);
                return pos;
            },
            delegate(float s) { return TokaidoRoute.CantRollDeg(s); },
            train.Direction, Math.Abs(train.SpeedKmh));
    }

    private void TickOtherTrains(float dt, float playerS)
    {
        for (int i = 0; i < otherTrains.Count; i++)
        {
            OtherTrain train = otherTrains[i];
            train.S += train.SpeedKmh / 3.6f * dt;
            float len = train.Cars.Count * CarLength;
            if (TokaidoRoute.IsLoop)
            {
                train.S = TokaidoRoute.WrapS(train.S);
            }
            else
            {
                bool wrapped = false;
                float wrapTarget = 0f;
                if (train.Direction < 0 && train.S < -len)
                {
                    wrapTarget = TokaidoRoute.TotalLength + len;
                    wrapped = true;
                }
                else if (train.Direction > 0 &&
                         train.S > TokaidoRoute.TotalLength + len)
                {
                    wrapTarget = -len;
                    wrapped = true;
                }
                if (wrapped)
                {
                    // do not materialise near the player
                    if (Math.Abs(wrapTarget - playerS) < viewDistance + 600f)
                    {
                        train.S = train.Direction < 0 ? -len - 50f
                            : TokaidoRoute.TotalLength + len + 50f;
                    }
                    else
                    {
                        train.S = wrapTarget;
                    }
                }
            }
            bool near = Math.Abs(TokaidoRoute.DeltaS(playerS, train.S)) <
                viewDistance + 500f;
            for (int c = 0; c < train.Cars.Count; c++)
            {
                if (train.Cars[c].gameObject.activeSelf != near)
                    train.Cars[c].gameObject.SetActive(near);
            }
            if (near) PlaceOther(train);
        }
    }

    // ------------------------------------------------------------------
    // Road cars on the parallel roads. North-side cars only run where
    // the north road exists (not through the yard / freight terminals).
    // ------------------------------------------------------------------
    private void SpawnRoadCars()
    {
        // v1.7: structure-pack sedans in all 12 colour/direction
        // variants (plain = front -Z, b = front +Z), replacing the
        // procedural boxes. 36 cars x ~694 triangles, shown only
        // within view distance.
        var rng = new TokaidoRoute.Rng(4242);
        for (int i = 0; i < 36; i++)
        {
            bool south = i % 2 == 0;
            int dir = south ? 1 : -1;
            float lat = south
                ? TokaidoRoute.RoadSouthLateral - 1.9f
                : TokaidoRoute.RoadNorthLateral + 1.9f;
            string name = ParkedCarNames[i % ParkedCarNames.Length];
            var root = new GameObject("RoadCar");
            root.transform.SetParent(transform, false);
            Transform model = TokaidoTrainModel.CreateStructure(
                root.transform, name);
            float yawOffset = 0f;
            if (model != null)
            {
                yawOffset = name.EndsWith("b") ? 0f : 180f;
            }
            else
            {
                // fallback box if the pack asset is missing
                var matte = new TokaidoMeshBuilder();
                matte.SetTexture(TokaidoMeshBuilder.TexPlain);
                matte.Box(new Vector3(0f, 0.55f, 0f),
                    new Vector3(1.75f, 0.62f, 4.3f), 0f,
                    C(0.8f, 0.8f, 0.82f));
                matte.Box(new Vector3(0f, 1.05f, -0.15f),
                    new Vector3(1.6f, 0.55f, 2.2f), 0f,
                    C(0.25f, 0.36f, 0.48f));
                TokaidoMaterials.MeshObject("Body", root.transform,
                    matte, TokaidoMaterials.Paint, true);
            }
            float minS = south ? 200f : 40500f;
            float maxS = south ? TokaidoRoute.TotalLength - 200f
                : TokaidoRoute.TotalLength - 200f;
            if (!south && i % 4 == 1)
            {
                minS = 200f;
                maxS = 32400f;
            }
            if (TokaidoRoute.IsLoop)
            {
                minS = 100f;
                maxS = TokaidoRoute.TotalLength - 100f;
            }
            roadCars.Add(new RoadCar
            {
                Root = root.transform,
                S = rng.Range(minS, maxS),
                SpeedKmh = rng.Range(32f, 52f),
                Lateral = lat,
                Direction = dir,
                MinS = minS,
                MaxS = maxS,
                YawOffset = yawOffset
            });
        }
        for (int i = 0; i < roadCars.Count; i++)
            PlaceRoadCar(roadCars[i]);
    }

    private void PlaceRoadCar(RoadCar car)
    {
        Vector3 p = TokaidoRoute.GroundPos(car.S, car.Lateral);
        p.y += 0.05f;
        car.Root.localPosition = p;
        float yaw = TokaidoRoute.YawAt(car.S, car.Lateral) +
            car.YawOffset;
        if (car.Direction < 0) yaw += 180f;
        car.Root.localRotation = Quaternion.Euler(0f, yaw, 0f);
    }

    private void TickRoadCars(float dt, float playerS)
    {
        for (int i = 0; i < roadCars.Count; i++)
        {
            RoadCar car = roadCars[i];
            car.S += car.Direction * car.SpeedKmh / 3.6f * dt;
            if (car.S > car.MaxS || car.S < car.MinS)
            {
                float target = car.Direction > 0 ? car.MinS : car.MaxS;
                if (Math.Abs(target - playerS) > viewDistance + 400f)
                    car.S = target;
                else
                    car.S = car.Direction > 0 ? car.MaxS : car.MinS;
            }
            bool near = Math.Abs(TokaidoRoute.DeltaS(playerS, car.S)) <
                viewDistance;
            if (car.Root.gameObject.activeSelf != near)
                car.Root.gameObject.SetActive(near);
            if (near) PlaceRoadCar(car);
        }
    }

    // ------------------------------------------------------------------
    // Osaka Freight Terminal (Torikai) and its branch from Suita
    // Freight Terminal. Built in the branch spline's own coordinates:
    // lateral 0 is the branch centreline, positive toward the Shinkansen
    // side (south), negative toward the Ai River (north).
    // Player arrival track is handling track 3 at lateral +6.
    // ------------------------------------------------------------------
    public const float TorikaiPlayerLateral = 6f;

    private void BuildTorikai(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder shiny, TokaidoMeshBuilder emissive,
        TokaidoMeshBuilder glass, TokaidoMeshBuilder water,
        ref TokaidoRoute.Rng rng)
    {
        float len = TokaidoRoute.TorikaiLength;
        float termStart = len - 900f;
        emissive.SetTexture(TokaidoMeshBuilder.TexPlain);
        glass.SetTexture(TokaidoMeshBuilder.TexPlain);
        // branch single track with catenary and viaduct where elevated
        for (float b = 0f; b < len; b += 25f)
        {
            Vector3 a = TokaidoRoute.TorikaiPos(b, 0f);
            Vector3 bb = TokaidoRoute.TorikaiPos(b + 25f, 0f);
            matte.SetTexture(TokaidoMeshBuilder.TexBallast);
            matte.Ribbon(a, bb, 4.4f, -0.22f, C(0.43f, 0.41f, 0.38f));
            for (int r = 0; r < 2; r++)
            {
                float off = r == 0 ? -0.72f : 0.72f;
                Vector3 ra = TokaidoRoute.TorikaiPos(b, off);
                Vector3 rb = TokaidoRoute.TorikaiPos(b + 25f, off);
                shiny.Ribbon(ra, rb, 0.11f, 0.05f, C(0.84f, 0.87f, 0.9f));
            }
            matte.Ribbon(a, bb, 0.06f, TokaidoRoute.WireHeight,
                C(0.18f, 0.18f, 0.19f));
            if (a.y > 4.5f && b < termStart - 200f)
            {
                matte.SetTexture(TokaidoMeshBuilder.TexConcrete);
                matte.Box(new Vector3(a.x, a.y - 0.9f, a.z),
                    new Vector3(8.6f, 1.2f, 25.4f),
                    TokaidoRoute.TorikaiYawAt(b), C(0.58f, 0.58f, 0.57f));
                if (((int)(b / 25f)) % 3 == 0)
                    matte.Box(new Vector3(a.x, (a.y - 1.5f) * 0.5f, a.z),
                        new Vector3(2.4f, Math.Max(1f, a.y - 1.5f), 2.4f),
                        TokaidoRoute.TorikaiYawAt(b), C(0.56f, 0.56f, 0.55f));
            }
        }
        matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
        for (float b = 0f; b < termStart - 100f; b += 50f)
        {
            Vector3 p = TokaidoRoute.TorikaiPos(b, 0f);
            float yaw = TokaidoRoute.TorikaiYawAt(b);
            for (int side = 0; side < 2; side++)
            {
                float lat = side == 0 ? 4.6f : -4.6f;
                Vector3 post = TokaidoRoute.TorikaiPos(b, lat);
                matte.Box(new Vector3(post.x, post.y + 3.4f, post.z),
                    new Vector3(0.36f, 6.8f, 0.36f), yaw,
                    C(0.42f, 0.45f, 0.48f));
            }
            Vector3 pa = TokaidoRoute.TorikaiPos(b, 4.6f);
            Vector3 pb = TokaidoRoute.TorikaiPos(b, -4.6f);
            matte.Beam(new Vector3(pa.x, pa.y + 6.7f, pa.z),
                new Vector3(pb.x, pb.y + 6.7f, pb.z), 0.3f,
                C(0.42f, 0.45f, 0.48f));
            matte.Beam(new Vector3(p.x, p.y + 6.7f, p.z),
                new Vector3(p.x, p.y + TokaidoRoute.WireHeight + 0.05f, p.z),
                0.09f, C(0.42f, 0.45f, 0.48f));
        }
        // terminal apron
        matte.SetTexture(TokaidoMeshBuilder.TexAsphalt);
        for (float b = termStart - 100f; b < len + 60f; b += 40f)
        {
            Vector3 a = TokaidoRoute.TorikaiPos(b, -6f); a.y = 7.4f;
            Vector3 bb = TokaidoRoute.TorikaiPos(b + 40f, -6f); bb.y = 7.4f;
            matte.Ribbon(a, bb, 118f, 0f, C(0.52f, 0.53f, 0.5f));
        }
        // tracks: handling 1/2/3 (player on 3), arrival/departure,
        // sorting. Container platforms between handling tracks.
        float[] trackLat = { -17f, -5.5f, TorikaiPlayerLateral,
            17.5f, 23.9f, 30.3f, -28.5f, -34.9f };
        for (int t = 0; t < trackLat.Length; t++)
        {
            BuildTorikaiTrack(matte, shiny, termStart - 60f, len + 40f,
                trackLat[t]);
        }
        // container platforms between handling tracks 1-2 and 2-3
        float[] platLat = { -11.25f, 0.25f };
        for (int p = 0; p < platLat.Length; p++)
        {
            for (float b = termStart + 60f; b < len - 40f; b += 40f)
            {
                matte.SetTexture(TokaidoMeshBuilder.TexConcrete);
                Vector3 a = TokaidoRoute.TorikaiPos(b, platLat[p]); a.y = 8.05f;
                Vector3 bb = TokaidoRoute.TorikaiPos(b + 40f, platLat[p]);
                bb.y = 8.05f;
                matte.Ribbon(a, bb, 4.6f, 0f, C(0.64f, 0.64f, 0.62f));
            }
            // container stacks and forklifts on the platform centre,
            // clear of the wagons on both sides
            for (float b = termStart + 110f; b < len - 90f; b += 64f)
            {
                if (rng.Chance(0.75f))
                    BuildContainer(matte, b, platLat[p], 8.05f, true,
                        ref rng);
                if (rng.Chance(0.5f))
                    BuildForklift(matte, emissive, b + 30f, platLat[p],
                        8.05f, true);
            }
        }
        // arrival/departure side containers on the ground
        for (float b = termStart + 90f; b < len - 60f; b += 58f)
        {
            if (rng.Chance(0.8f))
                BuildContainer(matte, b, 40f, 7.4f, true, ref rng);
            if (rng.Chance(0.6f))
                BuildContainer(matte, b + 26f, -44f, 7.4f, true, ref rng);
        }
        // warehouses / office south side, clear of the tracks
        float endYaw = TokaidoRoute.TorikaiYawAt(len - 300f);
        for (int i = 0; i < 3; i++)
        {
            float b = termStart + 160f + i * 240f;
            Vector3 c = TokaidoRoute.TorikaiPos(b, 58f); c.y = 7f;
            PackBox("warehouse-26x64-h17-c04", c, 22f, 150f, 12f,
                endYaw, C(0.92f, 0.94f, 0.96f));
            matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
            matte.Roof(new Vector3(c.x, 19f, c.z), 23f, 152f, 3f, endYaw,
                C(0.44f, 0.5f, 0.56f));
        }
        Vector3 office = TokaidoRoute.TorikaiPos(termStart + 80f, 48f);
        PackBox("office-10x10-h16-c01",
            new Vector3(office.x, 7f, office.z), 16f, 40f, 16f,
            endYaw, C(0.95f, 0.93f, 0.9f));
        // floodlights
        matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
        for (float b = termStart + 60f; b < len; b += 140f)
        {
            for (int side = 0; side < 2; side++)
            {
                float lat = side == 0 ? 46f : -40f;
                Vector3 p = TokaidoRoute.TorikaiPos(b, lat);
                matte.Box(new Vector3(p.x, 16f, p.z),
                    new Vector3(0.4f, 18f, 0.4f), endYaw,
                    C(0.45f, 0.47f, 0.5f));
                emissive.Box(new Vector3(p.x, 25.3f, p.z),
                    new Vector3(3f, 0.7f, 0.7f), endYaw, C(1f, 0.95f, 0.82f));
            }
        }
        // Ai River north of the terminal
        for (float b = termStart - 300f; b < len + 200f; b += 60f)
        {
            water.SetTexture(TokaidoMeshBuilder.TexWater);
            Vector3 a = TokaidoRoute.TorikaiPos(b, -95f); a.y = 7.15f;
            Vector3 bb = TokaidoRoute.TorikaiPos(b + 60f, -95f); bb.y = 7.15f;
            water.Ribbon(a, bb, 70f, 0f, C(0.14f, 0.36f, 0.52f));
            matte.SetTexture(TokaidoMeshBuilder.TexGround);
            Vector3 bank = TokaidoRoute.TorikaiPos(b, -56f); bank.y = 7.7f;
            Vector3 bankB = TokaidoRoute.TorikaiPos(b + 60f, -56f);
            bankB.y = 7.7f;
            matte.Ribbon(bank, bankB, 10f, 0f, C(0.5f, 0.58f, 0.38f));
        }
        // Shinkansen Torikai depot south side: sheds + parked sets
        for (int i = 0; i < 2; i++)
        {
            float b = termStart + 200f + i * 320f;
            Vector3 c = TokaidoRoute.TorikaiPos(b, 118f); c.y = 7f;
            PackBox("warehouse-26x64-h17-c05",
                new Vector3(c.x, 0f, c.z), 36f, 280f, 13f, endYaw,
                C(0.94f, 0.96f, 0.98f));
            matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
            matte.Roof(new Vector3(c.x, 20f, c.z), 37f, 282f, 3.4f, endYaw,
                C(0.46f, 0.52f, 0.58f));
            emissive.Box(new Vector3(c.x, 18f, c.z),
                new Vector3(30f, 1.1f, 0.4f), endYaw, C(0.15f, 0.45f, 0.85f));
        }
        // parked freight wagons + shunter, arrival track kept clear
        if (!stabledBuilt.Contains("torikai"))
        {
            stabledBuilt.Add("torikai");
            List<Transform> parked = BuildTrain(transform, 12, 8);
            PlaceCarsTorikai(parked, len - 120f,
                delegate(float s) { return -5.5f; }, 1, 0f);
            List<Transform> parked2 = BuildTrain(transform, 13, 8);
            PlaceCarsTorikai(parked2, len - 160f,
                delegate(float s) { return 23.9f; }, 1, 0f);
            List<Transform> shunter = BuildTrain(transform, 15, 1);
            PlaceCarsTorikai(shunter, termStart + 220f,
                delegate(float s) { return -28.5f; }, 1, 0f);
            // 14-series ML coaches stabled for a special working
            List<Transform> coaches = BuildTrain(transform, 35, 5);
            PlaceCarsTorikai(coaches, len - 420f,
                delegate(float s) { return 35.1f; }, 1, 0f);
        }
    }

    private void BuildTorikaiTrack(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder shiny, float fromB, float toB, float lat)
    {
        for (float b = fromB; b < toB; b += 25f)
        {
            matte.SetTexture(TokaidoMeshBuilder.TexBallast);
            Vector3 a = TokaidoRoute.TorikaiPos(b, lat); a.y = 8.05f;
            Vector3 bb = TokaidoRoute.TorikaiPos(b + 25f, lat); bb.y = 8.05f;
            matte.Ribbon(a, bb, 4.2f, -0.2f, C(0.42f, 0.4f, 0.37f));
            for (int r = 0; r < 2; r++)
            {
                float off = r == 0 ? -0.72f : 0.72f;
                Vector3 ra = TokaidoRoute.TorikaiPos(b, lat + off);
                ra.y = 8.05f;
                Vector3 rb = TokaidoRoute.TorikaiPos(b + 25f, lat + off);
                rb.y = 8.05f;
                shiny.Ribbon(ra, rb, 0.11f, 0.05f, C(0.82f, 0.85f, 0.88f));
            }
        }
    }

    private static Color ContainerColor(int i)
    {
        switch (((i % 6) + 6) % 6)
        {
            case 0: return C(0.2f, 0.45f, 0.75f);
            case 1: return C(0.78f, 0.42f, 0.18f);
            case 2: return C(0.35f, 0.6f, 0.4f);
            case 3: return C(0.82f, 0.82f, 0.84f);
            case 4: return C(0.55f, 0.32f, 0.58f);
            default: return C(0.75f, 0.68f, 0.3f);
        }
    }

    private static readonly Color[] ContainerPalette =
    {
        C(0.2f, 0.45f, 0.75f), C(0.78f, 0.3f, 0.24f), C(0.25f, 0.6f, 0.4f),
        C(0.85f, 0.55f, 0.2f), C(0.55f, 0.58f, 0.62f), C(0.35f, 0.3f, 0.6f)
    };

    private void BuildContainer(TokaidoMeshBuilder matte, float b,
        float lat, float baseY, bool torikai, ref TokaidoRoute.Rng rng)
    {
        Vector3 p = torikai
            ? TokaidoRoute.TorikaiPos(b, lat)
            : TokaidoRoute.GroundPos(b, lat);
        float yaw = torikai
            ? TokaidoRoute.TorikaiYawAt(b)
            : TokaidoRoute.YawAt(b, lat);
        matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel, yaw);
        int stack = rng.Int(1, 4);
        for (int i = 0; i < stack; i++)
        {
            Color col = ContainerPalette[rng.Int(0, ContainerPalette.Length)];
            matte.Box(new Vector3(p.x, baseY + 1.3f + i * 2.62f, p.z),
                new Vector3(2.44f, 2.6f, 12.2f), yaw, col);
            matte.Box(new Vector3(p.x, baseY + 1.3f + i * 2.62f, p.z),
                new Vector3(2.5f, 0.24f, 12.3f), yaw,
                TokaidoRoute.Shade(col, 0.8f));
        }
    }

    private void BuildForklift(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder emissive, float b, float lat, float baseY,
        bool torikai)
    {
        Vector3 p = torikai
            ? TokaidoRoute.TorikaiPos(b, lat)
            : TokaidoRoute.GroundPos(b, lat);
        float yaw = torikai
            ? TokaidoRoute.TorikaiYawAt(b)
            : TokaidoRoute.YawAt(b, lat);
        matte.SetTexture(TokaidoMeshBuilder.TexPlain);
        Color body = C(0.95f, 0.62f, 0.12f);
        matte.Box(new Vector3(p.x, baseY + 0.85f, p.z),
            new Vector3(1.5f, 1.1f, 3.4f), yaw, body);
        matte.Box(new Vector3(p.x, baseY + 1.95f, p.z),
            new Vector3(1.3f, 1.1f, 1.6f), yaw, C(0.2f, 0.22f, 0.26f));
        Vector3 mast = Offset(p, yaw, 0f, 0f, 2f);
        matte.Box(new Vector3(mast.x, baseY + 2f, mast.z),
            new Vector3(1.4f, 4f, 0.24f), yaw, C(0.3f, 0.31f, 0.33f));
        Vector3 load = Offset(p, yaw, 0f, 0f, 3.4f);
        matte.Box(new Vector3(load.x, baseY + 1.6f, load.z),
            new Vector3(2.44f, 2.6f, 2.6f), yaw, C(0.2f, 0.45f, 0.75f));
        emissive.Box(new Vector3(p.x, baseY + 2.65f, p.z),
            new Vector3(0.4f, 0.3f, 0.4f), yaw, C(1f, 0.6f, 0.15f));
    }

    // Suita Freight Terminal (km 33.7): sidings north of the main line.
    private void BuildSuitaFreight(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder shiny, TokaidoMeshBuilder emissive,
        float s0, float s1, ref TokaidoRoute.Rng rng)
    {
        float centre = TokaidoRoute.SuitaFreightKm *
            TokaidoRoute.MetresPerKm;
        matte.SetTexture(TokaidoMeshBuilder.TexAsphalt);
        emissive.SetTexture(TokaidoMeshBuilder.TexPlain);
        for (float s = Math.Max(s0, centre - 460f);
             s < Math.Min(s1, centre + 460f); s += 40f)
        {
            Vector3 a = TokaidoRoute.GroundPos(s, -52f); a.y = 7.6f;
            Vector3 b = TokaidoRoute.GroundPos(s + 40f, -52f); b.y = 7.6f;
            matte.Ribbon(a, b, 66f, 0f, C(0.51f, 0.52f, 0.49f));
        }
        float[] trackLat = { -28f, -33.6f, -39.2f, -44.8f };
        for (int t = 0; t < trackLat.Length; t++)
            BuildYardTrack(matte, shiny, s0, s1, centre - 430f,
                centre + 430f, trackLat[t], 8.25f);
        if (centre < s0 || centre >= s1) return;
        float yaw = TokaidoRoute.YawAt(centre, -40f);
        for (float s = centre - 360f; s < centre + 380f; s += 58f)
        {
            if (rng.Chance(0.8f))
                BuildContainer(matte, s, -62f, 7.6f, false, ref rng);
            if (rng.Chance(0.45f))
                BuildForklift(matte, emissive, s + 26f, -54f, 7.6f, false);
        }
        Vector3 wh = TokaidoRoute.GroundPos(centre + 60f, -90f);
        PackBox("warehouse-26x64-h17-c02",
            new Vector3(wh.x, 7.2f, wh.z), 24f, 260f, 12f, yaw,
            C(0.92f, 0.94f, 0.96f));
        matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
        matte.Roof(new Vector3(wh.x, 19.2f, wh.z), 25f, 262f, 3f, yaw,
            C(0.44f, 0.5f, 0.56f));
        for (int i = 0; i < 5; i++)
        {
            float s = centre - 320f + i * 160f;
            Vector3 p = TokaidoRoute.GroundPos(s, -52f);
            matte.Box(new Vector3(p.x, 15.2f, p.z),
                new Vector3(0.4f, 16f, 0.4f), yaw, C(0.45f, 0.47f, 0.5f));
            emissive.Box(new Vector3(p.x, 23.5f, p.z),
                new Vector3(2.8f, 0.7f, 0.7f), yaw, C(1f, 0.95f, 0.82f));
        }
        if (!stabledBuilt.Contains("suita"))
        {
            stabledBuilt.Add("suita");
            List<Transform> parked = BuildTrain(transform, 14, 8);
            PlaceCarsFixedY(parked, centre + 260f,
                delegate(float s) { return -33.6f; }, 1, 8.25f);
            List<Transform> parked2 = BuildTrain(transform, 12, 8);
            PlaceCarsFixedY(parked2, centre - 40f,
                delegate(float s) { return -44.8f; }, 1, 8.25f);
            // 14/15 sleeper set stabled at Suita (v1.7)
            List<Transform> sleeper = BuildTrain(transform, 34, 5);
            PlaceCarsFixedY(sleeper, centre - 320f,
                delegate(float s) { return -56f; }, 1, 8.25f);
        }
    }

    public static Transform BuildInterior(Transform parent, int kind,
        List<Transform> doorPanels)
    {
        var root = new GameObject("Interior");
        root.transform.SetParent(parent, false);
        var matte = new TokaidoMeshBuilder();
        var emissive = new TokaidoMeshBuilder();
        var glass = new TokaidoMeshBuilder();
        VehicleSpec spec = SpecFor(kind);
        float len = CarLength - 0.6f;
        Color wall = C(0.88f, 0.87f, 0.84f);
        Color floor = C(0.42f, 0.44f, 0.48f);
        Color seatCol = spec.Seat;
        // floor, ceiling, light strips, end walls with gangway
        matte.Box(new Vector3(0f, 0.92f, 0f), new Vector3(2.8f, 0.12f, len),
            0f, floor);
        matte.Box(new Vector3(0f, 3.32f, 0f), new Vector3(2.8f, 0.14f, len),
            0f, C(0.92f, 0.92f, 0.9f));
        for (int side = 0; side < 2; side++)
        {
            float x = side == 0 ? 0.62f : -0.62f;
            emissive.Box(new Vector3(x, 3.22f, 0f),
                new Vector3(0.34f, 0.07f, len * 0.92f), 0f,
                C(0.92f, 0.89f, 0.82f));
            // ceiling air outlets + speaker grilles
            for (float z = -len * 0.42f; z <= len * 0.42f; z += 1.9f)
                matte.Box(new Vector3(x * 0.4f, 3.24f, z),
                    new Vector3(0.5f, 0.05f, 0.7f), 0f,
                    C(0.68f, 0.69f, 0.7f));
            // luggage rack + handrail + hanging straps
            float rx = side == 0 ? 1.18f : -1.18f;
            matte.Box(new Vector3(rx, 2.92f, 0f),
                new Vector3(0.55f, 0.07f, len * 0.9f), 0f,
                C(0.62f, 0.64f, 0.66f));
            matte.Box(new Vector3(side == 0 ? 0.95f : -0.95f, 2.78f, 0f),
                new Vector3(0.07f, 0.07f, len * 0.9f), 0f,
                C(0.7f, 0.72f, 0.74f));
            for (float z = -len * 0.42f; z <= len * 0.42f; z += 0.85f)
            {
                float sx = side == 0 ? 0.95f : -0.95f;
                matte.Box(new Vector3(sx, 2.62f, z),
                    new Vector3(0.05f, 0.3f, 0.05f), 0f, C(0.3f, 0.3f, 0.32f));
                matte.Box(new Vector3(sx, 2.42f, z),
                    new Vector3(0.2f, 0.16f, 0.06f), 0f, C(0.92f, 0.92f, 0.9f));
            }
            // ad frames above windows
            for (float z = -len * 0.36f; z <= len * 0.36f; z += 2.4f)
            {
                float ax = side == 0 ? 1.38f : -1.38f;
                emissive.Box(new Vector3(ax, 3.02f, z),
                    new Vector3(0.06f, 0.42f, 1.7f), 0f,
                    ContainerColor((int)(z * 3f) + side * 2 + 6));
            }
            // wall panels below/above window band (windows stay open)
            float wx = side == 0 ? 1.41f : -1.41f;
            matte.Box(new Vector3(wx, 1.45f, 0f),
                new Vector3(0.08f, 1.05f, len), 0f, wall);
            matte.Box(new Vector3(wx, 3.18f, 0f),
                new Vector3(0.08f, 0.34f, len), 0f, wall);
            for (float z = -len * 0.45f; z <= len * 0.45f; z += 1.55f)
                matte.Box(new Vector3(wx, 2.55f, z),
                    new Vector3(0.08f, 0.95f, 0.24f), 0f, wall);
        }
        for (int end = 0; end < 2; end++)
        {
            float z = (end == 0 ? 1f : -1f) * len * 0.5f;
            matte.Box(new Vector3(-1.0f, 2.1f, z),
                new Vector3(0.85f, 2.4f, 0.1f), 0f, wall);
            matte.Box(new Vector3(1.0f, 2.1f, z),
                new Vector3(0.85f, 2.4f, 0.1f), 0f, wall);
            matte.Box(new Vector3(0f, 3.1f, z),
                new Vector3(1.2f, 0.45f, 0.1f), 0f, wall);
            glass.Box(new Vector3(0f, 2.35f, z),
                new Vector3(1.05f, 1.05f, 0.06f), 0f, C(0.5f, 0.64f, 0.76f));
            emissive.Box(new Vector3(0f, 3.32f, z * 0.98f),
                new Vector3(1.5f, 0.3f, 0.08f), 0f, C(1f, 0.66f, 0.2f));
        }
        // seats by type
        if (spec.SeatStyle == 0)
        {
            // long bench seats with dividers and priority-seat colour
            for (int side = 0; side < 2; side++)
            {
                float x = side == 0 ? 1.08f : -1.08f;
                matte.Box(new Vector3(x, 1.32f, 0f),
                    new Vector3(0.62f, 0.22f, len * 0.82f), 0f, seatCol);
                matte.Box(new Vector3(side == 0 ? 1.34f : -1.34f, 1.85f, 0f),
                    new Vector3(0.16f, 0.95f, len * 0.82f), 0f, seatCol);
                for (float z = -len * 0.4f; z <= len * 0.4f; z += 1.15f)
                    matte.Box(new Vector3(x, 1.62f, z),
                        new Vector3(0.58f, 0.5f, 0.09f), 0f,
                        C(0.75f, 0.76f, 0.78f));
                matte.Box(new Vector3(x, 1.34f, len * 0.34f),
                    new Vector3(0.64f, 0.24f, 1.8f), 0f, C(0.85f, 0.55f, 0.25f));
            }
        }
        else if (spec.SeatStyle == 1)
        {
            // convertible cross seats (223/225/221) + long seats at ends
            for (int side = 0; side < 2; side++)
            {
                float x = side == 0 ? 0.82f : -0.82f;
                for (float z = -len * 0.34f; z <= len * 0.34f; z += 1.55f)
                {
                    matte.Box(new Vector3(x, 1.34f, z),
                        new Vector3(1.05f, 0.24f, 0.95f), 0f, seatCol);
                    matte.Box(new Vector3(x, 1.95f, z - 0.52f),
                        new Vector3(1.05f, 1.05f, 0.2f), 0f, seatCol);
                    matte.Box(new Vector3(x, 1.05f, z),
                        new Vector3(0.8f, 0.35f, 0.7f), 0f, C(0.4f, 0.4f, 0.42f));
                }
                float lx = side == 0 ? 1.08f : -1.08f;
                matte.Box(new Vector3(lx, 1.32f, len * 0.44f),
                    new Vector3(0.62f, 0.22f, 1.6f), 0f, seatCol);
                matte.Box(new Vector3(lx, 1.32f, -len * 0.44f),
                    new Vector3(0.62f, 0.22f, 1.6f), 0f, seatCol);
            }
        }
        else if (spec.SeatStyle == 2)
        {
            // limited-express reclining 2+2 with headrests and tables
            for (int side = 0; side < 2; side++)
            {
                float x = side == 0 ? 0.78f : -0.78f;
                for (float z = -len * 0.4f; z <= len * 0.4f; z += 1.7f)
                {
                    matte.Box(new Vector3(x, 1.36f, z),
                        new Vector3(1.12f, 0.26f, 1.0f), 0f, seatCol);
                    matte.Box(new Vector3(x, 2.1f, z - 0.58f),
                        new Vector3(1.12f, 1.3f, 0.24f), 0f, seatCol);
                    matte.Box(new Vector3(x, 2.72f, z - 0.6f),
                        new Vector3(0.95f, 0.34f, 0.2f), 0f,
                        C(0.92f, 0.9f, 0.86f));
                    matte.Box(new Vector3(x, 1.62f, z + 0.62f),
                        new Vector3(0.95f, 0.08f, 0.42f), 0f,
                        C(0.78f, 0.72f, 0.64f));
                    matte.Box(new Vector3(x, 1.05f, z),
                        new Vector3(0.85f, 0.4f, 0.75f), 0f, C(0.38f, 0.38f, 0.4f));
                }
            }
            // deck / luggage space at one end
            matte.Box(new Vector3(0f, 1.6f, len * 0.46f),
                new Vector3(2.2f, 1.3f, 0.9f), 0f, C(0.6f, 0.62f, 0.64f));
        }
        else
        {
            // sleeper berths (285 Sunrise)
            for (int side = 0; side < 2; side++)
            {
                float x = side == 0 ? 0.85f : -0.85f;
                for (float z = -len * 0.38f; z <= len * 0.38f; z += 2.2f)
                {
                    matte.Box(new Vector3(x, 1.25f, z),
                        new Vector3(1.1f, 0.3f, 1.9f), 0f, seatCol);
                    matte.Box(new Vector3(x, 2.35f, z),
                        new Vector3(1.1f, 0.26f, 1.9f), 0f,
                        TokaidoRoute.Shade(seatCol, 1.15f));
                    matte.Box(new Vector3(x, 1.48f, z - 0.7f),
                        new Vector3(0.8f, 0.18f, 0.5f), 0f, C(0.95f, 0.94f, 0.9f));
                    emissive.Box(new Vector3(side == 0 ? 1.36f : -1.36f,
                        2.9f, z), new Vector3(0.07f, 0.22f, 0.6f), 0f,
                        C(1f, 0.88f, 0.66f));
                }
            }
        }
        // a few seated passengers
        var rng = new TokaidoRoute.Rng(kind * 131 + 7);
        for (int i = 0; i < 7; i++)
        {
            float x = (i % 2 == 0 ? 0.82f : -0.82f) + rng.Range(-0.25f, 0.25f);
            float z = rng.Range(-len * 0.36f, len * 0.36f);
            Color clothes = ContainerColor(rng.Int(0, 6));
            matte.Box(new Vector3(x, 1.95f, z), new Vector3(0.44f, 0.85f, 0.34f),
                0f, clothes);
            matte.Box(new Vector3(x, 2.62f, z), new Vector3(0.3f, 0.34f, 0.3f),
                0f, C(0.92f, 0.76f, 0.64f));
        }
        TokaidoMaterials.MeshObject("InteriorMatte", root.transform, matte,
            TokaidoMaterials.Matte, false);
        TokaidoMaterials.MeshObject("InteriorEmissive", root.transform,
            emissive, TokaidoMaterials.Emissive, false);
        TokaidoMaterials.MeshObject("InteriorGlass", root.transform, glass,
            TokaidoMaterials.Glass, false);
        // sliding door panels (animated by the game) + LCD above doors
        if (doorPanels != null)
        {
            for (int side = 0; side < 2; side++)
            {
                float x = side == 0 ? 1.4f : -1.4f;
                for (int d = 0; d < spec.Doors; d++)
                {
                    float frac = spec.Doors == 1 ? 0f
                        : -0.4f + 0.8f * d / (spec.Doors - 1);
                    float z = len * frac;
                    for (int leaf = 0; leaf < 2; leaf++)
                    {
                        var doorGo = new GameObject("InteriorDoor");
                        doorGo.transform.SetParent(root.transform, false);
                        var db = new TokaidoMeshBuilder();
                        var dg = new TokaidoMeshBuilder();
                        db.Box(new Vector3(0f, 0f, 0f),
                            new Vector3(0.09f, 2.05f, 0.66f), 0f,
                            C(0.86f, 0.87f, 0.88f));
                        dg.Box(new Vector3(0f, 0.45f, 0f),
                            new Vector3(0.11f, 0.85f, 0.48f), 0f,
                            C(0.4f, 0.56f, 0.7f));
                        TokaidoMaterials.MeshObject("DoorPanel",
                            doorGo.transform, db, TokaidoMaterials.Matte,
                            false);
                        TokaidoMaterials.MeshObject("DoorGlass",
                            doorGo.transform, dg, TokaidoMaterials.Glass,
                            false);
                        doorGo.transform.localPosition = new Vector3(x, 2.0f,
                            z + (leaf == 0 ? -0.34f : 0.34f));
                        doorPanels.Add(doorGo.transform);
                    }
                    var lcd = new TokaidoMeshBuilder();
                    lcd.Box(new Vector3(x * 0.97f, 3.18f, z),
                        new Vector3(0.07f, 0.34f, 1.5f), 0f,
                        C(0.15f, 0.55f, 0.85f));
                    TokaidoMaterials.MeshObject("DoorLcd", root.transform,
                        lcd, TokaidoMaterials.Emissive, false);
                }
            }
        }
        return root.transform;
    }
}
