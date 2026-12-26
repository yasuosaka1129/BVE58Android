using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Procedural scenery for the Tokaido Line game: chunked track, stations,
// buildings, rivers, catenary, signals, Miyara yard, other trains and cars.
// Chunks are built on demand around the player and deactivated when far,
// which keeps draw calls and memory bounded on a phone.
public sealed class TokaidoWorld : MonoBehaviour
{
    private readonly Dictionary<int, GameObject> chunks =
        new Dictionary<int, GameObject>();
    private readonly Queue<int> buildQueue = new Queue<int>();
    private readonly HashSet<int> queued = new HashSet<int>();
    private Transform chunkRoot;
    private float viewDistance = 1000f;
    public int ActiveChunks { get; private set; }
    public int BuiltChunks { get { return chunks.Count; } }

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

    public void Tick(float dt, float playerS)
    {
        // Build at most one queued chunk per frame to avoid hitches.
        int guard = 0;
        while (buildQueue.Count > 0 && guard < 1)
        {
            int idx = buildQueue.Dequeue();
            queued.Remove(idx);
            if (Math.Abs(idx * TokaidoRoute.ChunkLength - playerS) <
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

    private static int ChunkIndex(float s)
    {
        return (int)Math.Floor(s / TokaidoRoute.ChunkLength);
    }

    private void QueueChunk(int idx)
    {
        if (idx < -1 || idx > ChunkIndex(TokaidoRoute.TotalLength) + 1) return;
        if (chunks.ContainsKey(idx) || queued.Contains(idx)) return;
        queued.Add(idx);
        buildQueue.Enqueue(idx);
    }

    private void EnsureChunk(int idx)
    {
        if (idx < -1 || idx > ChunkIndex(TokaidoRoute.TotalLength) + 1) return;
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
        foreach (KeyValuePair<int, GameObject> pair in chunks)
        {
            float chunkS = pair.Key * TokaidoRoute.ChunkLength;
            bool near = Math.Abs(chunkS - playerS) <
                viewDistance + TokaidoRoute.ChunkLength;
            if (pair.Value != null && pair.Value.activeSelf != near)
                pair.Value.SetActive(near);
            if (near) active++;
        }
        ActiveChunks = active;
    }

    // ------------------------------------------------------------------
    // Signals (dynamic aspect for the player's direction of travel)
    // ------------------------------------------------------------------
    private void BuildSignals()
    {
        var matte = new TokaidoMeshBuilder();
        var lampBuilder = new TokaidoMeshBuilder();
        // Lamp meshes are built per signal so each can change material;
        // posts/heads are merged into one static mesh.
        for (float s = 90f; s < TokaidoRoute.TotalLength; s += 300f)
        {
            for (int d = 0; d < 2; d++)
            {
                int dir = d == 0 ? 1 : -1;
                float lateral = dir > 0
                    ? TokaidoRoute.DownInner + 3.4f
                    : TokaidoRoute.UpInner - 3.4f;
                Vector3 basePos = TokaidoRoute.Pos(s, lateral);
                float yaw = TokaidoRoute.YawAt(s, lateral);
                matte.Box(new Vector3(basePos.x, basePos.y + 2.2f, basePos.z),
                    new Vector3(0.22f, 4.4f, 0.22f), yaw, C(0.32f, 0.34f, 0.36f));
                matte.Box(new Vector3(basePos.x, basePos.y + 4.6f, basePos.z),
                    new Vector3(0.55f, 1.5f, 0.35f), yaw, C(0.1f, 0.1f, 0.11f));
                // three lamp housings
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
        TokaidoMaterials.MeshObject("SignalPosts", transform, matte,
            TokaidoMaterials.Matte, true);
        lampBuilder = null;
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
            float dist = (sig.S - playerS) * direction;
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
            float dist = Math.Abs(sig.S - playerS);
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

        BuildGroundAndRoads(matte, water, s0, s1, ref rng);
        BuildTrackBed(matte, s0, s1);
        BuildTracks(matte, shiny, s0, s1);
        BuildCatenary(matte, s0, s1);
        BuildBarriers(matte, s0, s1);
        BuildRivers(matte, shiny, water, s0, s1);
        BuildBuildings(matte, emissive, glass, s0, s1, ref rng);
        BuildTrees(matte, s0, s1, ref rng);
        BuildMountains(matte, s0, s1, ref rng);
        for (int i = 0; i < TokaidoRoute.Stations.Length; i++)
        {
            float ss = TokaidoRoute.Stations[i].S;
            if (ss >= s0 - 40f && ss < s1 + 40f)
                BuildStation(matte, emissive, glass, shiny,
                    TokaidoRoute.Stations[i], ref rng);
        }
        if (s1 > TokaidoRoute.YardS - 320f && s0 < TokaidoRoute.YardS + 320f)
            BuildYard(matte, shiny, emissive, glass, s0, s1, ref rng);
        if (s1 > 27f * 60f && s0 < 31.6f * 60f)
            BuildTorikai(matte, shiny, emissive, glass, water, s0, s1, ref rng);
        if (s1 > 33.4f * 60f && s0 < 35.2f * 60f)
            BuildSuitaFreight(matte, shiny, emissive, s0, s1, ref rng);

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

    private static bool NearStation(float s, float margin)
    {
        for (int i = 0; i < TokaidoRoute.Stations.Length; i++)
            if (Math.Abs(TokaidoRoute.Stations[i].S - s) < margin)
                return true;
        return false;
    }

    private static bool NearRiver(float s, float margin)
    {
        for (int i = 0; i < TokaidoRoute.RiverKm.Length; i++)
        {
            float rs = TokaidoRoute.RiverKm[i] * TokaidoRoute.MetresPerKm;
            if (Math.Abs(rs - s) < TokaidoRoute.RiverWidths[i] * 0.5f + margin)
                return true;
        }
        return false;
    }

    private void BuildGroundAndRoads(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder water, float s0, float s1,
        ref TokaidoRoute.Rng rng)
    {
        for (float s = s0; s < s1; s += 20f)
        {
            int urban = TokaidoRoute.UrbanAt(s + 10f);
            Vector3 a = new Vector3(TokaidoRoute.CenterX(s) - 8f, 0f, s);
            Vector3 b = new Vector3(TokaidoRoute.CenterX(s + 20f) - 8f, 0f, s + 20f);
            Color ground = urban >= 3 ? C(0.42f, 0.43f, 0.44f)
                : urban == 2 ? C(0.45f, 0.47f, 0.42f)
                : urban == 1 ? C(0.42f, 0.52f, 0.34f)
                : C(0.38f, 0.55f, 0.3f);
            ground = TokaidoRoute.Shade(ground, rng.Range(0.92f, 1.06f));
            matte.Ribbon(a, b, 340f, 0f, ground);
            // field / park patches away from the line
            if (urban <= 1 && rng.Chance(0.7f))
            {
                float lat = rng.Chance(0.5f) ? rng.Range(45f, 120f)
                    : rng.Range(-150f, -60f);
                Vector3 p = TokaidoRoute.Pos(s + 10f, lat);
                matte.Box(new Vector3(p.x, 0.06f, p.z),
                    new Vector3(rng.Range(24f, 44f), 0.12f, 19f),
                    TokaidoRoute.YawAt(s, lat),
                    rng.Chance(0.5f) ? C(0.5f, 0.62f, 0.3f)
                        : C(0.62f, 0.58f, 0.36f));
            }
            // parallel roads both sides, with dashed centre lines
            for (int side = 0; side < 2; side++)
            {
                float lat = side == 0 ? 27f : -31f;
                if (side == 1 && s > 36f * 60f && s < 41f * 60f) continue;
                Vector3 ra = TokaidoRoute.Pos(s, lat);
                Vector3 rb = TokaidoRoute.Pos(s + 20f, lat);
                ra.y = 0.05f; rb.y = 0.05f;
                matte.Ribbon(ra, rb, 7.5f, 0f, C(0.23f, 0.23f, 0.25f));
                matte.Ribbon(ra, rb, 0.25f, 0.03f, C(0.85f, 0.85f, 0.8f));
                // pavement
                Vector3 pa = TokaidoRoute.Pos(s, lat + (side == 0 ? 5f : -5f));
                Vector3 pb = TokaidoRoute.Pos(s + 20f, lat + (side == 0 ? 5f : -5f));
                pa.y = 0.09f; pb.y = 0.09f;
                matte.Ribbon(pa, pb, 2.4f, 0f, C(0.62f, 0.62f, 0.6f));
            }
        }
        // one cross street per chunk
        float cs = s0 + 30f + rng.Range(0f, 60f);
        if (!NearRiver(cs, 10f))
        {
            Vector3 c = TokaidoRoute.Pos(cs, -4f);
            float yaw = TokaidoRoute.YawAt(cs, 0f);
            matte.Box(new Vector3(c.x, 0.04f, c.z),
                new Vector3(300f, 0.08f, 8f), yaw, C(0.24f, 0.24f, 0.26f));
            // level-crossing style road under the viaduct is just the street;
            // add a small overbridge for cars every other chunk
            if (rng.Chance(0.55f) && TokaidoRoute.Elevation(cs) < 5.5f)
            {
                float deckY = TokaidoRoute.Elevation(cs) + 6.4f;
                matte.Box(new Vector3(c.x, deckY, c.z),
                    new Vector3(120f, 0.7f, 8.5f), yaw, C(0.55f, 0.56f, 0.58f));
                for (int i = -2; i <= 2; i++)
                {
                    if (i == 0) continue;
                    Vector3 pier = Offset(c, yaw, i * 24f, 0f, 0f);
                    matte.Box(new Vector3(pier.x, deckY * 0.5f, pier.z),
                        new Vector3(1.4f, deckY, 1.4f), yaw,
                        C(0.5f, 0.5f, 0.52f));
                }
            }
        }
        // sea / port water south of the Kobe end
        if (s0 > 66f * TokaidoRoute.MetresPerKm)
        {
            Vector3 a = TokaidoRoute.Pos(s0, 190f); a.y = 0.12f;
            Vector3 b = TokaidoRoute.Pos(s1, 190f); b.y = 0.12f;
            water.Ribbon(a, b, 190f, 0f, C(0.12f, 0.32f, 0.48f));
        }
    }

    private void BuildTrackBed(TokaidoMeshBuilder matte, float s0, float s1)
    {
        for (float s = s0; s < s1; s += 15f)
        {
            float mid = s + 7.5f;
            float elev = TokaidoRoute.Elevation(mid);
            float yaw = TokaidoRoute.YawAt(mid, 0f);
            Vector3 c = TokaidoRoute.Pos(mid, -5.5f);
            if (NearRiver(mid, 4f))
            {
                // bridge deck + girders + piers
                matte.Box(new Vector3(c.x, elev - 0.9f, c.z),
                    new Vector3(30f, 1.1f, 15.4f), yaw, C(0.48f, 0.5f, 0.52f));
                for (int side = 0; side < 2; side++)
                {
                    float lat = side == 0 ? 10.6f : -21.6f;
                    Vector3 g = TokaidoRoute.Pos(mid, lat);
                    matte.Box(new Vector3(g.x, elev + 0.7f, g.z),
                        new Vector3(0.5f, 2.2f, 15.4f), yaw,
                        C(0.3f, 0.42f, 0.46f));
                    // truss diagonals
                    Vector3 t1 = TokaidoRoute.Pos(s, lat);
                    Vector3 t2 = TokaidoRoute.Pos(s + 15f, lat);
                    matte.Beam(new Vector3(t1.x, elev + 0.2f, t1.z),
                        new Vector3(t2.x, elev + 2.6f, t2.z), 0.28f,
                        C(0.3f, 0.42f, 0.46f));
                    matte.Beam(new Vector3(t1.x, elev + 2.6f, t1.z),
                        new Vector3(t2.x, elev + 0.2f, t2.z), 0.28f,
                        C(0.3f, 0.42f, 0.46f));
                }
                if (((int)(s / 15f)) % 2 == 0)
                {
                    matte.Box(new Vector3(c.x, (elev - 1.4f) * 0.5f, c.z),
                        new Vector3(16f, Math.Max(1f, elev - 1.4f), 2.6f), yaw,
                        C(0.56f, 0.56f, 0.55f));
                }
            }
            else if (elev > 4.6f)
            {
                // concrete viaduct: deck, parapets, piers
                matte.Box(new Vector3(c.x, elev - 0.85f, c.z),
                    new Vector3(31f, 1.3f, 15.4f), yaw, C(0.6f, 0.6f, 0.59f));
                for (int side = 0; side < 2; side++)
                {
                    float lat = side == 0 ? 10.2f : -21.2f;
                    Vector3 e = TokaidoRoute.Pos(mid, lat);
                    matte.Box(new Vector3(e.x, elev + 0.45f, e.z),
                        new Vector3(0.45f, 1.5f, 15.4f), yaw,
                        C(0.64f, 0.64f, 0.62f));
                }
                if (((int)(s / 15f)) % 2 == 0)
                {
                    for (int side = 0; side < 2; side++)
                    {
                        float lat = side == 0 ? 6f : -17f;
                        Vector3 p = TokaidoRoute.Pos(mid, lat);
                        matte.Box(new Vector3(p.x, (elev - 1.5f) * 0.5f, p.z),
                            new Vector3(2.2f, Math.Max(1f, elev - 1.5f), 2.2f),
                            yaw, C(0.58f, 0.58f, 0.57f));
                    }
                    matte.Box(new Vector3(c.x, elev - 1.9f, c.z),
                        new Vector3(30f, 1.1f, 2.4f), yaw, C(0.58f, 0.58f, 0.57f));
                }
            }
            else
            {
                // embankment with grass slopes and retaining walls
                matte.Box(new Vector3(c.x, elev * 0.5f - 0.4f, c.z),
                    new Vector3(32f, elev + 0.8f, 15.4f), yaw,
                    C(0.45f, 0.52f, 0.36f));
                for (int side = 0; side < 2; side++)
                {
                    float lat = side == 0 ? 10.4f : -21.4f;
                    Vector3 e = TokaidoRoute.Pos(mid, lat);
                    matte.Box(new Vector3(e.x, elev * 0.5f, e.z),
                        new Vector3(0.6f, elev, 15.4f), yaw,
                        C(0.55f, 0.54f, 0.5f));
                }
            }
        }
    }

    private void BuildTracks(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder shiny, float s0, float s1)
    {
        float[] offsets = TokaidoRoute.AllTrackOffsets;
        for (int t = 0; t < offsets.Length; t++)
        {
            bool freight = t >= 4;
            for (float s = s0; s < s1; s += 10f)
            {
                float latA = offsets[t] +
                    (freight ? TokaidoRoute.FreightBypass(s) : 0f);
                float latB = offsets[t] +
                    (freight ? TokaidoRoute.FreightBypass(s + 10f) : 0f);
                Vector3 a = TokaidoRoute.Pos(s, latA);
                Vector3 b = TokaidoRoute.Pos(s + 10f, latB);
                // ballast
                matte.Ribbon(a, b, 4.3f, -0.22f,
                    freight ? C(0.4f, 0.38f, 0.35f) : C(0.44f, 0.43f, 0.41f));
                // rails (shiny steel)
                for (int r = 0; r < 2; r++)
                {
                    float off = r == 0 ? -0.72f : 0.72f;
                    Vector3 ra = TokaidoRoute.Pos(s, latA + off);
                    Vector3 rb = TokaidoRoute.Pos(s + 10f, latB + off);
                    shiny.Ribbon(ra, rb, 0.11f, 0.06f, C(0.82f, 0.85f, 0.88f));
                    matte.Ribbon(ra, rb, 0.16f, -0.04f, C(0.3f, 0.28f, 0.26f));
                }
            }
            // sleepers
            for (float s = s0; s < s1; s += 3f)
            {
                float lat = offsets[t] +
                    (freight ? TokaidoRoute.FreightBypass(s) : 0f);
                Vector3 p = TokaidoRoute.Pos(s, lat);
                matte.Box(new Vector3(p.x, p.y - 0.1f, p.z),
                    new Vector3(2.5f, 0.16f, 0.55f),
                    TokaidoRoute.YawAt(s, lat),
                    freight ? C(0.32f, 0.27f, 0.22f) : C(0.38f, 0.36f, 0.34f));
            }
        }
        // crossovers near major stations (inner <-> outer, both directions)
        for (int i = 0; i < TokaidoRoute.Stations.Length; i++)
        {
            float ss = TokaidoRoute.Stations[i].S;
            if (ss < s0 || ss >= s1) continue;
            if (TokaidoRoute.Stations[i].Urban < 3) continue;
            for (int side = 0; side < 2; side++)
            {
                float from = side == 0 ? TokaidoRoute.DownInner
                    : TokaidoRoute.UpInner;
                float to = side == 0 ? TokaidoRoute.DownOuter
                    : TokaidoRoute.UpOuter;
                for (int k = 0; k < 2; k++)
                {
                    float startS = ss + (k == 0 ? -70f : 40f);
                    for (int step = 0; step < 6; step++)
                    {
                        float t0 = step / 6f, t1 = (step + 1) / 6f;
                        float lat0 = TokaidoRoute.Lerp(from, to,
                            t0 * t0 * (3f - 2f * t0));
                        float lat1 = TokaidoRoute.Lerp(from, to,
                            t1 * t1 * (3f - 2f * t1));
                        Vector3 a = TokaidoRoute.Pos(startS + t0 * 30f, lat0);
                        Vector3 b = TokaidoRoute.Pos(startS + t1 * 30f, lat1);
                        shiny.Ribbon(a, b, 1.5f, 0.03f, C(0.7f, 0.73f, 0.76f));
                        matte.Ribbon(a, b, 3.6f, -0.16f, C(0.42f, 0.4f, 0.38f));
                    }
                }
            }
        }
    }

    private void BuildCatenary(TokaidoMeshBuilder matte, float s0, float s1)
    {
        // contact + messenger wires per track
        float[] offsets = TokaidoRoute.AllTrackOffsets;
        for (int t = 0; t < offsets.Length; t++)
        {
            bool freight = t >= 4;
            for (float s = s0; s < s1; s += 15f)
            {
                float latA = offsets[t] +
                    (freight ? TokaidoRoute.FreightBypass(s) : 0f);
                float latB = offsets[t] +
                    (freight ? TokaidoRoute.FreightBypass(s + 15f) : 0f);
                Vector3 a = TokaidoRoute.Pos(s, latA);
                Vector3 b = TokaidoRoute.Pos(s + 15f, latB);
                matte.Ribbon(a, b, 0.06f, 5.25f, C(0.18f, 0.18f, 0.19f));
                matte.Ribbon(a, b, 0.05f, 6.05f, C(0.22f, 0.22f, 0.23f));
            }
        }
        // portal gantries every 45 m
        for (float s = Math.Max(s0, (float)Math.Ceiling(s0 / 45f) * 45f);
             s < s1; s += 45f)
        {
            float yaw = TokaidoRoute.YawAt(s, 0f);
            float bypass = TokaidoRoute.FreightBypass(s);
            float northLat = -21.5f + Math.Min(0f, bypass);
            Vector3 south = TokaidoRoute.Pos(s, 10.8f);
            Vector3 north = TokaidoRoute.Pos(s, northLat);
            Color steel = C(0.42f, 0.45f, 0.48f);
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
            // droppers to each track
            for (int t = 0; t < offsets.Length; t++)
            {
                float lat = offsets[t] + (t >= 4 ? bypass : 0f);
                Vector3 p = TokaidoRoute.Pos(s, lat);
                matte.Beam(new Vector3(p.x, p.y + 6.7f, p.z),
                    new Vector3(p.x, p.y + 5.3f, p.z), 0.09f, steel);
            }
        }
    }

    private void BuildBarriers(TokaidoMeshBuilder matte, float s0, float s1)
    {
        for (float s = s0; s < s1; s += 15f)
        {
            float mid = s + 7.5f;
            if (TokaidoRoute.UrbanAt(mid) < 2) continue;
            if (NearStation(mid, 34f) || NearRiver(mid, 6f)) continue;
            float yaw = TokaidoRoute.YawAt(mid, 0f);
            for (int side = 0; side < 2; side++)
            {
                float lat = side == 0 ? 10.7f : -21.7f;
                Vector3 p = TokaidoRoute.Pos(mid, lat);
                matte.Box(new Vector3(p.x, p.y + 1.35f, p.z),
                    new Vector3(0.18f, 2.3f, 15.2f), yaw,
                    side == 0 ? C(0.72f, 0.76f, 0.72f) : C(0.66f, 0.72f, 0.7f));
                matte.Box(new Vector3(p.x, p.y + 2.55f, p.z),
                    new Vector3(0.3f, 0.18f, 15.2f), yaw, C(0.5f, 0.54f, 0.52f));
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
            if (rs + width < s0 || rs - width > s1) continue;
            Vector3 c = TokaidoRoute.Pos(rs, -6f);
            float yaw = TokaidoRoute.YawAt(rs, 0f);
            // water surface and banks
            water.Box(new Vector3(c.x, 0.18f, c.z),
                new Vector3(420f, 0.25f, width), yaw, C(0.14f, 0.36f, 0.52f));
            for (int side = 0; side < 2; side++)
            {
                float off = (width * 0.5f + 7f) * (side == 0 ? 1f : -1f);
                Vector3 bank = Offset(c, yaw, 0f, 0f, off);
                matte.Box(new Vector3(bank.x, 0.55f, bank.z),
                    new Vector3(420f, 1.1f, 13f), yaw, C(0.5f, 0.58f, 0.38f));
                // riverside path
                Vector3 path = Offset(c, yaw, 0f, 0f, off * 0.82f);
                matte.Box(new Vector3(path.x, 1.15f, path.z),
                    new Vector3(420f, 0.12f, 3f), yaw, C(0.68f, 0.66f, 0.6f));
            }
            // a parallel road bridge for the big rivers
            if (width > 30f)
            {
                Vector3 bc = TokaidoRoute.Pos(rs, 62f);
                matte.Box(new Vector3(bc.x, 5.4f, bc.z),
                    new Vector3(11f, 0.8f, width + 46f), yaw,
                    C(0.52f, 0.53f, 0.55f));
                for (int side = 0; side < 2; side++)
                {
                    Vector3 rail = Offset(bc, yaw, side == 0 ? 5.2f : -5.2f,
                        0.8f, 0f);
                    matte.Box(rail, new Vector3(0.3f, 1f, width + 46f), yaw,
                        C(0.7f, 0.72f, 0.74f));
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

    private void BuildBuildings(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder emissive, TokaidoMeshBuilder glass,
        float s0, float s1, ref TokaidoRoute.Rng rng)
    {
        for (int side = 0; side < 2; side++)
        {
            float sign = side == 0 ? 1f : -1f;
            float s = s0 + rng.Range(0f, 8f);
            while (s < s1)
            {
                float step = rng.Range(15f, 26f);
                float mid = s + step * 0.5f;
                s += step;
                if (NearRiver(mid, 16f)) continue;
                int urban = TokaidoRoute.UrbanAt(mid);
                // keep the Miyara yard area clear on the north side
                if (side == 1 && mid > 35.8f * 60f && mid < 41.2f * 60f)
                    continue;
                if (side == 1 && mid > 27.4f * 60f && mid < 31.4f * 60f)
                    continue; // Osaka Freight Terminal (Torikai)
                if (side == 1 && mid > 33.4f * 60f && mid < 35.2f * 60f)
                    continue; // Suita Freight Terminal
                float lat = sign * rng.Range(34f, 58f);
                if (NearStation(mid, 30f) && Math.Abs(lat) < 44f)
                    lat = sign * rng.Range(52f, 76f);
                BuildOneBuilding(matte, emissive, glass, mid, lat, urban,
                    ref rng);
                // second row behind, taller in city centres
                if (rng.Chance(urban >= 2 ? 0.85f : 0.45f))
                {
                    float lat2 = sign * rng.Range(72f, 118f);
                    if (!(side == 1 && mid > 27.4f * 60f && mid < 41.2f * 60f))
                        BuildOneBuilding(matte, emissive, glass,
                            mid + rng.Range(-6f, 6f), lat2, urban, ref rng);
                }
            }
        }
        // landmark towers near the big terminals
        BuildLandmarks(matte, emissive, glass, s0, s1, ref rng);
    }

    private void BuildOneBuilding(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder emissive, TokaidoMeshBuilder glass,
        float s, float lateral, int urban, ref TokaidoRoute.Rng rng)
    {
        float width = rng.Range(11f, 24f);
        float depth = rng.Range(10f, 20f);
        float height;
        if (urban >= 3) height = rng.Range(16f, 46f);
        else if (urban == 2) height = rng.Range(10f, 28f);
        else if (urban == 1) height = rng.Range(6f, 16f);
        else height = rng.Range(5f, 10f);
        if (Math.Abs(lateral) > 70f) height *= rng.Range(1.1f, 1.7f);
        Vector3 p = TokaidoRoute.Pos(s, lateral);
        float yaw = TokaidoRoute.YawAt(s, lateral) + rng.Range(-4f, 4f);
        Color col = BuildingPalette[rng.Int(0, BuildingPalette.Length)];
        col = TokaidoRoute.Shade(col, rng.Range(0.88f, 1.08f));
        matte.Box(new Vector3(p.x, height * 0.5f, p.z),
            new Vector3(depth, height, width), yaw, col);
        // roof slab + rooftop boxes (AC units, water tank)
        matte.Box(new Vector3(p.x, height + 0.25f, p.z),
            new Vector3(depth + 0.5f, 0.5f, width + 0.5f), yaw,
            TokaidoRoute.Shade(col, 0.72f));
        int roofBoxes = rng.Int(1, 4);
        for (int i = 0; i < roofBoxes; i++)
        {
            Vector3 rp = Offset(p, yaw, rng.Range(-depth * 0.3f, depth * 0.3f),
                height + rng.Range(0.7f, 1.3f), rng.Range(-width * 0.32f, width * 0.32f));
            matte.Box(rp, new Vector3(rng.Range(1.6f, 3.4f),
                rng.Range(0.8f, 1.8f), rng.Range(1.6f, 3.4f)), yaw,
                C(0.62f, 0.64f, 0.66f));
        }
        if (urban <= 1 && height < 12f)
        {
            // house roof
            matte.Roof(new Vector3(p.x, height + 0.4f, p.z),
                depth + 1f, width + 1f, rng.Range(1.8f, 3f), yaw,
                rng.Chance(0.5f) ? C(0.36f, 0.3f, 0.28f) : C(0.3f, 0.36f, 0.42f));
        }
        // window bands on the track-facing facade + a few lit windows
        float faceSign = lateral > 0f ? -1f : 1f;
        int floors = Math.Max(1, (int)(height / 3.1f));
        for (int f = 0; f < floors; f++)
        {
            float y = 1.9f + f * 3.1f;
            if (y > height - 0.8f) break;
            Vector3 wp = Offset(p, yaw, faceSign * (depth * 0.5f + 0.07f),
                y, 0f);
            glass.Box(wp, new Vector3(0.14f, 1.5f, width * 0.86f), yaw,
                C(0.32f, 0.45f, 0.58f));
            int lit = rng.Int(0, 4);
            for (int i = 0; i < lit; i++)
            {
                Vector3 lp = Offset(p, yaw,
                    faceSign * (depth * 0.5f + 0.16f), y,
                    rng.Range(-width * 0.38f, width * 0.38f));
                emissive.Box(lp, new Vector3(0.1f, 1.25f, 1.5f), yaw,
                    C(1f, 0.86f, 0.58f));
            }
        }
        // ground-floor shopfront glow in town
        if (urban >= 2 && Math.Abs(lateral) < 62f)
        {
            Vector3 sp = Offset(p, yaw, faceSign * (depth * 0.5f + 0.12f),
                1.5f, 0f);
            emissive.Box(sp, new Vector3(0.16f, 2.4f, width * 0.7f), yaw,
                rng.Chance(0.5f) ? C(0.95f, 0.8f, 0.55f) : C(0.6f, 0.85f, 0.95f));
            Vector3 sign = Offset(p, yaw, faceSign * (depth * 0.5f + 0.3f),
                3.4f, 0f);
            emissive.Box(sign, new Vector3(0.3f, 0.9f, width * 0.5f), yaw,
                BuildingPalette[rng.Int(0, BuildingPalette.Length)]);
        }
    }

    private void BuildLandmarks(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder emissive, TokaidoMeshBuilder glass,
        float s0, float s1, ref TokaidoRoute.Rng rng)
    {
        // (km, lateral, height, colour) representative towers / structures
        float[,] marks =
        {
            { 0.2f, 66f, 58f, 0 },   // Kyoto station building side
            { 0.4f, -72f, 44f, 1 },
            { 21.6f, 64f, 52f, 2 },  // Takatsuki
            { 39.0f, -78f, 66f, 3 }, // Shin-Osaka
            { 39.3f, 82f, 58f, 4 },
            { 42.8f, 74f, 88f, 5 },  // Umeda towers
            { 42.5f, -84f, 76f, 6 },
            { 43.2f, 96f, 96f, 7 },
            { 49.9f, 68f, 54f, 8 },  // Amagasaki
            { 56.8f, 62f, 48f, 9 },  // Nishinomiya
            { 60.6f, 60f, 42f, 0 },  // Ashiya
            { 73.4f, 70f, 84f, 1 },  // Sannomiya
            { 73.7f, -76f, 68f, 2 },
            { 75.9f, 78f, 62f, 3 },  // Kobe / harbour side
        };
        for (int i = 0; i < marks.GetLength(0); i++)
        {
            float s = marks[i, 0] * TokaidoRoute.MetresPerKm;
            if (s < s0 || s >= s1) continue;
            float lat = marks[i, 1];
            float h = marks[i, 2];
            Vector3 p = TokaidoRoute.Pos(s, lat);
            float yaw = TokaidoRoute.YawAt(s, lat);
            Color col = BuildingPalette[(int)marks[i, 3] % BuildingPalette.Length];
            matte.Box(new Vector3(p.x, h * 0.5f, p.z),
                new Vector3(26f, h, 30f), yaw, col);
            matte.Box(new Vector3(p.x, h + 1.2f, p.z),
                new Vector3(18f, 2.4f, 20f), yaw, TokaidoRoute.Shade(col, 0.8f));
            float faceSign = lat > 0f ? -1f : 1f;
            for (float y = 4f; y < h - 2f; y += 3.4f)
            {
                Vector3 wp = Offset(p, yaw, faceSign * 13.1f, y, 0f);
                glass.Box(wp, new Vector3(0.16f, 1.9f, 26f), yaw,
                    C(0.36f, 0.5f, 0.64f));
            }
            // red aircraft-warning light
            emissive.Box(new Vector3(p.x, h + 3f, p.z),
                new Vector3(0.7f, 0.7f, 0.7f), yaw, C(1f, 0.15f, 0.12f));
        }
        // Kyoto Tower (south of Kyoto station) as a slim landmark
        float ks = 0.15f * TokaidoRoute.MetresPerKm;
        if (ks >= s0 && ks < s1)
        {
            Vector3 p = TokaidoRoute.Pos(ks, 92f);
            matte.Box(new Vector3(p.x, 26f, p.z),
                new Vector3(3.2f, 52f, 3.2f), 0f, C(0.9f, 0.9f, 0.92f));
            matte.Box(new Vector3(p.x, 55f, p.z),
                new Vector3(7f, 5f, 7f), 0f, C(0.85f, 0.3f, 0.25f));
            emissive.Box(new Vector3(p.x, 59f, p.z),
                new Vector3(0.8f, 2.4f, 0.8f), 0f, C(1f, 0.4f, 0.3f));
        }
        // port cranes near Kobe
        if (s0 > 72f * TokaidoRoute.MetresPerKm)
        {
            for (int i = 0; i < 3; i++)
            {
                float s = s0 + 24f + i * 38f;
                if (s >= s1) break;
                Vector3 p = TokaidoRoute.Pos(s, 128f);
                float yaw = TokaidoRoute.YawAt(s, 128f);
                Color crane = C(0.75f, 0.32f, 0.24f);
                for (int leg = 0; leg < 2; leg++)
                {
                    Vector3 lp = Offset(p, yaw, leg == 0 ? -9f : 9f, 13f, 0f);
                    matte.Box(lp, new Vector3(1.4f, 26f, 1.4f), yaw, crane);
                }
                Vector3 boom = Offset(p, yaw, 0f, 27f, 0f);
                matte.Box(boom, new Vector3(44f, 1.6f, 1.6f), yaw, crane);
                Vector3 cab = Offset(p, yaw, 8f, 24.5f, 0f);
                glass.Box(cab, new Vector3(3f, 2.6f, 3f), yaw,
                    C(0.4f, 0.55f, 0.68f));
            }
        }
    }

    private void BuildTrees(TokaidoMeshBuilder matte, float s0, float s1,
        ref TokaidoRoute.Rng rng)
    {
        for (float s = s0; s < s1; s += rng.Range(7f, 15f))
        {
            int urban = TokaidoRoute.UrbanAt(s);
            float density = urban >= 3 ? 0.25f : urban == 2 ? 0.5f : 0.85f;
            if (!rng.Chance(density)) continue;
            if (NearRiver(s, 4f) && rng.Chance(0.4f)) { /* riverside trees ok */ }
            float sign = rng.Chance(0.5f) ? 1f : -1f;
            float lat = sign * rng.Range(20f, 30f);
            if (sign < 0f && s > 27.4f * 60f && s < 41.2f * 60f) continue;
            Vector3 p = TokaidoRoute.Pos(s, lat);
            float h = rng.Range(3.2f, 5.6f);
            matte.Box(new Vector3(p.x, h * 0.32f, p.z),
                new Vector3(0.32f, h * 0.64f, 0.32f), 0f, C(0.36f, 0.27f, 0.2f));
            Color leaf = rng.Chance(0.18f)
                ? C(0.92f, 0.62f, 0.68f)   // cherry blossom accent
                : C(rng.Range(0.2f, 0.34f), rng.Range(0.42f, 0.58f),
                    rng.Range(0.2f, 0.3f));
            matte.Box(new Vector3(p.x, h, p.z),
                new Vector3(rng.Range(2.6f, 4f), rng.Range(2f, 3f),
                    rng.Range(2.6f, 4f)), rng.Range(0f, 45f), leaf);
            matte.Box(new Vector3(p.x, h + 1.1f, p.z),
                new Vector3(2f, 1.6f, 2f), rng.Range(0f, 45f),
                TokaidoRoute.Shade(leaf, 1.12f));
        }
    }

    private void BuildMountains(TokaidoMeshBuilder matte, float s0, float s1,
        ref TokaidoRoute.Rng rng)
    {
        for (float s = s0; s < s1; s += 60f)
        {
            float mid = s + 30f;
            float km = mid / TokaidoRoute.MetresPerKm;
            float northH = 0f;
            if (km > 56f) northH = 34f + (km - 56f) * 1.1f;      // Rokko range
            else if (km > 18f && km < 27.4f) northH = 20f;        // Takatsuki hills
            else if (km < 16f) northH = 22f;                      // Kyoto hills
            if (northH > 0f)
            {
                Vector3 p = TokaidoRoute.Pos(mid, -215f);
                float h = northH * rng.Range(0.8f, 1.25f);
                matte.Roof(new Vector3(p.x, 0f, p.z), 150f, 64f, h,
                    TokaidoRoute.YawAt(mid, -215f),
                    C(0.3f, 0.44f, 0.34f));
                Vector3 p2 = TokaidoRoute.Pos(mid, -150f);
                matte.Roof(new Vector3(p2.x, 0f, p2.z), 90f, 64f, h * 0.55f,
                    TokaidoRoute.YawAt(mid, -150f), C(0.36f, 0.5f, 0.36f));
            }
            // Mt. Tenno / southern hills near Yamazaki-Shimamoto
            if (km > 11f && km < 17f)
            {
                Vector3 p = TokaidoRoute.Pos(mid, 165f);
                matte.Roof(new Vector3(p.x, 0f, p.z), 120f, 64f,
                    rng.Range(20f, 30f), TokaidoRoute.YawAt(mid, 165f),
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
        float platLen = major ? 68f : 56f;
        // two island platforms (down pair / up pair), as on most of the line
        for (int side = 0; side < 2; side++)
        {
            float lat = side == 0
                ? (TokaidoRoute.DownOuter + TokaidoRoute.DownInner) * 0.5f
                : (TokaidoRoute.UpOuter + TokaidoRoute.UpInner) * 0.5f;
            Vector3 c = TokaidoRoute.Pos(ss, lat);
            matte.Box(new Vector3(c.x, c.y + 0.55f, c.z),
                new Vector3(3.7f, 1.1f, platLen), yaw, C(0.62f, 0.62f, 0.6f));
            matte.Box(new Vector3(c.x, c.y + 1.13f, c.z),
                new Vector3(3.7f, 0.08f, platLen), yaw, C(0.72f, 0.72f, 0.7f));
            // yellow tactile paving + white edge lines
            for (int e = 0; e < 2; e++)
            {
                float edgeLat = lat + (e == 0 ? -1.55f : 1.55f);
                Vector3 a = TokaidoRoute.Pos(ss - platLen * 0.5f, edgeLat);
                Vector3 b = TokaidoRoute.Pos(ss + platLen * 0.5f, edgeLat);
                matte.Ribbon(a, b, 0.42f, 1.19f, C(0.95f, 0.8f, 0.2f));
                Vector3 a2 = TokaidoRoute.Pos(ss - platLen * 0.5f,
                    lat + (e == 0 ? -1.82f : 1.82f));
                Vector3 b2 = TokaidoRoute.Pos(ss + platLen * 0.5f,
                    lat + (e == 0 ? -1.82f : 1.82f));
                matte.Ribbon(a2, b2, 0.14f, 1.19f, C(0.95f, 0.95f, 0.95f));
            }
            // canopy roof on columns
            matte.Box(new Vector3(c.x, c.y + 4.9f, c.z),
                new Vector3(4.6f, 0.28f, platLen * 0.78f), yaw,
                major ? C(0.42f, 0.48f, 0.54f) : C(0.55f, 0.58f, 0.6f));
            matte.Box(new Vector3(c.x, c.y + 5.12f, c.z),
                new Vector3(1.2f, 0.22f, platLen * 0.78f), yaw,
                C(0.36f, 0.4f, 0.44f));
            for (float d = -platLen * 0.36f; d <= platLen * 0.36f; d += 9f)
            {
                Vector3 col = TokaidoRoute.Pos(ss + d, lat);
                matte.Box(new Vector3(col.x, col.y + 3f, col.z),
                    new Vector3(0.34f, 3.8f, 0.34f), yaw, C(0.5f, 0.52f, 0.54f));
                // hanging station sign board (white with blue stripe)
                if (((int)(d / 9f)) % 2 == 0)
                {
                    Vector3 sign = TokaidoRoute.Pos(ss + d, lat);
                    matte.Box(new Vector3(sign.x, sign.y + 4.15f, sign.z),
                        new Vector3(0.12f, 0.75f, 3.4f), yaw,
                        C(0.95f, 0.96f, 0.97f));
                    emissive.Box(new Vector3(sign.x, sign.y + 4.42f, sign.z),
                        new Vector3(0.16f, 0.2f, 3.4f), yaw,
                        C(0.1f, 0.35f, 0.75f));
                }
                // platform lights under canopy
                emissive.Box(new Vector3(col.x, col.y + 4.68f, col.z),
                    new Vector3(0.5f, 0.12f, 1.6f), yaw, C(1f, 0.94f, 0.8f));
            }
            // benches, vending machines, kiosk
            for (int i = 0; i < 4; i++)
            {
                float d = -platLen * 0.3f + i * platLen * 0.2f;
                Vector3 bench = TokaidoRoute.Pos(ss + d, lat);
                matte.Box(new Vector3(bench.x, bench.y + 1.45f, bench.z),
                    new Vector3(0.7f, 0.14f, 3f), yaw, C(0.45f, 0.34f, 0.24f));
                matte.Box(new Vector3(bench.x, bench.y + 1.25f, bench.z),
                    new Vector3(0.5f, 0.4f, 2.8f), yaw, C(0.4f, 0.42f, 0.44f));
            }
            Vector3 vend = TokaidoRoute.Pos(ss + platLen * 0.22f, lat);
            matte.Box(new Vector3(vend.x, vend.y + 2.1f, vend.z),
                new Vector3(0.9f, 1.9f, 1.4f), yaw, C(0.75f, 0.2f, 0.18f));
            emissive.Box(new Vector3(vend.x, vend.y + 2.2f, vend.z),
                new Vector3(0.96f, 1.2f, 1.1f), yaw, C(0.9f, 0.95f, 1f));
            // waiting passengers
            int people = major ? 26 : 14;
            for (int i = 0; i < people; i++)
            {
                float d = rng.Range(-platLen * 0.44f, platLen * 0.44f);
                float platLat = lat + rng.Range(-1.3f, 1.3f);
                Vector3 pp = TokaidoRoute.Pos(ss + d, platLat);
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
        // station building (south side) with glass front
        Vector3 sb = TokaidoRoute.Pos(ss, 19f);
        float sbH = major ? 13f : 7.5f;
        matte.Box(new Vector3(sb.x, sbH * 0.5f, sb.z),
            new Vector3(13f, sbH, major ? 54f : 34f), yaw,
            major ? C(0.72f, 0.72f, 0.74f) : C(0.78f, 0.74f, 0.68f));
        matte.Box(new Vector3(sb.x, sbH + 0.4f, sb.z),
            new Vector3(14f, 0.8f, (major ? 54f : 34f) + 1f), yaw,
            C(0.4f, 0.44f, 0.48f));
        for (float y = 2.6f; y < sbH - 1f; y += 3f)
        {
            Vector3 wp = Offset(sb, yaw, -6.6f, 0f, 0f);
            glass.Box(new Vector3(wp.x, y, wp.z),
                new Vector3(0.18f, 1.9f, (major ? 50f : 30f)), yaw,
                C(0.38f, 0.54f, 0.68f));
        }
        emissive.Box(Offset(sb, yaw, -6.8f, sbH - 1.2f, 0f),
            new Vector3(0.24f, 1.1f, major ? 26f : 16f), yaw,
            C(0.12f, 0.4f, 0.8f));
        // footbridge across all tracks with stairs
        Vector3 fb = TokaidoRoute.Pos(ss, -5.5f);
        float deckY = fb.y + 6.6f;
        matte.Box(new Vector3(fb.x, deckY, fb.z),
            new Vector3(46f, 0.6f, 4.2f), yaw, C(0.6f, 0.62f, 0.64f));
        matte.Box(new Vector3(fb.x, deckY + 1.7f, fb.z),
            new Vector3(46f, 0.3f, 4.6f), yaw, C(0.46f, 0.5f, 0.54f));
        for (int side = 0; side < 2; side++)
        {
            float lat = side == 0 ? 4.6f : -4.6f;
            Vector3 stair = TokaidoRoute.Pos(ss, lat);
            matte.Box(new Vector3(stair.x, (deckY + stair.y) * 0.5f, stair.z),
                new Vector3(3.4f, deckY - stair.y, 5f), yaw,
                C(0.66f, 0.66f, 0.64f));
            Vector3 win = TokaidoRoute.Pos(ss, lat);
            glass.Box(new Vector3(win.x, deckY + 0.85f, win.z),
                new Vector3(3.5f, 1.1f, 5.1f), yaw, C(0.42f, 0.58f, 0.7f));
        }
        // departure indicator glow
        emissive.Box(new Vector3(fb.x, deckY - 0.9f, fb.z),
            new Vector3(6f, 0.8f, 0.3f), yaw, C(1f, 0.72f, 0.25f));
    }

    private void BuildYard(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder shiny, TokaidoMeshBuilder emissive,
        TokaidoMeshBuilder glass, float s0, float s1,
        ref TokaidoRoute.Rng rng)
    {
        float yardS = TokaidoRoute.YardS;
        // yard throat / storage tracks (only the part inside this chunk)
        for (int track = 0; track < 7; track++)
        {
            float lat = TokaidoRoute.YardLateral + track * 5.2f;
            for (float s = Math.Max(s0, yardS - 300f);
                 s < Math.Min(s1, yardS + 300f); s += 10f)
            {
                Vector3 a = TokaidoRoute.Pos(s, lat);
                Vector3 b = TokaidoRoute.Pos(s + 10f, lat);
                a.y = 1.1f; b.y = 1.1f;
                matte.Ribbon(a, b, 4.2f, -0.2f, C(0.42f, 0.4f, 0.37f));
                for (int r = 0; r < 2; r++)
                {
                    float off = r == 0 ? -0.72f : 0.72f;
                    Vector3 ra = TokaidoRoute.Pos(s, lat + off); ra.y = 1.1f;
                    Vector3 rb = TokaidoRoute.Pos(s + 10f, lat + off); rb.y = 1.1f;
                    shiny.Ribbon(ra, rb, 0.11f, 0.05f, C(0.8f, 0.83f, 0.86f));
                }
            }
            for (float s = Math.Max(s0, yardS - 300f);
                 s < Math.Min(s1, yardS + 300f); s += 3f)
            {
                Vector3 p = TokaidoRoute.Pos(s, lat);
                matte.Box(new Vector3(p.x, 1.0f, p.z),
                    new Vector3(2.5f, 0.16f, 0.55f),
                    TokaidoRoute.YawAt(s, lat), C(0.36f, 0.32f, 0.28f));
            }
        }
        // connecting curve from the inner down line into the yard
        for (float s = Math.Max(s0, 36.8f * 60f);
             s < Math.Min(s1, 38.7f * 60f); s += 8f)
        {
            float t0 = (s - 36.8f * 60f) / (1.9f * 60f);
            float t1 = (s + 8f - 36.8f * 60f) / (1.9f * 60f);
            float lat0 = DepotLateral(t0);
            float lat1 = DepotLateral(t1);
            Vector3 a = TokaidoRoute.Pos(s, lat0);
            Vector3 b = TokaidoRoute.Pos(s + 8f, lat1);
            a.y = TokaidoRoute.Lerp(TokaidoRoute.Elevation(s), 1.1f,
                Smooth01(t0));
            b.y = TokaidoRoute.Lerp(TokaidoRoute.Elevation(s + 8f), 1.1f,
                Smooth01(t1));
            matte.Ribbon(a, b, 4.4f, -0.22f, C(0.43f, 0.41f, 0.38f));
            for (int r = 0; r < 2; r++)
            {
                float off = r == 0 ? -0.72f : 0.72f;
                Vector3 ra = new Vector3(a.x + off, a.y, a.z);
                Vector3 rb = new Vector3(b.x + off, b.y, b.z);
                shiny.Ribbon(ra, rb, 0.11f, 0.05f, C(0.82f, 0.85f, 0.88f));
            }
            // catenary over the connection
            matte.Ribbon(a, b, 0.06f, 5.25f, C(0.18f, 0.18f, 0.19f));
        }
        // depot sheds, office and parked trains (built once, in centre chunk)
        if (yardS >= s0 && yardS < s1)
        {
            float yaw = TokaidoRoute.YawAt(yardS, TokaidoRoute.YardLateral);
            for (int shed = 0; shed < 2; shed++)
            {
                float lat = TokaidoRoute.YardLateral - 4f + shed * 21f;
                Vector3 c = TokaidoRoute.Pos(yardS + 60f, lat);
                matte.Box(new Vector3(c.x, 5.2f, c.z),
                    new Vector3(19f, 10.4f, 150f), yaw, C(0.66f, 0.68f, 0.7f));
                matte.Roof(new Vector3(c.x, 10.4f, c.z), 20f, 152f, 3.4f,
                    yaw, C(0.42f, 0.48f, 0.54f));
                // open shed mouths facing the throat
                Vector3 mouth = TokaidoRoute.Pos(yardS - 16f, lat);
                matte.Box(new Vector3(mouth.x, 4.4f, mouth.z),
                    new Vector3(16f, 8.8f, 1.2f), yaw, C(0.12f, 0.13f, 0.15f));
                for (float y = 3f; y < 9f; y += 3f)
                {
                    Vector3 wp = Offset(c, yaw, 9.6f, 0f, 0f);
                    glass.Box(new Vector3(wp.x, y, wp.z),
                        new Vector3(0.16f, 1.7f, 140f), yaw,
                        C(0.4f, 0.55f, 0.68f));
                }
                emissive.Box(new Vector3(mouth.x, 9.6f, mouth.z),
                    new Vector3(12f, 1f, 0.4f), yaw, C(0.15f, 0.45f, 0.85f));
            }
            // office / crew building
            Vector3 office = TokaidoRoute.Pos(yardS - 90f,
                TokaidoRoute.YardLateral + 42f);
            matte.Box(new Vector3(office.x, 7f, office.z),
                new Vector3(16f, 14f, 34f), yaw, C(0.76f, 0.74f, 0.7f));
            for (float y = 3f; y < 13f; y += 3.2f)
            {
                Vector3 wp = Offset(office, yaw, -8.1f, 0f, 0f);
                glass.Box(new Vector3(wp.x, y, wp.z),
                    new Vector3(0.16f, 1.8f, 30f), yaw, C(0.4f, 0.55f, 0.68f));
            }
            // yard floodlight masts
            for (int i = 0; i < 6; i++)
            {
                float s = yardS - 150f + i * 60f;
                Vector3 p = TokaidoRoute.Pos(s,
                    TokaidoRoute.YardLateral + 38f);
                matte.Box(new Vector3(p.x, 7f, p.z),
                    new Vector3(0.4f, 14f, 0.4f), yaw, C(0.45f, 0.47f, 0.5f));
                emissive.Box(new Vector3(p.x, 14.3f, p.z),
                    new Vector3(2.4f, 0.7f, 0.7f), yaw, C(1f, 0.95f, 0.82f));
            }
            // parked trains on storage tracks
            for (int i = 0; i < 3; i++)
            {
                float lat = TokaidoRoute.YardLateral + 5.2f * (1 + i * 2);
                List<Transform> cars = BuildTrain(transform, new int[] { 0, 4, 5 }[i % 3], 6);
                PlaceCars(cars, yardS + 40f - i * 30f,
                    delegate(float s) { return lat; }, 1, 1.1f);
            }
        }
    }

    public static float Smooth01(float t)
    {
        t = TokaidoRoute.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    // Lateral offset of the depot connection at curve parameter t (0..1).
    public static float DepotLateral(float t)
    {
        return TokaidoRoute.Lerp(TokaidoRoute.DownInner,
            TokaidoRoute.YardLateral + 10.4f, Smooth01(t));
    }

    // ------------------------------------------------------------------
    // Trains
    // kind: 0 = 225/223 series (blue stripe), 1 = 321/207 series,
    //       2 = freight locomotive + container wagons
    // ------------------------------------------------------------------
    public const float CarLength = 12.4f;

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
        "M250系（スーパーレールカーゴ）", "HC85系（ひだ）"
    };
    public const int VehicleCount = 22;

    public static bool IsFreightKind(int kind)
    {
        return kind == 2 || kind == 13 || kind == 14 || kind == 15 ||
            kind == 16 || kind == 20;
    }

    private struct VehicleSpec
    {
        public Color Body, Stripe, Stripe2;
        public int Doors;      // per side
        public int CabStyle;   // 0 gangway flat, 1 streamlined, 2 limited flat
        public int SeatStyle;  // 0 long, 1 cross, 2 reclining, 3 sleeper
        public bool Pantograph;
    }

    private static VehicleSpec SpecFor(int kind)
    {
        var s = new VehicleSpec
        {
            Body = C(0.9f, 0.91f, 0.93f), Stripe = C(0.08f, 0.32f, 0.72f),
            Stripe2 = C(0.35f, 0.65f, 0.9f), Doors = 3, CabStyle = 0,
            SeatStyle = 1, Pantograph = true
        };
        switch (kind)
        {
            case 1: // 321: stainless, blue/orange, 4 doors, long seats
                s.Body = C(0.82f, 0.84f, 0.86f); s.Doors = 4;
                s.Stripe = C(0.1f, 0.35f, 0.75f);
                s.Stripe2 = C(0.92f, 0.5f, 0.14f); s.SeatStyle = 0; break;
            case 3: // 207: stainless, blue stripe, 4 doors
                s.Body = C(0.84f, 0.85f, 0.87f); s.Doors = 4;
                s.Stripe = C(0.12f, 0.3f, 0.68f);
                s.Stripe2 = C(0.55f, 0.7f, 0.88f); s.SeatStyle = 0; break;
            case 4: // 223: white, blue stripes, 3 doors
                s.Body = C(0.93f, 0.94f, 0.95f); break;
            case 5: // 221: white, blue/brown, 3 doors
                s.Stripe = C(0.14f, 0.3f, 0.62f);
                s.Stripe2 = C(0.55f, 0.38f, 0.24f); break;
            case 6: // 281 Haruka: white/blue/grey, streamlined
                s.Stripe = C(0.1f, 0.3f, 0.66f);
                s.Stripe2 = C(0.45f, 0.5f, 0.56f);
                s.Doors = 2; s.CabStyle = 1; s.SeatStyle = 2; break;
            case 7: // 271 Haruka
                s.Stripe = C(0.12f, 0.34f, 0.7f);
                s.Stripe2 = C(0.6f, 0.66f, 0.72f);
                s.Doors = 2; s.CabStyle = 1; s.SeatStyle = 2; break;
            case 8: // 287 Kuroshio: white, blue wave stripe
                s.Stripe = C(0.08f, 0.38f, 0.72f);
                s.Stripe2 = C(0.3f, 0.62f, 0.86f);
                s.Doors = 2; s.CabStyle = 2; s.SeatStyle = 2; break;
            case 9: // 289: ex-683 body, blue
                s.Stripe = C(0.1f, 0.32f, 0.68f);
                s.Stripe2 = C(0.5f, 0.58f, 0.66f);
                s.Doors = 2; s.CabStyle = 1; s.SeatStyle = 2; break;
            case 10: // 681 Thunderbird
                s.Stripe = C(0.12f, 0.3f, 0.62f);
                s.Stripe2 = C(0.55f, 0.6f, 0.66f);
                s.Doors = 2; s.CabStyle = 1; s.SeatStyle = 2; break;
            case 11: // 683 Thunderbird
                s.Stripe = C(0.1f, 0.32f, 0.66f);
                s.Stripe2 = C(0.62f, 0.68f, 0.74f);
                s.Doors = 2; s.CabStyle = 1; s.SeatStyle = 2; break;
            case 12: // HOT7000 Super Hakuto: white/red/blue diesel
                s.Stripe = C(0.78f, 0.16f, 0.16f);
                s.Stripe2 = C(0.14f, 0.3f, 0.66f);
                s.Doors = 2; s.CabStyle = 1; s.SeatStyle = 2;
                s.Pantograph = false; break;
            case 17: // 283 Kuroshio Ocean Arrow: white/blue streamlined
                s.Stripe = C(0.1f, 0.42f, 0.74f);
                s.Stripe2 = C(0.4f, 0.7f, 0.9f);
                s.Doors = 2; s.CabStyle = 1; s.SeatStyle = 2; break;
            case 18: // KiHa189 Hamakaze: white/green diesel
                s.Stripe = C(0.16f, 0.5f, 0.34f);
                s.Stripe2 = C(0.5f, 0.72f, 0.52f);
                s.Doors = 2; s.CabStyle = 2; s.SeatStyle = 2;
                s.Pantograph = false; break;
            case 19: // 285 Sunrise sleeper: cream/blue
                s.Body = C(0.92f, 0.88f, 0.8f);
                s.Stripe = C(0.14f, 0.28f, 0.58f);
                s.Stripe2 = C(0.72f, 0.3f, 0.24f);
                s.Doors = 1; s.CabStyle = 1; s.SeatStyle = 3; break;
            case 21: // HC85 Hida: silver/red hybrid diesel
                s.Body = C(0.84f, 0.85f, 0.87f);
                s.Stripe = C(0.72f, 0.18f, 0.18f);
                s.Stripe2 = C(0.3f, 0.32f, 0.36f);
                s.Doors = 2; s.CabStyle = 2; s.SeatStyle = 2;
                s.Pantograph = false; break;
        }
        return s;
    }

    public static int SeatStyleFor(int kind)
    {
        return SpecFor(kind).SeatStyle;
    }


    public static List<Transform> BuildTrain(Transform parent, int kind,
        int carCount)
    {
        var cars = new List<Transform>();
        for (int i = 0; i < carCount; i++)
        {
            var carRoot = new GameObject("Car" + i);
            carRoot.transform.SetParent(parent, false);
            var matte = new TokaidoMeshBuilder();
            var emissive = new TokaidoMeshBuilder();
            var glass = new TokaidoMeshBuilder();
            if (IsFreightKind(kind))
            {
                if (kind == 20)
                {
                    // M250 Super Rail Cargo: powered container cars
                    BuildWagon(matte, i);
                    if (i == 0 || i == carCount - 1)
                        BuildM250Cab(matte, emissive, glass, i == 0);
                }
                else if (i == 0) BuildLocomotive(matte, emissive, glass, kind);
                else BuildWagon(matte, i);
            }
            else
            {
                BuildPassengerCar(matte, emissive, glass, kind,
                    i == 0, i == carCount - 1);
            }
            TokaidoMaterials.MeshObject("Body", carRoot.transform, matte,
                TokaidoMaterials.Matte, true);
            TokaidoMaterials.MeshObject("Lights", carRoot.transform, emissive,
                TokaidoMaterials.Emissive, false);
            TokaidoMaterials.MeshObject("Windows", carRoot.transform, glass,
                TokaidoMaterials.Glass, false);
            cars.Add(carRoot.transform);
        }
        return cars;
    }

    private static void BuildPassengerCar(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder emissive, TokaidoMeshBuilder glass, int kind,
        bool head, bool tail)
    {
        VehicleSpec spec = SpecFor(kind);
        Color body = spec.Body;
        Color stripe = spec.Stripe;
        Color stripe2 = spec.Stripe2;
        float len = CarLength - 0.5f;
        // body shell, skirt, roof
        matte.Box(new Vector3(0f, 2.05f, 0f), new Vector3(2.9f, 2.5f, len),
            0f, body);
        matte.Box(new Vector3(0f, 0.62f, 0f), new Vector3(2.7f, 0.55f, len),
            0f, C(0.32f, 0.33f, 0.35f));
        matte.Box(new Vector3(0f, 3.42f, 0f), new Vector3(2.55f, 0.3f, len),
            0f, C(0.72f, 0.73f, 0.75f));
        // roof AC units + pantograph on middle cars
        matte.Box(new Vector3(0f, 3.72f, 0f), new Vector3(1.7f, 0.32f, 4.6f),
            0f, C(0.62f, 0.63f, 0.65f));
        if (!head && !tail && spec.Pantograph)
        {
            matte.Beam(new Vector3(-0.7f, 3.6f, -1.6f),
                new Vector3(0f, 5.15f, 0f), 0.09f, C(0.25f, 0.25f, 0.27f));
            matte.Beam(new Vector3(0.7f, 3.6f, -1.6f),
                new Vector3(0f, 5.15f, 0f), 0.09f, C(0.25f, 0.25f, 0.27f));
            matte.Beam(new Vector3(-0.7f, 3.6f, 1.6f),
                new Vector3(0f, 5.15f, 0f), 0.09f, C(0.25f, 0.25f, 0.27f));
            matte.Beam(new Vector3(0.7f, 3.6f, 1.6f),
                new Vector3(0f, 5.15f, 0f), 0.09f, C(0.25f, 0.25f, 0.27f));
            matte.Box(new Vector3(0f, 5.22f, 0f),
                new Vector3(1.9f, 0.1f, 0.5f), 0f, C(0.2f, 0.2f, 0.22f));
        }
        // side stripes, window band, doors
        for (int side = 0; side < 2; side++)
        {
            float x = side == 0 ? 1.47f : -1.47f;
            matte.Box(new Vector3(x, 1.28f, 0f), new Vector3(0.06f, 0.5f, len),
                0f, stripe);
            matte.Box(new Vector3(x, 1.62f, 0f), new Vector3(0.06f, 0.18f, len),
                0f, stripe2);
            glass.Box(new Vector3(x, 2.55f, 0f),
                new Vector3(0.06f, 0.95f, len * 0.94f), 0f,
                C(0.22f, 0.34f, 0.46f));
            // window pillars
            for (float z = -len * 0.45f; z <= len * 0.45f; z += 1.55f)
                matte.Box(new Vector3(x, 2.55f, z),
                    new Vector3(0.08f, 0.95f, 0.22f), 0f, body);
            // plug doors per side (4: 207/321, 3: 221/223/225,
            // 2: limited express, 1: sleeper)
            for (int d = 0; d < spec.Doors; d++)
            {
                float frac = spec.Doors == 1 ? 0f
                    : -0.4f + 0.8f * d / (spec.Doors - 1);
                float z = len * frac;
                matte.Box(new Vector3(x, 1.95f, z),
                    new Vector3(0.09f, 2.15f, 1.35f), 0f,
                    TokaidoRoute.Shade(body, 0.94f));
                glass.Box(new Vector3(x, 2.5f, z),
                    new Vector3(0.11f, 0.85f, 0.95f), 0f,
                    C(0.26f, 0.4f, 0.52f));
                matte.Box(new Vector3(x, 1.95f, z),
                    new Vector3(0.12f, 2.15f, 0.07f), 0f, C(0.4f, 0.4f, 0.42f));
            }
            // destination indicator
            emissive.Box(new Vector3(x, 3.12f, len * 0.32f),
                new Vector3(0.08f, 0.34f, 1.5f), 0f, C(1f, 0.66f, 0.2f));
        }
        // cab ends
        if (head || tail)
        {
            float zSign = head ? 1f : -1f;
            float z = zSign * (len * 0.5f);
            if (spec.CabStyle == 1)
            {
                // streamlined nose (281/271/683/HOT7000/283/285 etc.)
                matte.Box(new Vector3(0f, 1.75f, z + zSign * 0.85f),
                    new Vector3(2.7f, 1.9f, 1.8f), 0f, body);
                matte.Box(new Vector3(0f, 2.85f, z + zSign * 0.45f),
                    new Vector3(2.8f, 1.1f, 1.0f), 0f, body);
                matte.Box(new Vector3(0f, 1.15f, z + zSign * 1.55f),
                    new Vector3(2.3f, 0.9f, 0.8f), 0f, stripe);
            }
            else
            {
                matte.Box(new Vector3(0f, 2.1f, z + zSign * 0.28f),
                    new Vector3(2.86f, 2.55f, 0.6f), 0f, body);
                if (spec.CabStyle == 0)
                    // through gangway bellows
                    matte.Box(new Vector3(0f, 2.05f, z + zSign * 0.62f),
                        new Vector3(1.15f, 2.2f, 0.14f), 0f,
                        C(0.22f, 0.22f, 0.24f));
            }
            glass.Box(new Vector3(0f, 2.75f, z + zSign * 0.62f),
                new Vector3(2.3f, 1.05f, 0.1f), 0f, C(0.16f, 0.26f, 0.38f));
            matte.Box(new Vector3(0f, 1.35f, z + zSign * 0.62f),
                new Vector3(2.86f, 0.55f, 0.1f), 0f, stripe);
            emissive.Box(new Vector3(0f, 3.28f, z + zSign * 0.62f),
                new Vector3(1.5f, 0.36f, 0.1f), 0f, C(1f, 0.66f, 0.2f));
            for (int side = 0; side < 2; side++)
            {
                float x = side == 0 ? 1.05f : -1.05f;
                emissive.Box(new Vector3(x, 1.95f, z + zSign * 0.64f),
                    new Vector3(0.5f, 0.34f, 0.1f), 0f,
                    head ? C(1f, 0.96f, 0.82f) : C(1f, 0.2f, 0.16f));
            }
            // gangway / skirt
            matte.Box(new Vector3(0f, 0.55f, z + zSign * 0.4f),
                new Vector3(2.4f, 0.7f, 0.5f), 0f, C(0.3f, 0.3f, 0.32f));
        }
        // bogies and wheels
        for (int b = 0; b < 2; b++)
        {
            float z = b == 0 ? -len * 0.36f : len * 0.36f;
            matte.Box(new Vector3(0f, 0.42f, z), new Vector3(2.2f, 0.5f, 2.6f),
                0f, C(0.16f, 0.16f, 0.18f));
            for (int w = 0; w < 4; w++)
            {
                float wx = (w % 2 == 0) ? 0.78f : -0.78f;
                float wz = z + (w < 2 ? -0.85f : 0.85f);
                matte.Box(new Vector3(wx, 0.34f, wz),
                    new Vector3(0.18f, 0.68f, 0.68f), 0f, C(0.1f, 0.1f, 0.11f));
            }
        }
    }

    private static void BuildM250Cab(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder emissive, TokaidoMeshBuilder glass, bool head)
    {
        float zSign = head ? 1f : -1f;
        float z = zSign * (CarLength * 0.5f - 0.4f);
        matte.Box(new Vector3(0f, 2.2f, z), new Vector3(2.85f, 2.7f, 1.1f),
            0f, C(0.88f, 0.89f, 0.9f));
        matte.Box(new Vector3(0f, 1.4f, z + zSign * 0.58f),
            new Vector3(2.85f, 0.6f, 0.1f), 0f, C(0.75f, 0.2f, 0.18f));
        glass.Box(new Vector3(0f, 2.9f, z + zSign * 0.58f),
            new Vector3(2.25f, 0.95f, 0.1f), 0f, C(0.16f, 0.26f, 0.38f));
        emissive.Box(new Vector3(0f, 3.42f, z + zSign * 0.58f),
            new Vector3(1.4f, 0.32f, 0.1f), 0f, C(1f, 0.66f, 0.2f));
    }

    private static void BuildLocomotive(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder emissive, TokaidoMeshBuilder glass, int kind)
    {
        bool shunter = kind == 15 || kind == 16; // HD300 / DD200
        float len = shunter ? CarLength * 0.72f : CarLength - 0.6f;
        Color body = kind == 13 ? C(0.14f, 0.3f, 0.58f)      // EF66-100 blue
            : kind == 14 ? C(0.72f, 0.16f, 0.14f)             // EF510 red
            : kind == 15 ? C(0.3f, 0.55f, 0.42f)              // HD300 green
            : kind == 16 ? C(0.62f, 0.2f, 0.18f)              // DD200 red
            : C(0.16f, 0.34f, 0.62f);                         // EF210 blue
        matte.Box(new Vector3(0f, 2.15f, 0f), new Vector3(2.9f, 2.7f, len),
            0f, body);
        matte.Box(new Vector3(0f, 3.62f, 0f), new Vector3(2.6f, 0.3f, len),
            0f, C(0.55f, 0.57f, 0.6f));
        matte.Box(new Vector3(0f, 0.6f, 0f), new Vector3(2.7f, 0.6f, len),
            0f, C(0.2f, 0.2f, 0.22f));
        for (int side = 0; side < 2; side++)
        {
            float x = side == 0 ? 1.47f : -1.47f;
            matte.Box(new Vector3(x, 1.5f, 0f), new Vector3(0.06f, 0.45f, len),
                0f, C(0.92f, 0.92f, 0.94f));
            for (float z = -len * 0.4f; z <= len * 0.4f; z += 1.9f)
                matte.Box(new Vector3(x, 2.7f, z),
                    new Vector3(0.07f, 0.9f, 1.2f), 0f, C(0.12f, 0.2f, 0.34f));
        }
        for (int end = 0; end < 2; end++)
        {
            float zSign = end == 0 ? 1f : -1f;
            float z = zSign * len * 0.5f;
            glass.Box(new Vector3(0f, 2.85f, z + zSign * 0.06f),
                new Vector3(2.2f, 0.95f, 0.1f), 0f, C(0.16f, 0.26f, 0.38f));
            for (int side = 0; side < 2; side++)
            {
                float x = side == 0 ? 1.02f : -1.02f;
                emissive.Box(new Vector3(x, 1.9f, z + zSign * 0.08f),
                    new Vector3(0.48f, 0.4f, 0.1f), 0f, C(1f, 0.96f, 0.82f));
            }
        }
        if (shunter)
        {
            // centre cab, bonnets, warning stripes, exhaust stack
            matte.Box(new Vector3(0f, 3.15f, 0f),
                new Vector3(2.5f, 1.15f, 2.6f), 0f, body);
            glass.Box(new Vector3(0f, 3.35f, 1.32f),
                new Vector3(2.1f, 0.75f, 0.1f), 0f, C(0.16f, 0.26f, 0.38f));
            glass.Box(new Vector3(0f, 3.35f, -1.32f),
                new Vector3(2.1f, 0.75f, 0.1f), 0f, C(0.16f, 0.26f, 0.38f));
            matte.Box(new Vector3(0f, 3.95f, -1.8f),
                new Vector3(0.7f, 0.7f, 0.7f), 0f, C(0.25f, 0.25f, 0.27f));
            for (int end = 0; end < 2; end++)
            {
                float zs = end == 0 ? 1f : -1f;
                matte.Box(new Vector3(0f, 0.75f, zs * len * 0.52f),
                    new Vector3(2.7f, 0.7f, 0.24f), 0f, C(0.95f, 0.75f, 0.15f));
            }
        }
        // pantographs (electric locomotives only)
        for (int p = 0; p < (shunter ? 0 : 2); p++)
        {
            float z = p == 0 ? -3.4f : 3.4f;
            matte.Beam(new Vector3(-0.7f, 3.8f, z - 1.2f),
                new Vector3(0f, 5.15f, z), 0.09f, C(0.22f, 0.22f, 0.24f));
            matte.Beam(new Vector3(0.7f, 3.8f, z + 1.2f),
                new Vector3(0f, 5.15f, z), 0.09f, C(0.22f, 0.22f, 0.24f));
            matte.Box(new Vector3(0f, 5.22f, z), new Vector3(1.9f, 0.1f, 0.5f),
                0f, C(0.18f, 0.18f, 0.2f));
        }
        for (int b = 0; b < 3; b++)
        {
            float z = -len * 0.38f + b * len * 0.38f;
            matte.Box(new Vector3(0f, 0.42f, z), new Vector3(2.2f, 0.5f, 2.8f),
                0f, C(0.14f, 0.14f, 0.16f));
        }
    }

    private static void BuildWagon(TokaidoMeshBuilder matte, int index)
    {
        float len = CarLength - 0.7f;
        matte.Box(new Vector3(0f, 0.85f, 0f), new Vector3(2.7f, 0.5f, len),
            0f, C(0.3f, 0.3f, 0.32f));
        Color[] containerColors =
        {
            C(0.2f, 0.45f, 0.75f), C(0.75f, 0.4f, 0.18f), C(0.35f, 0.6f, 0.4f),
            C(0.7f, 0.7f, 0.72f), C(0.55f, 0.3f, 0.55f)
        };
        for (int i = 0; i < 2; i++)
        {
            float z = i == 0 ? -len * 0.26f : len * 0.26f;
            Color col = containerColors[(index + i) % containerColors.Length];
            matte.Box(new Vector3(0f, 2.15f, z),
                new Vector3(2.55f, 2.1f, len * 0.46f), 0f, col);
            for (float rib = -len * 0.2f; rib <= len * 0.2f; rib += 0.9f)
            {
                for (int side = 0; side < 2; side++)
                {
                    float x = side == 0 ? 1.29f : -1.29f;
                    matte.Box(new Vector3(x, 2.15f, z + rib),
                        new Vector3(0.06f, 2f, 0.16f), 0f,
                        TokaidoRoute.Shade(col, 0.82f));
                }
            }
        }
        for (int b = 0; b < 2; b++)
        {
            float z = b == 0 ? -len * 0.36f : len * 0.36f;
            matte.Box(new Vector3(0f, 0.4f, z), new Vector3(2.1f, 0.45f, 2.4f),
                0f, C(0.15f, 0.15f, 0.17f));
        }
    }

    // Place a consist along the route. frontS is the leading end in the
    // direction of travel; lateralAt gives the track offset at a distance.
    public static void PlaceCars(List<Transform> cars, float frontS,
        Func<float, float> lateralAt, int direction)
    {
        PlaceCars(cars, frontS, lateralAt, direction, -1f);
    }

    public static void PlaceCars(List<Transform> cars, float frontS,
        Func<float, float> lateralAt, int direction, float fixedY)
    {
        for (int i = 0; i < cars.Count; i++)
        {
            float centreS = frontS - direction * (CarLength * 0.5f + i * CarLength);
            float lateral = lateralAt(centreS);
            Vector3 p = TokaidoRoute.Pos(centreS, lateral);
            if (fixedY >= 0f) p.y = fixedY;
            else if (centreS > 36.8f * 60f && centreS < 38.7f * 60f &&
                     lateral < -10f)
            {
                float t = (centreS - 36.8f * 60f) / (1.9f * 60f);
                p.y = TokaidoRoute.Lerp(p.y, 1.1f, Smooth01(t));
            }
            else if (lateral < -40f && centreS > 27f * 60f &&
                     centreS < 31.4f * 60f)
            {
                // Torikai branch: elevated line descending to the terminal.
                float t = TokaidoRoute.Clamp01((-lateral - 40f) / 110f);
                p.y = TokaidoRoute.Lerp(p.y, 1.2f, Smooth01(t));
            }
            cars[i].position = p;
            float yaw = TokaidoRoute.YawAt(centreS, lateral);
            if (direction < 0) yaw += 180f;
            cars[i].rotation = Quaternion.Euler(0f, yaw, 0f);
        }
    }

    private void SpawnOtherTrains()
    {
        var rng = new TokaidoRoute.Rng(4242);
        int[] variety = { 3, 0, 6, 4, 11, 13, 1, 5, 12, 14 };
        for (int i = 0; i < variety.Length; i++)
        {
            bool freight = IsFreightKind(variety[i]);
            int dir = i % 2 == 0 ? -1 : 1;
            float lateral;
            if (freight)
                lateral = dir > 0 ? TokaidoRoute.FreightDown
                    : TokaidoRoute.FreightUp;
            else if (i % 3 == 0)
                lateral = dir > 0 ? TokaidoRoute.DownOuter
                    : TokaidoRoute.UpOuter;
            else
                lateral = dir > 0 ? TokaidoRoute.DownInner
                    : TokaidoRoute.UpInner;
            List<Transform> cars = BuildTrain(transform,
                variety[i], freight ? 9 : 8);
            var train = new OtherTrain
            {
                Cars = cars,
                S = rng.Range(200f, TokaidoRoute.TotalLength - 200f),
                SpeedKmh = freight ? 82f : rng.Range(88f, 118f),
                Lateral = lateral,
                Direction = dir,
                Freight = freight
            };
            otherTrains.Add(train);
            PlaceOtherTrain(train);
        }
    }

    private void PlaceOtherTrain(OtherTrain train)
    {
        float lateral = train.Lateral;
        bool freight = train.Freight;
        PlaceCars(train.Cars, train.S, delegate(float s)
        {
            return lateral + (freight ? TokaidoRoute.FreightBypass(s) : 0f);
        }, train.Direction);
    }

    private void TickOtherTrains(float dt, float playerS)
    {
        for (int i = 0; i < otherTrains.Count; i++)
        {
            OtherTrain train = otherTrains[i];
            train.S += train.Direction * train.SpeedKmh / 3.6f * 0.6f * dt;
            if (train.S > TokaidoRoute.TotalLength + 160f)
                train.S = -120f;
            if (train.S < -160f)
                train.S = TokaidoRoute.TotalLength + 120f;
            bool near = Math.Abs(train.S - playerS) < viewDistance + 200f;
            for (int c = 0; c < train.Cars.Count; c++)
            {
                GameObject go = train.Cars[c].gameObject;
                if (go.activeSelf != near) go.SetActive(near);
            }
            if (near) PlaceOtherTrain(train);
        }
    }

    private void SpawnRoadCars()
    {
        var rng = new TokaidoRoute.Rng(777);
        Color[] carColors =
        {
            C(0.85f, 0.86f, 0.88f), C(0.2f, 0.3f, 0.6f), C(0.75f, 0.22f, 0.2f),
            C(0.25f, 0.25f, 0.28f), C(0.6f, 0.65f, 0.7f), C(0.3f, 0.55f, 0.4f)
        };
        for (int i = 0; i < 26; i++)
        {
            var root = new GameObject("RoadCar" + i);
            root.transform.SetParent(transform, false);
            var matte = new TokaidoMeshBuilder();
            var glass = new TokaidoMeshBuilder();
            Color col = carColors[rng.Int(0, carColors.Length)];
            bool truck = rng.Chance(0.25f);
            if (truck)
            {
                matte.Box(new Vector3(0f, 1.7f, -0.6f),
                    new Vector3(2.3f, 2.6f, 5.6f), 0f, C(0.88f, 0.88f, 0.9f));
                matte.Box(new Vector3(0f, 1.15f, 3.1f),
                    new Vector3(2.2f, 1.7f, 1.8f), 0f, col);
                glass.Box(new Vector3(0f, 1.65f, 3.95f),
                    new Vector3(1.9f, 0.8f, 0.12f), 0f, C(0.3f, 0.42f, 0.55f));
            }
            else
            {
                matte.Box(new Vector3(0f, 0.62f, 0f),
                    new Vector3(1.8f, 0.75f, 4.4f), 0f, col);
                glass.Box(new Vector3(0f, 1.18f, -0.15f),
                    new Vector3(1.62f, 0.62f, 2.2f), 0f, C(0.28f, 0.4f, 0.52f));
                matte.Box(new Vector3(0f, 1.52f, -0.15f),
                    new Vector3(1.66f, 0.1f, 2.3f), 0f,
                    TokaidoRoute.Shade(col, 1.05f));
            }
            for (int w = 0; w < 4; w++)
            {
                float wx = (w % 2 == 0) ? 0.82f : -0.82f;
                float wz = w < 2 ? 1.45f : -1.45f;
                if (truck) wz = w < 2 ? 3.1f : -2.2f;
                matte.Box(new Vector3(wx, 0.34f, wz),
                    new Vector3(0.24f, 0.68f, 0.68f), 0f, C(0.1f, 0.1f, 0.11f));
            }
            TokaidoMaterials.MeshObject("CarBody", root.transform, matte,
                TokaidoMaterials.Matte, true);
            TokaidoMaterials.MeshObject("CarGlass", root.transform, glass,
                TokaidoMaterials.Glass, false);
            int dir = i % 2 == 0 ? 1 : -1;
            roadCars.Add(new RoadCar
            {
                Root = root.transform,
                S = rng.Range(0f, TokaidoRoute.TotalLength),
                SpeedKmh = rng.Range(34f, 58f),
                Lateral = dir > 0 ? 25.2f : -29.2f,
                Direction = dir
            });
        }
    }

    private void TickRoadCars(float dt, float playerS)
    {
        for (int i = 0; i < roadCars.Count; i++)
        {
            RoadCar car = roadCars[i];
            car.S += car.Direction * car.SpeedKmh / 3.6f * 0.6f * dt;
            if (car.S > TokaidoRoute.TotalLength + 80f) car.S = -60f;
            if (car.S < -80f) car.S = TokaidoRoute.TotalLength + 60f;
            bool near = Math.Abs(car.S - playerS) < viewDistance;
            if (car.Root.gameObject.activeSelf != near)
                car.Root.gameObject.SetActive(near);
            if (!near) continue;
            Vector3 p = TokaidoRoute.Pos(car.S, car.Lateral);
            car.Root.position = new Vector3(p.x, 0.08f, p.z);
            float yaw = TokaidoRoute.YawAt(car.S, car.Lateral);
            if (car.Direction < 0) yaw += 180f;
            car.Root.rotation = Quaternion.Euler(0f, yaw, 0f);
        }
    }

    // ------------------------------------------------------------------
    // Osaka Freight Terminal (Torikai) and its single-track branch from
    // Suita Freight Terminal, plus the Suita freight yard itself.
    // ------------------------------------------------------------------
    public static float TorikaiLateralAt(float s, bool inbound)
    {
        float branchS = TokaidoRoute.TorikaiBranchKm * TokaidoRoute.MetresPerKm;
        float termS = TokaidoRoute.TorikaiTerminalKm * TokaidoRoute.MetresPerKm;
        float mainLat = inbound ? TokaidoRoute.FreightUp
            : TokaidoRoute.FreightDown;
        if (s >= branchS) return mainLat;
        if (s <= termS) return TokaidoRoute.TorikaiLateral;
        float t = (branchS - s) / (branchS - termS);
        return TokaidoRoute.Lerp(mainLat, TokaidoRoute.TorikaiLateral,
            Smooth01(t));
    }

    private void BuildTorikai(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder shiny, TokaidoMeshBuilder emissive,
        TokaidoMeshBuilder glass, TokaidoMeshBuilder water,
        float s0, float s1, ref TokaidoRoute.Rng rng)
    {
        float branchS = TokaidoRoute.TorikaiBranchKm * 60f;
        float termS = TokaidoRoute.TorikaiTerminalKm * 60f;
        // branch track (elevated, sound-walled through housing, as built)
        for (float s = Math.Max(s0, termS - 60f);
             s < Math.Min(s1, branchS + 30f); s += 8f)
        {
            float latA = TorikaiLateralAt(s, true);
            float latB = TorikaiLateralAt(s + 8f, true);
            Vector3 a = TokaidoRoute.Pos(s, latA);
            Vector3 b = TokaidoRoute.Pos(s + 8f, latB);
            float tA = TokaidoRoute.Clamp01((-latA - 40f) / 110f);
            float tB = TokaidoRoute.Clamp01((-latB - 40f) / 110f);
            a.y = TokaidoRoute.Lerp(a.y, 1.2f, Smooth01(tA));
            b.y = TokaidoRoute.Lerp(b.y, 1.2f, Smooth01(tB));
            matte.Ribbon(a, b, 4.4f, -0.22f, C(0.43f, 0.41f, 0.38f));
            for (int r = 0; r < 2; r++)
            {
                float off = r == 0 ? -0.72f : 0.72f;
                shiny.Ribbon(new Vector3(a.x + off, a.y, a.z),
                    new Vector3(b.x + off, b.y, b.z), 0.11f, 0.05f,
                    C(0.82f, 0.85f, 0.88f));
            }
            matte.Ribbon(a, b, 0.06f, 5.25f, C(0.18f, 0.18f, 0.19f));
            // tall sound walls on the elevated residential section
            if (a.y > 3.2f)
            {
                float yaw = TokaidoRoute.YawAt(s, latA);
                for (int side = 0; side < 2; side++)
                {
                    Vector3 w = Offset(a, yaw, side == 0 ? 3.1f : -3.1f,
                        1.9f, 4f);
                    matte.Box(w, new Vector3(0.2f, 4.2f, 8.4f), yaw,
                        C(0.7f, 0.74f, 0.7f));
                }
                matte.Box(new Vector3(a.x, a.y - 1.1f, a.z),
                    new Vector3(7.6f, 1.1f, 8.4f), yaw, C(0.58f, 0.58f, 0.57f));
            }
            // catenary poles
            if (((int)(s / 8f)) % 5 == 0)
            {
                float yaw = TokaidoRoute.YawAt(s, latA);
                Vector3 pole = Offset(a, yaw, 3.6f, 3.2f, 0f);
                matte.Box(pole, new Vector3(0.34f, 6.4f, 0.34f), yaw,
                    C(0.42f, 0.45f, 0.48f));
                matte.Beam(new Vector3(pole.x, pole.y + 3.1f, pole.z),
                    new Vector3(a.x, a.y + 5.5f, a.z), 0.16f,
                    C(0.42f, 0.45f, 0.48f));
            }
        }
        // terminal yard: only in chunks overlapping the terminal footprint
        float yardS0 = 27.7f * 60f, yardS1 = 29.5f * 60f;
        if (s1 <= yardS0 || s0 >= yardS1) return;
        float lo = Math.Max(s0, yardS0), hi = Math.Min(s1, yardS1);
        // concrete apron
        for (float s = lo; s < hi; s += 20f)
        {
            Vector3 a = TokaidoRoute.Pos(s, -150f); a.y = 0.55f;
            Vector3 b = TokaidoRoute.Pos(s + 20f, -150f); b.y = 0.55f;
            matte.Ribbon(a, b, 150f, 0f, C(0.56f, 0.56f, 0.55f));
        }
        // 4 arrival/departure tracks (north-east side), 6 loading tracks,
        // 2 sorting tracks: lateral bands across the yard
        float[] yardTracks = new float[12];
        for (int i = 0; i < 4; i++) yardTracks[i] = -196f + i * 5.4f;
        for (int i = 0; i < 6; i++) yardTracks[4 + i] = -168f + i * 6.4f;
        yardTracks[10] = -124f; yardTracks[11] = -118f;
        for (int t = 0; t < yardTracks.Length; t++)
        {
            float lat = yardTracks[t];
            for (float s = lo; s < hi; s += 10f)
            {
                Vector3 a = TokaidoRoute.Pos(s, lat); a.y = 1.2f;
                Vector3 b = TokaidoRoute.Pos(s + 10f, lat); b.y = 1.2f;
                matte.Ribbon(a, b, 4.2f, -0.2f, C(0.44f, 0.42f, 0.39f));
                for (int r = 0; r < 2; r++)
                {
                    float off = r == 0 ? -0.72f : 0.72f;
                    Vector3 ra = TokaidoRoute.Pos(s, lat + off); ra.y = 1.2f;
                    Vector3 rb = TokaidoRoute.Pos(s + 10f, lat + off); rb.y = 1.2f;
                    shiny.Ribbon(ra, rb, 0.11f, 0.05f, C(0.8f, 0.83f, 0.86f));
                }
            }
            for (float s = lo; s < hi; s += 3f)
            {
                Vector3 p = TokaidoRoute.Pos(s, lat);
                matte.Box(new Vector3(p.x, 1.1f, p.z),
                    new Vector3(2.5f, 0.16f, 0.55f),
                    TokaidoRoute.YawAt(s, lat), C(0.36f, 0.32f, 0.28f));
            }
        }
        // 3 container platforms between the loading tracks
        for (int plat = 0; plat < 3; plat++)
        {
            float lat = -161.6f + plat * 12.8f;
            for (float s = lo; s < hi; s += 20f)
            {
                Vector3 c = TokaidoRoute.Pos(s + 10f, lat);
                matte.Box(new Vector3(c.x, 1.05f, c.z),
                    new Vector3(5.6f, 1.0f, 20.4f),
                    TokaidoRoute.YawAt(s, lat), C(0.64f, 0.64f, 0.62f));
                matte.Box(new Vector3(c.x, 1.6f, c.z),
                    new Vector3(5.6f, 0.1f, 20.4f),
                    TokaidoRoute.YawAt(s, lat), C(0.72f, 0.72f, 0.7f));
            }
            // stacked containers + forklifts on each platform
            for (float s = lo + 6f; s < hi - 4f; s += rng.Range(9f, 15f))
            {
                Vector3 c = TokaidoRoute.Pos(s, lat + rng.Range(-1.4f, 1.4f));
                float yaw = TokaidoRoute.YawAt(s, lat);
                int stack = rng.Int(1, 4);
                for (int k = 0; k < stack; k++)
                {
                    Color col = ContainerColor(rng.Int(0, 6));
                    matte.Box(new Vector3(c.x, 2.85f + k * 2.5f, c.z),
                        new Vector3(2.5f, 2.45f, 6.1f), yaw, col);
                    matte.Box(new Vector3(c.x, 2.85f + k * 2.5f, c.z),
                        new Vector3(2.56f, 0.5f, 6.16f), yaw,
                        TokaidoRoute.Shade(col, 0.8f));
                }
                if (rng.Chance(0.5f))
                    BuildForklift(matte, emissive,
                        TokaidoRoute.Pos(s + 4f, lat + 2.2f), yaw + 90f);
            }
        }
        // terminal building, container inspection shed, shunter shed
        if (termS >= s0 && termS < s1)
        {
            float yaw = TokaidoRoute.YawAt(termS, -150f);
            Vector3 office = TokaidoRoute.Pos(termS - 46f, -104f);
            matte.Box(new Vector3(office.x, 6f, office.z),
                new Vector3(18f, 12f, 40f), yaw, C(0.78f, 0.76f, 0.72f));
            for (float y = 3f; y < 11f; y += 3f)
            {
                Vector3 wp = Offset(office, yaw, -9.1f, 0f, 0f);
                glass.Box(new Vector3(wp.x, y, wp.z),
                    new Vector3(0.16f, 1.8f, 36f), yaw, C(0.4f, 0.55f, 0.68f));
            }
            emissive.Box(Offset(office, yaw, -9.3f, 10.8f, 0f),
                new Vector3(0.24f, 1.2f, 24f), yaw, C(0.15f, 0.45f, 0.85f));
            Vector3 shed = TokaidoRoute.Pos(termS + 30f, -206f);
            matte.Box(new Vector3(shed.x, 4.6f, shed.z),
                new Vector3(14f, 9.2f, 90f), yaw, C(0.66f, 0.68f, 0.7f));
            matte.Roof(new Vector3(shed.x, 9.2f, shed.z), 15f, 92f, 2.8f,
                yaw, C(0.44f, 0.5f, 0.55f));
            // parked container wagons on sorting tracks
            for (int i = 0; i < 2; i++)
            {
                float lat = i == 0 ? -124f : -118f;
                List<Transform> cars = BuildTrain(transform, 2, 6);
                PlaceCars(cars, termS + 26f - i * 18f,
                    delegate(float s) { return lat; }, 1, 1.2f);
            }
            // shunting locomotive (HD300-like) near the throat
            List<Transform> shunter = BuildTrain(transform, 15, 1); // HD300
            PlaceCars(shunter, termS + 62f,
                delegate(float s) { return -180f; }, 1, 1.2f);
            // floodlight masts
            for (int i = 0; i < 5; i++)
            {
                Vector3 p = TokaidoRoute.Pos(termS - 70f + i * 38f, -112f);
                matte.Box(new Vector3(p.x, 7.5f, p.z),
                    new Vector3(0.4f, 15f, 0.4f), yaw, C(0.45f, 0.47f, 0.5f));
                emissive.Box(new Vector3(p.x, 15.3f, p.z),
                    new Vector3(2.6f, 0.7f, 0.7f), yaw, C(1f, 0.95f, 0.82f));
            }
        }
        // Ai River along the north side, Shinkansen Torikai depot south side
        for (float s = lo; s < hi; s += 20f)
        {
            Vector3 a = TokaidoRoute.Pos(s, -238f); a.y = 0.15f;
            Vector3 b = TokaidoRoute.Pos(s + 20f, -238f); b.y = 0.15f;
            water.Ribbon(a, b, 42f, 0f, C(0.15f, 0.37f, 0.52f));
            Vector3 bank = TokaidoRoute.Pos(s + 10f, -214f);
            matte.Box(new Vector3(bank.x, 0.7f, bank.z),
                new Vector3(9f, 1.4f, 20.4f), TokaidoRoute.YawAt(s, -214f),
                C(0.5f, 0.58f, 0.38f));
        }
        if (termS >= s0 && termS < s1)
        {
            float yaw = TokaidoRoute.YawAt(termS, -84f);
            // Shinkansen depot shed + a white/blue Shinkansen set
            Vector3 shed = TokaidoRoute.Pos(termS + 10f, -78f);
            matte.Box(new Vector3(shed.x, 5.4f, shed.z),
                new Vector3(26f, 10.8f, 170f), yaw, C(0.74f, 0.75f, 0.77f));
            matte.Roof(new Vector3(shed.x, 10.8f, shed.z), 27f, 172f, 3.2f,
                yaw, C(0.5f, 0.55f, 0.6f));
            for (int i = 0; i < 5; i++)
            {
                Vector3 c = TokaidoRoute.Pos(termS - 52f + i * 26f, -58f);
                matte.Box(new Vector3(c.x, 2.3f, c.z),
                    new Vector3(3.3f, 3.4f, 24.5f), yaw, C(0.94f, 0.95f, 0.97f));
                matte.Box(new Vector3(c.x, 1.35f, c.z),
                    new Vector3(3.36f, 0.55f, 24.5f), yaw, C(0.1f, 0.3f, 0.72f));
                glass.Box(new Vector3(c.x, 3.05f, c.z),
                    new Vector3(3.36f, 0.8f, 23f), yaw, C(0.22f, 0.34f, 0.46f));
            }
            Vector3 nose = TokaidoRoute.Pos(termS + 86f, -58f);
            matte.Box(new Vector3(nose.x, 1.9f, nose.z),
                new Vector3(2.6f, 2.2f, 13f), yaw, C(0.94f, 0.95f, 0.97f));
            matte.Box(new Vector3(nose.x, 1.2f, nose.z),
                new Vector3(2.66f, 0.5f, 13f), yaw, C(0.1f, 0.3f, 0.72f));
        }
    }

    private static Color ContainerColor(int i)
    {
        switch (i % 6)
        {
            case 0: return C(0.2f, 0.45f, 0.75f);
            case 1: return C(0.78f, 0.42f, 0.18f);
            case 2: return C(0.35f, 0.6f, 0.4f);
            case 3: return C(0.82f, 0.82f, 0.84f);
            case 4: return C(0.55f, 0.32f, 0.58f);
            default: return C(0.75f, 0.68f, 0.3f);
        }
    }

    private static void BuildForklift(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder emissive, Vector3 p, float yaw)
    {
        Vector3 body = new Vector3(p.x, 1.15f, p.z);
        matte.Box(body, new Vector3(1.5f, 1.1f, 2.6f), yaw,
            C(0.92f, 0.62f, 0.14f));
        Vector3 cab = Offset(p, yaw, 0f, 2.2f, -0.3f);
        matte.Box(cab, new Vector3(1.3f, 1.1f, 1.3f), yaw, C(0.25f, 0.26f, 0.28f));
        Vector3 mast = Offset(p, yaw, 0f, 2.1f, 1.45f);
        matte.Box(mast, new Vector3(1.3f, 3.4f, 0.22f), yaw, C(0.3f, 0.3f, 0.32f));
        Vector3 load = Offset(p, yaw, 0f, 1.5f, 2.6f);
        matte.Box(load, new Vector3(2.4f, 2.2f, 2.2f), yaw, C(0.2f, 0.45f, 0.75f));
        emissive.Box(Offset(p, yaw, 0f, 2.95f, -0.3f),
            new Vector3(0.4f, 0.3f, 0.4f), yaw, C(1f, 0.6f, 0.15f));
        for (int w = 0; w < 4; w++)
        {
            Vector3 wheel = Offset(p, yaw, w % 2 == 0 ? 0.72f : -0.72f,
                0.42f, w < 2 ? 0.9f : -0.9f);
            matte.Box(new Vector3(wheel.x, 0.42f, wheel.z),
                new Vector3(0.3f, 0.84f, 0.84f), yaw, C(0.1f, 0.1f, 0.11f));
        }
    }

    private void BuildSuitaFreight(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder shiny, TokaidoMeshBuilder emissive,
        float s0, float s1, ref TokaidoRoute.Rng rng)
    {
        float centreS = TokaidoRoute.SuitaFreightKm * 60f;
        // extra freight sidings north of the freight line
        for (int track = 0; track < 4; track++)
        {
            float lat = -26f - track * 5.6f;
            for (float s = Math.Max(s0, centreS - 260f);
                 s < Math.Min(s1, centreS + 260f); s += 10f)
            {
                Vector3 a = TokaidoRoute.Pos(s, lat);
                Vector3 b = TokaidoRoute.Pos(s + 10f, lat);
                matte.Ribbon(a, b, 4.2f, -0.2f, C(0.43f, 0.41f, 0.38f));
                for (int r = 0; r < 2; r++)
                {
                    float off = r == 0 ? -0.72f : 0.72f;
                    shiny.Ribbon(TokaidoRoute.Pos(s, lat + off),
                        TokaidoRoute.Pos(s + 10f, lat + off), 0.11f, 0.05f,
                        C(0.8f, 0.83f, 0.86f));
                }
            }
        }
        if (centreS < s0 || centreS >= s1) return;
        float yaw = TokaidoRoute.YawAt(centreS, -40f);
        // container stacks, warehouse, forklifts, parked wagons
        for (int i = 0; i < 16; i++)
        {
            float s = centreS - 150f + i * 20f;
            Vector3 c = TokaidoRoute.Pos(s, -56f);
            int stack = rng.Int(1, 4);
            for (int k = 0; k < stack; k++)
            {
                Color col = ContainerColor(rng.Int(0, 6));
                matte.Box(new Vector3(c.x, 2.2f + k * 2.5f, c.z),
                    new Vector3(2.5f, 2.45f, 6.1f), yaw, col);
            }
            if (i % 4 == 0)
                BuildForklift(matte, emissive,
                    TokaidoRoute.Pos(s + 7f, -50f), yaw + 90f);
        }
        Vector3 warehouse = TokaidoRoute.Pos(centreS + 40f, -72f);
        matte.Box(new Vector3(warehouse.x, 5f, warehouse.z),
            new Vector3(22f, 10f, 120f), yaw, C(0.7f, 0.71f, 0.73f));
        matte.Roof(new Vector3(warehouse.x, 10f, warehouse.z), 23f, 122f,
            3f, yaw, C(0.46f, 0.52f, 0.57f));
        emissive.Box(Offset(warehouse, yaw, 11.2f, 8.6f, 0f),
            new Vector3(0.24f, 1.1f, 40f), yaw, C(0.15f, 0.45f, 0.85f));
        for (int i = 0; i < 2; i++)
        {
            float lat = -31.6f - i * 11.2f;
            List<Transform> cars = BuildTrain(transform, 2, 7);
            PlaceCars(cars, centreS + 60f - i * 40f,
                delegate(float s) { return lat; }, 1);
        }
        for (int i = 0; i < 5; i++)
        {
            Vector3 p = TokaidoRoute.Pos(centreS - 120f + i * 60f, -48f);
            matte.Box(new Vector3(p.x, 7.5f, p.z),
                new Vector3(0.4f, 15f, 0.4f), yaw, C(0.45f, 0.47f, 0.5f));
            emissive.Box(new Vector3(p.x, 15.3f, p.z),
                new Vector3(2.6f, 0.7f, 0.7f), yaw, C(1f, 0.95f, 0.82f));
        }
    }

    // ------------------------------------------------------------------
    // Detailed interior for the player's second car: seats by type
    // (long / cross / reclining / sleeper), straps, racks, LCD, ads,
    // sliding doors. Returns door panel transforms for animation.
    // ------------------------------------------------------------------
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
        Color seatCol = spec.SeatStyle == 2 ? C(0.32f, 0.42f, 0.66f)
            : spec.SeatStyle == 3 ? C(0.55f, 0.42f, 0.34f)
            : C(0.24f, 0.44f, 0.62f);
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
                C(1f, 0.97f, 0.9f));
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
