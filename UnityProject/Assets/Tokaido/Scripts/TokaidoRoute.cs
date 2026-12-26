using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Tokaido Line (Kyoto - Kobe) driving game, Unity edition.
// Route data, path maths, procedural mesh building and shared materials.
//
// Geography / track-layout references (facts only; no map tiles or aerial
// imagery are copied or embedded):
//   - JR West official line / station information (station order, names)
//   - Google Maps (building placement, river / bridge / elevated-vs-ground
//     character of each section, depot and yard footprint)
//   - haisenryakuzu.net track diagrams, Tokaido Line Maibara-Kobe Ver.5.0
//     (inner / outer / freight line arrangement, crossovers, Miyara yard)
//   - OpenStreetMap contributors (road and river positions)
// Distances are compressed to 60 route-metres per real kilometre so the
// whole Kyoto-Kobe run is playable on a phone in a few minutes. Station
// order, relative spacing, curve direction and river order follow reality.
public static class TokaidoRoute
{
    public const string BuildId = "TOKAIDO-UNITY v1.0 20261226";
    public const float MetresPerKm = 60f;
    public const float ChunkLength = 120f;

    public sealed class Station
    {
        public string Name;
        public float Km;
        public float Elevation;
        public float CenterX;
        public int Urban;          // 0 rural .. 3 dense city centre
        public string Landmark;
        public float S { get { return Km * MetresPerKm; } }
    }

    // Kyoto -> Kobe. Km is the approximate operating distance from Kyoto.
    public static readonly Station[] Stations =
    {
        St("京都",     0.0f, 7f,   0f, 3, "京都駅ビル・京都タワー"),
        St("西大路",   2.5f, 6f,  -8f, 2, "京都貨物駅・梅小路"),
        St("桂川",     5.3f, 5f, -18f, 2, "桂川橋梁"),
        St("向日町",   6.4f, 4f, -24f, 1, "向日町運転区・竹林"),
        St("長岡京",  10.1f, 4f, -30f, 2, "長岡天満宮方面"),
        St("山崎",    13.0f, 3f, -22f, 1, "天王山・サントリー山崎蒸溜所"),
        St("島本",    15.9f, 3f, -12f, 1, "水無瀬川"),
        St("高槻",    21.6f, 6f,   0f, 3, "高槻駅前・芥川"),
        St("摂津富田",24.5f, 6f,   8f, 2, "安満遺跡公園"),
        St("JR総持寺",26.2f, 6f,  14f, 2, "総持寺"),
        St("茨木",    28.2f, 6f,  18f, 3, "茨木駅前・貨物線分岐"),
        St("千里丘",  31.4f, 6f,  16f, 2, "千里丘陵"),
        St("岸辺",    33.2f, 6f,  12f, 2, "吹田総合車両所"),
        St("吹田",    34.7f, 6f,   6f, 3, "吹田貨物ターミナル"),
        St("東淀川",  37.5f, 7f,  -6f, 3, "神崎川橋梁・宮原方面分岐"),
        St("新大阪",  39.0f, 9f, -22f, 3, "新幹線高架・新大阪駅"),
        St("大阪",    42.8f, 9f, -52f, 3, "梅田ビル群・淀川橋梁"),
        St("塚本",    45.0f, 7f, -38f, 2, "塚本信号場・北方貨物線合流"),
        St("尼崎",    49.9f, 7f, -18f, 3, "尼崎駅前・JR東西線分岐"),
        St("立花",    52.0f, 6f,  -8f, 2, "猪名川橋梁"),
        St("甲子園口",54.5f, 6f,   0f, 2, "甲子園球場方面"),
        St("西宮",    56.8f, 6f,   8f, 3, "西宮駅前・武庫川橋梁"),
        St("さくら夙川",58.6f,6f, 14f, 2, "夙川・桜並木"),
        St("芦屋",    60.6f, 6f,  20f, 3, "芦屋川・六甲山系"),
        St("甲南山手",62.8f, 6f,  24f, 2, "甲南大学方面"),
        St("摂津本山",64.8f, 6f,  26f, 2, "岡本・保久良山"),
        St("住吉",    66.7f, 6f,  24f, 2, "住吉川橋梁・六甲ライナー"),
        St("六甲道",  68.9f, 6f,  18f, 3, "六甲道駅前"),
        St("摩耶",    70.5f, 6f,  12f, 2, "摩耶山"),
        St("灘",      71.9f, 6f,   6f, 2, "都賀川"),
        St("三ノ宮",  73.4f, 7f,   0f, 3, "三宮ビル群・ポートタワー方面"),
        St("元町",    74.3f, 7f,  -6f, 3, "元町商店街・南京町"),
        St("神戸",    75.9f, 7f, -14f, 3, "神戸駅・ハーバーランド"),
    };

    private static Station St(string name, float km, float elev, float cx,
        int urban, string landmark)
    {
        return new Station
        {
            Name = name, Km = km, Elevation = elev, CenterX = cx,
            Urban = urban, Landmark = landmark
        };
    }

    public static float TotalLength
    {
        get { return Stations[Stations.Length - 1].S; }
    }

    // Rivers crossed, in order. Km from Kyoto, width in route metres.
    public static readonly float[] RiverKm =
        { 4.6f, 12.2f, 23.4f, 36.2f, 40.9f, 50.9f, 55.5f, 58.0f, 60.9f, 65.7f, 71.2f };
    public static readonly string[] RiverNames =
        { "桂川", "小畑川", "芥川", "神崎川", "淀川", "猪名川",
          "武庫川", "夙川", "芦屋川", "住吉川", "都賀川" };
    public static readonly float[] RiverWidths =
        { 46f, 14f, 16f, 40f, 58f, 34f, 44f, 16f, 14f, 16f, 12f };

    // Track lateral offsets. +X is the south (left, facing Kobe) side.
    // Order south->north: down outer, down inner, up inner, up outer,
    // then the freight pair on the north side (北方貨物線 character).
    public const float DownOuter = 6.9f;
    public const float DownInner = 2.3f;
    public const float UpInner = -2.3f;
    public const float UpOuter = -6.9f;
    public const float FreightDown = -13.2f;
    public const float FreightUp = -17.8f;
    public static readonly float[] AllTrackOffsets =
        { DownOuter, DownInner, UpInner, UpOuter, FreightDown, FreightUp };

    // Miyara depot / yard (網干総合車両所宮原支所・宮原操車場) sits north of
    // the line between Higashi-Yodogawa and Shin-Osaka.
    public const float YardCenterKm = 38.3f;
    public const float YardLateral = -58f;
    public static float YardS { get { return YardCenterKm * MetresPerKm; } }

    // Osaka Freight Terminal (Torikai, Settsu): terminus of the single-track
    // Tokaido freight branch, 8.7 km from Suita Freight Terminal. It lies
    // north-east of Senrioka, between the Ai River (north) and the
    // Shinkansen Torikai depot (south): 3 container platforms, 6 loading
    // tracks, 4 arrival/departure tracks, 2 sorting tracks, forklift
    // handling. In route coordinates the branch leaves the freight line
    // near Senrioka and curves north to the terminal.
    public const float TorikaiBranchKm = 30.8f;
    public const float TorikaiTerminalKm = 28.55f;
    public const float TorikaiLateral = -155.2f; // loading track 3
    public const float SuitaFreightKm = 34.15f;

    private static float Smooth(float t)
    {
        t = Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    public static float Clamp01(float v)
    {
        return v < 0f ? 0f : (v > 1f ? 1f : v);
    }

    public static float Clamp(float v, float lo, float hi)
    {
        return v < lo ? lo : (v > hi ? hi : v);
    }

    public static float Lerp(float a, float b, float t)
    {
        return a + (b - a) * Clamp01(t);
    }

    private static void Bracket(float s, out int i0, out int i1, out float t)
    {
        if (s <= Stations[0].S) { i0 = 0; i1 = 0; t = 0f; return; }
        int last = Stations.Length - 1;
        if (s >= Stations[last].S) { i0 = last; i1 = last; t = 0f; return; }
        int lo = 0, hi = last;
        while (hi - lo > 1)
        {
            int mid = (lo + hi) / 2;
            if (Stations[mid].S <= s) lo = mid; else hi = mid;
        }
        i0 = lo; i1 = hi;
        float span = Stations[i1].S - Stations[i0].S;
        t = span > 0.001f ? (s - Stations[i0].S) / span : 0f;
    }

    public static float CenterX(float s)
    {
        int i0, i1; float t;
        Bracket(s, out i0, out i1, out t);
        return Lerp(Stations[i0].CenterX, Stations[i1].CenterX, Smooth(t));
    }

    public static float Elevation(float s)
    {
        int i0, i1; float t;
        Bracket(s, out i0, out i1, out t);
        float y = Lerp(Stations[i0].Elevation, Stations[i1].Elevation, Smooth(t));
        // Bridge decks sit a little higher over the big rivers.
        for (int i = 0; i < RiverKm.Length; i++)
        {
            float d = Math.Abs(s - RiverKm[i] * MetresPerKm);
            float half = RiverWidths[i] * 0.5f + 26f;
            if (d < half)
                y += 1.6f * (1f - Smooth(d / half));
        }
        return y;
    }

    public static int UrbanAt(float s)
    {
        int i0, i1; float t;
        Bracket(s, out i0, out i1, out t);
        return t < 0.5f ? Stations[i0].Urban : Stations[i1].Urban;
    }

    // Extra northward swing of the freight line where it bypasses Osaka
    // (北方貨物線: Suita freight terminal - Miyara - Tsukamoto - Amagasaki).
    public static float FreightBypass(float s)
    {
        float a = 37.8f * MetresPerKm;
        float b = 45.6f * MetresPerKm;
        if (s <= a || s >= b) return 0f;
        float t = (s - a) / (b - a);
        return -58f * (float)Math.Sin(t * Math.PI);
    }

    // World position for a route distance and lateral offset.
    public static Vector3 Pos(float s, float lateral)
    {
        return new Vector3(CenterX(s) + lateral, Elevation(s), s);
    }

    public static float YawAt(float s, float lateral)
    {
        Vector3 a = Pos(s - 6f, lateral);
        Vector3 b = Pos(s + 6f, lateral);
        return (float)(Math.Atan2(b.x - a.x, b.z - a.z) * 180.0 / Math.PI);
    }

    public static int NearestStationIndex(float s)
    {
        int best = 0;
        float bestD = float.MaxValue;
        for (int i = 0; i < Stations.Length; i++)
        {
            float d = Math.Abs(Stations[i].S - s);
            if (d < bestD) { bestD = d; best = i; }
        }
        return best;
    }

    // Deterministic pseudo-random generator (stable scenery every run).
    public struct Rng
    {
        private uint state;
        public Rng(int seed)
        {
            state = (uint)(seed * 2654435761u + 2246822519u);
            if (state == 0) state = 1;
        }
        public float Next()
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (state & 0xFFFFFF) / 16777216f;
        }
        public float Range(float lo, float hi) { return lo + Next() * (hi - lo); }
        public int Int(int lo, int hiExclusive)
        {
            return lo + (int)(Next() * (hiExclusive - lo));
        }
        public bool Chance(float p) { return Next() < p; }
    }

    public static Color C(float r, float g, float b)
    {
        return new Color(r, g, b, 1f);
    }

    public static Color Shade(Color c, float f)
    {
        return new Color(
            Clamp01(c.r * f), Clamp01(c.g * f), Clamp01(c.b * f), c.a);
    }
}

/// <summary>
/// Accumulates coloured boxes / quads / beams into one mesh so a whole
/// scenery chunk is a handful of draw calls with real shadows.
/// </summary>
public sealed class TokaidoMeshBuilder
{
    private readonly List<Vector3> verts = new List<Vector3>();
    private readonly List<Vector3> normals = new List<Vector3>();
    private readonly List<Color> colors = new List<Color>();
    private readonly List<Vector2> uvs = new List<Vector2>();
    private readonly List<int> tris = new List<int>();

    public int VertexCount { get { return verts.Count; } }

    private static Vector3 Rot(Vector3 p, float yawDeg, float pitchDeg)
    {
        double pr = pitchDeg * Math.PI / 180.0;
        double yr = yawDeg * Math.PI / 180.0;
        float cp = (float)Math.Cos(pr), sp = (float)Math.Sin(pr);
        float cy = (float)Math.Cos(yr), sy = (float)Math.Sin(yr);
        float y1 = p.y * cp - p.z * sp;
        float z1 = p.y * sp + p.z * cp;
        float x2 = p.x * cy + z1 * sy;
        float z2 = -p.x * sy + z1 * cy;
        return new Vector3(x2, y1, z2);
    }

    private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col)
    {
        int baseIndex = verts.Count;
        Vector3 n = Cross(Sub(b, a), Sub(d, a));
        float len = (float)Math.Sqrt(n.x * n.x + n.y * n.y + n.z * n.z);
        if (len > 0.0001f) n = new Vector3(n.x / len, n.y / len, n.z / len);
        verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
        for (int i = 0; i < 4; i++)
        {
            normals.Add(n);
            colors.Add(col);
            uvs.Add(new Vector2(0f, 0f));
        }
        tris.Add(baseIndex); tris.Add(baseIndex + 1); tris.Add(baseIndex + 2);
        tris.Add(baseIndex); tris.Add(baseIndex + 2); tris.Add(baseIndex + 3);
    }

    public static Vector3 Sub(Vector3 a, Vector3 b)
    {
        return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z);
    }

    public static Vector3 Add(Vector3 a, Vector3 b)
    {
        return new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
    }

    public static Vector3 Cross(Vector3 a, Vector3 b)
    {
        return new Vector3(
            a.y * b.z - a.z * b.y,
            a.z * b.x - a.x * b.z,
            a.x * b.y - a.y * b.x);
    }

    // Axis-aligned box rotated by yaw (and optional pitch). Centre + full size.
    public void Box(Vector3 center, Vector3 size, float yawDeg, Color col)
    {
        Box(center, size, yawDeg, 0f, col, true);
    }

    public void Box(Vector3 center, Vector3 size, float yawDeg, float pitchDeg,
        Color col, bool shadeFaces)
    {
        float hx = size.x * 0.5f, hy = size.y * 0.5f, hz = size.z * 0.5f;
        Vector3[] p = new Vector3[8];
        int k = 0;
        for (int yi = 0; yi < 2; yi++)
            for (int zi = 0; zi < 2; zi++)
                for (int xi = 0; xi < 2; xi++)
                {
                    Vector3 local = new Vector3(
                        xi == 0 ? -hx : hx,
                        yi == 0 ? -hy : hy,
                        zi == 0 ? -hz : hz);
                    p[k++] = Add(center, Rot(local, yawDeg, pitchDeg));
                }
        // p index: yi*4 + zi*2 + xi
        Color top = shadeFaces ? TokaidoRoute.Shade(col, 1.12f) : col;
        Color side = shadeFaces ? TokaidoRoute.Shade(col, 0.92f) : col;
        Color end = shadeFaces ? TokaidoRoute.Shade(col, 0.82f) : col;
        Color dark = shadeFaces ? TokaidoRoute.Shade(col, 0.62f) : col;
        Quad(p[4], p[5], p[7], p[6], top);        // top (+Y)
        Quad(p[1], p[0], p[2], p[3], dark);       // bottom
        Quad(p[2], p[3], p[7], p[6], side);       // front (+Z)
        Quad(p[1], p[0], p[4], p[5], end);        // back (-Z)
        Quad(p[3], p[1], p[5], p[7], side);       // right (+X)
        Quad(p[0], p[2], p[6], p[4], end);        // left (-X)
    }

    // Flat ribbon strip between two route positions (ballast, rails, wires).
    public void Ribbon(Vector3 a, Vector3 b, float width, float yOff, Color col)
    {
        Vector3 dir = Sub(b, a);
        float len = (float)Math.Sqrt(dir.x * dir.x + dir.z * dir.z);
        if (len < 0.001f) return;
        Vector3 side = new Vector3(dir.z / len, 0f, -dir.x / len);
        float hw = width * 0.5f;
        Vector3 aL = new Vector3(a.x - side.x * hw, a.y + yOff, a.z - side.z * hw);
        Vector3 aR = new Vector3(a.x + side.x * hw, a.y + yOff, a.z + side.z * hw);
        Vector3 bL = new Vector3(b.x - side.x * hw, b.y + yOff, b.z - side.z * hw);
        Vector3 bR = new Vector3(b.x + side.x * hw, b.y + yOff, b.z + side.z * hw);
        Quad(aL, aR, bR, bL, col);
    }

    // Vertical wall strip (sound barrier, platform face, building facade).
    public void Wall(Vector3 a, Vector3 b, float y0, float y1, Color col)
    {
        Quad(
            new Vector3(a.x, a.y + y0, a.z),
            new Vector3(b.x, b.y + y0, b.z),
            new Vector3(b.x, b.y + y1, b.z),
            new Vector3(a.x, a.y + y1, a.z), col);
    }

    // Beam between two arbitrary points (catenary droppers, truss diagonals).
    public void Beam(Vector3 a, Vector3 b, float thickness, Color col)
    {
        Vector3 mid = new Vector3(
            (a.x + b.x) * 0.5f, (a.y + b.y) * 0.5f, (a.z + b.z) * 0.5f);
        Vector3 d = Sub(b, a);
        float horiz = (float)Math.Sqrt(d.x * d.x + d.z * d.z);
        float len = (float)Math.Sqrt(horiz * horiz + d.y * d.y);
        if (len < 0.001f) return;
        float yaw = (float)(Math.Atan2(d.x, d.z) * 180.0 / Math.PI);
        float pitch = (float)(-Math.Atan2(d.y, horiz) * 180.0 / Math.PI);
        Box(mid, new Vector3(thickness, thickness, len), yaw, pitch, col, false);
    }

    // Simple gabled roof prism sitting on a footprint.
    public void Roof(Vector3 center, float width, float depth, float height,
        float yawDeg, Color col)
    {
        float hx = width * 0.5f, hz = depth * 0.5f;
        Vector3[] local =
        {
            new Vector3(-hx, 0f, -hz), new Vector3(hx, 0f, -hz),
            new Vector3(hx, 0f, hz), new Vector3(-hx, 0f, hz),
            new Vector3(0f, height, -hz), new Vector3(0f, height, hz)
        };
        Vector3[] p = new Vector3[6];
        for (int i = 0; i < 6; i++)
            p[i] = Add(center, Rot(local[i], yawDeg, 0f));
        Quad(p[0], p[4], p[5], p[3], TokaidoRoute.Shade(col, 1.05f));
        Quad(p[4], p[1], p[2], p[5], TokaidoRoute.Shade(col, 0.88f));
        // gable ends as degenerate quads (triangles)
        Quad(p[1], p[0], p[4], p[4], TokaidoRoute.Shade(col, 0.8f));
        Quad(p[3], p[2], p[5], p[5], TokaidoRoute.Shade(col, 0.8f));
    }

    public Mesh Build(string name)
    {
        var mesh = new Mesh();
        mesh.name = name;
        mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(verts);
        mesh.SetNormals(normals);
        mesh.SetColors(colors);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0, true);
        mesh.RecalculateBounds();
        return mesh;
    }
}

/// <summary>Shared materials. Vertex colours carry the detail.</summary>
public static class TokaidoMaterials
{
    private static Material matte;
    private static Material shiny;
    private static Material emissive;
    private static Material glass;
    private static Material water;

    private static Material Make(float gloss, Color spec, Color emission,
        bool transparent)
    {
        Shader shader = Shader.Find(transparent
            ? "BVE/VertexColorStandardTransparent"
            : "BVE/VertexColorStandard");
        if (shader == null) shader = Shader.Find("Standard");
        var m = new Material(shader);
        m.color = Color.white;
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", gloss);
        if (m.HasProperty("_SpecColor")) m.SetColor("_SpecColor", spec);
        if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", emission);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", gloss * 0.6f);
        return m;
    }

    public static Material Matte
    {
        get
        {
            if (matte == null)
                matte = Make(0.18f, TokaidoRoute.C(0.22f, 0.22f, 0.22f),
                    TokaidoRoute.C(0f, 0f, 0f), false);
            return matte;
        }
    }

    public static Material Shiny
    {
        get
        {
            if (shiny == null)
                shiny = Make(0.92f, TokaidoRoute.C(0.85f, 0.87f, 0.9f),
                    TokaidoRoute.C(0f, 0f, 0f), false);
            return shiny;
        }
    }

    public static Material Emissive
    {
        get
        {
            if (emissive == null)
                emissive = Make(0.3f, TokaidoRoute.C(0.3f, 0.3f, 0.3f),
                    TokaidoRoute.C(0.55f, 0.5f, 0.42f), false);
            return emissive;
        }
    }

    public static Material Glass
    {
        get
        {
            if (glass == null)
                glass = Make(0.85f, TokaidoRoute.C(0.7f, 0.8f, 0.9f),
                    TokaidoRoute.C(0.04f, 0.06f, 0.08f), true);
            return glass;
        }
    }

    public static Material Water
    {
        get
        {
            if (water == null)
                water = Make(0.95f, TokaidoRoute.C(0.75f, 0.85f, 0.95f),
                    TokaidoRoute.C(0.01f, 0.03f, 0.05f), false);
            return water;
        }
    }

    public static Material SignalMaterial(Color color)
    {
        Shader shader = Shader.Find("BVE/VertexColorStandard");
        if (shader == null) shader = Shader.Find("Standard");
        var m = new Material(shader);
        m.color = color;
        if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", color);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.4f);
        return m;
    }

    // Night / sunset: windows and signals glow more.
    public static void SetEmissionScale(float scale)
    {
        if (emissive != null && emissive.HasProperty("_EmissionColor"))
            emissive.SetColor("_EmissionColor",
                TokaidoRoute.C(0.55f * scale, 0.5f * scale, 0.42f * scale));
    }

    public static GameObject MeshObject(string name, Transform parent,
        TokaidoMeshBuilder builder, Material material, bool castShadow)
    {
        if (builder == null || builder.VertexCount == 0) return null;
        var go = new GameObject(name);
        if (parent != null) go.transform.SetParent(parent, false);
        MeshFilter filter = go.AddComponent<MeshFilter>();
        filter.sharedMesh = builder.Build(name);
        MeshRenderer renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = castShadow
            ? ShadowCastingMode.On : ShadowCastingMode.Off;
        renderer.receiveShadows = true;
        return go;
    }
}
