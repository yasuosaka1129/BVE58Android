using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEngine;

// Real map data around the line (v1.6): land-use polygons (paddy
// fields, parks, parking, water), road / waterway / other-railway
// centrelines, crossings with the road or line above/below, the
// structure form of our own line (viaduct / embankment / cutting)
// and station platform shapes. Source: OpenStreetMap
// (© OpenStreetMap contributors, ODbL) via Overpass, baked offline
// into gzip+Base64 TextAssets Resources/Map/map_tokaido.txt and
// Resources/Map/map_loop.txt ("TKMP1" binary, 0.5 m quantised
// vertices in design metres relative to the Shin-Osaka origin,
// same projection as TokaidoRoute.Project). Structure-form
// judgement also used Geospatial Information Authority of Japan
// elevation data (出典：国土地理院（地理院タイル）).
public static class TokaidoMapData
{
    public const string SourceNote =
        "地図: © OpenStreetMap contributors (ODbL) / 出典：国土地理院";

    private sealed class LandUse
    {
        public int Cat; public int Flags; public float Arc;
        public float[] Xs; public float[] Zs; public float Cx; public float Cz;
    }
    private sealed class CentreLine
    {
        public int Kind; public int Cls; public int Layer; public int Flags;
        public float Width; public float Arc; public string Name;
        public float[] Xs; public float[] Zs;
    }
    private sealed class Crossing
    {
        public int Type; public int RelLayer; public int Flags; public int Cls;
        public float Arc; public float X; public float Z; public string Name;
    }
    private sealed class Section
    {
        public float Start; public float End; public int Form;
        public int Confidence; public float Height;
    }
    public sealed class PlatformInfo
    {
        public float Lateral; public float Length; public float Width;
        public float Arc;
    }

    private static readonly Dictionary<int, List<LandUse>> landBuckets =
        new Dictionary<int, List<LandUse>>();
    private static readonly Dictionary<int, List<CentreLine>> lineBuckets =
        new Dictionary<int, List<CentreLine>>();
    private static readonly Dictionary<int, List<Crossing>> crossBuckets =
        new Dictionary<int, List<Crossing>>();
    private static readonly List<Section> sections = new List<Section>();
    private static readonly Dictionary<int, List<PlatformInfo>> platforms =
        new Dictionary<int, List<PlatformInfo>>();
    private static TokaidoRoute.Line loadedLine;
    private static bool loaded;
    public static int LandUseCount { get; private set; }
    public static int CentreLineCount { get; private set; }
    public static int CrossingCount { get; private set; }
    public static bool HasData
    {
        get { EnsureLoaded(); return LandUseCount > 0; }
    }

    // Structure form at arc s: 0 ground, 1 viaduct/bridge,
    // 2 embankment, 3 cutting, 4 tunnel, -1 unknown.
    public static int FormAt(float s)
    {
        EnsureLoaded();
        for (int i = 0; i < sections.Count; i++)
            if (s >= sections[i].Start && s < sections[i].End)
                return sections[i].Form;
        return -1;
    }

    public static List<PlatformInfo> PlatformsFor(int stationIdx)
    {
        EnsureLoaded();
        List<PlatformInfo> list;
        return platforms.TryGetValue(stationIdx, out list) ? list : null;
    }

    private static Color C(float r, float g, float b)
    {
        return TokaidoRoute.C(r, g, b);
    }

    private static void EnsureLoaded()
    {
        if (loaded && loadedLine == TokaidoRoute.ActiveLine) return;
        loaded = true;
        loadedLine = TokaidoRoute.ActiveLine;
        landBuckets.Clear(); lineBuckets.Clear(); crossBuckets.Clear();
        sections.Clear(); platforms.Clear();
        LandUseCount = 0; CentreLineCount = 0; CrossingCount = 0;
        string resource = TokaidoRoute.IsLoop
            ? "Map/map_loop" : "Map/map_tokaido";
        TextAsset asset = Resources.Load<TextAsset>(resource);
        if (asset == null) return;
        try
        {
            string text = asset.text;
            int nl = text.IndexOf('\n');
            if (nl > 0 && text.Substring(0, nl).Contains("B64"))
                text = text.Substring(nl + 1);
            byte[] raw = Convert.FromBase64String(
                text.Replace("\n", "").Replace("\r", "").Replace(" ", ""));
            using (var ms = new MemoryStream(raw))
            using (var gz = new GZipStream(ms, CompressionMode.Decompress))
            using (var outMs = new MemoryStream())
            {
                gz.CopyTo(outMs);
                Parse(outMs.ToArray());
            }
        }
        catch (Exception)
        {
            landBuckets.Clear(); lineBuckets.Clear(); crossBuckets.Clear();
            sections.Clear(); platforms.Clear();
            LandUseCount = 0; CentreLineCount = 0; CrossingCount = 0;
        }
    }

    private static int ReadUVarint(byte[] d, ref int pos)
    {
        int result = 0; int shift = 0;
        while (pos < d.Length)
        {
            byte b = d[pos++];
            result |= (b & 0x7F) << shift;
            if ((b & 0x80) == 0) break;
            shift += 7;
        }
        return result;
    }

    private static int ReadZigzag(byte[] d, ref int pos)
    {
        int v = ReadUVarint(d, ref pos);
        return (v >> 1) ^ -(v & 1);
    }

    // Vertex chain: first vertex is a delta from the previous
    // record's first vertex in the same section (0.5 m units),
    // then vertex-to-vertex deltas.
    private static void ReadVertices(byte[] d, ref int pos, int count,
        ref int prevFirstX, ref int prevFirstZ,
        out float[] xs, out float[] zs)
    {
        xs = new float[count]; zs = new float[count];
        int qx = prevFirstX + ReadZigzag(d, ref pos);
        int qz = prevFirstZ + ReadZigzag(d, ref pos);
        prevFirstX = qx; prevFirstZ = qz;
        for (int i = 0; i < count; i++)
        {
            if (i > 0)
            {
                qx += ReadZigzag(d, ref pos);
                qz += ReadZigzag(d, ref pos);
            }
            xs[i] = qx * 0.5f;
            zs[i] = qz * 0.5f;
        }
    }

    private static string ReadName(byte[] d, ref int pos)
    {
        int len = d[pos++];
        string name = len > 0
            ? Encoding.UTF8.GetString(d, pos, len) : "";
        pos += len;
        return name;
    }

    private static void Add<T>(Dictionary<int, List<T>> buckets,
        float arc, T item)
    {
        int chunk = (int)(arc / TokaidoRoute.ChunkLength);
        List<T> list;
        if (!buckets.TryGetValue(chunk, out list))
        {
            list = new List<T>();
            buckets[chunk] = list;
        }
        list.Add(item);
    }

    private static void Parse(byte[] d)
    {
        if (d.Length < 8) return;
        if (Encoding.ASCII.GetString(d, 0, 5) != "TKMP1") return;
        int pos = 8;
        while (pos + 5 <= d.Length)
        {
            int sectionId = d[pos++];
            int count = BitConverter.ToInt32(d, pos); pos += 4;
            int prevX = 0, prevZ = 0;
            for (int i = 0; i < count && pos < d.Length; i++)
            {
                if (sectionId == 1)
                {
                    int cat = d[pos++]; int flags = d[pos++];
                    float arc = BitConverter.ToUInt32(d, pos); pos += 4;
                    int vc = BitConverter.ToUInt16(d, pos); pos += 2;
                    float[] xs, zs;
                    ReadVertices(d, ref pos, vc, ref prevX, ref prevZ,
                        out xs, out zs);
                    float cx = 0f, cz = 0f;
                    for (int v = 0; v < vc; v++) { cx += xs[v]; cz += zs[v]; }
                    if (vc > 0) { cx /= vc; cz /= vc; }
                    Add(landBuckets, arc, new LandUse
                    {
                        Cat = cat, Flags = flags, Arc = arc,
                        Xs = xs, Zs = zs, Cx = cx, Cz = cz
                    });
                    LandUseCount++;
                }
                else if (sectionId == 2)
                {
                    int kind = d[pos++]; int cls = d[pos++];
                    int layer = (sbyte)d[pos++]; int flags = d[pos++];
                    float width = d[pos++] * 0.5f;
                    float arc = BitConverter.ToUInt32(d, pos); pos += 4;
                    int vc = BitConverter.ToUInt16(d, pos); pos += 2;
                    string name = ReadName(d, ref pos);
                    float[] xs, zs;
                    ReadVertices(d, ref pos, vc, ref prevX, ref prevZ,
                        out xs, out zs);
                    Add(lineBuckets, arc, new CentreLine
                    {
                        Kind = kind, Cls = cls, Layer = layer,
                        Flags = flags, Width = width, Arc = arc,
                        Name = name, Xs = xs, Zs = zs
                    });
                    CentreLineCount++;
                }
                else if (sectionId == 3)
                {
                    int type = d[pos++];
                    int rel = (sbyte)d[pos++];
                    int flags = d[pos++]; int cls = d[pos++];
                    float arc = BitConverter.ToUInt32(d, pos); pos += 4;
                    float[] xs, zs;
                    ReadVertices(d, ref pos, 1, ref prevX, ref prevZ,
                        out xs, out zs);
                    string name = ReadName(d, ref pos);
                    Add(crossBuckets, arc, new Crossing
                    {
                        Type = type, RelLayer = rel, Flags = flags,
                        Cls = cls, Arc = arc, X = xs[0], Z = zs[0],
                        Name = name
                    });
                    CrossingCount++;
                }
                else if (sectionId == 4)
                {
                    float start = BitConverter.ToUInt32(d, pos); pos += 4;
                    float end = BitConverter.ToUInt32(d, pos); pos += 4;
                    int form = d[pos++]; int conf = d[pos++];
                    float height = BitConverter.ToInt16(d, pos) / 10f;
                    pos += 2;
                    sections.Add(new Section
                    {
                        Start = start, End = end, Form = form,
                        Confidence = conf, Height = height
                    });
                }
                else if (sectionId == 5)
                {
                    int stationIdx = d[pos++]; int flags = d[pos++];
                    float arc = BitConverter.ToUInt32(d, pos); pos += 4;
                    float lateral = BitConverter.ToInt16(d, pos) / 10f;
                    pos += 2;
                    float length = BitConverter.ToUInt16(d, pos); pos += 2;
                    float width = BitConverter.ToUInt16(d, pos) / 10f;
                    pos += 2;
                    int vc = BitConverter.ToUInt16(d, pos); pos += 2;
                    float[] xs, zs;
                    ReadVertices(d, ref pos, vc, ref prevX, ref prevZ,
                        out xs, out zs);
                    if (stationIdx != 255 && (flags & 2) != 0)
                    {
                        List<PlatformInfo> list;
                        if (!platforms.TryGetValue(stationIdx, out list))
                        {
                            list = new List<PlatformInfo>();
                            platforms[stationIdx] = list;
                        }
                        list.Add(new PlatformInfo
                        {
                            Lateral = lateral, Length = length,
                            Width = width, Arc = arc
                        });
                    }
                }
                else return;
            }
        }
    }

    // Lateral offset of a world point from the centreline at arc s
    // (positive = left / south side, matching TokaidoRoute.Pos).
    private static float LateralAt(float s, float x, float z)
    {
        Vector3 c = TokaidoRoute.Pos(s, 0f);
        double yaw = TokaidoRoute.YawAt(s, 0f) * Math.PI / 180.0;
        float dx = x - c.x, dz = z - c.z;
        // forward = (sin, cos); Pos lateral axis = (cos, -sin) is
        // the right-hand side in world XZ, and Pos(s, +lat) moves
        // along -(cos, -sin)... verified against Pos below by sign
        // convention of the building data fix (v1.6).
        return -(dx * (float)Math.Cos(yaw) - dz * (float)Math.Sin(yaw));
    }

    private static float GroundY(float arc, float x, float z)
    {
        float lat = LateralAt(arc, x, z);
        return TokaidoRoute.TerrainHeight(arc,
            TokaidoRoute.Clamp(lat, -900f, 900f));
    }

    // Known crossing corrections where OSM layer tags are missing
    // (arc metres, name fragment, corrected rel_layer).
    private static int CorrectedRel(Crossing cr)
    {
        if (!TokaidoRoute.IsLoop)
        {
            if (cr.Arc > 7000f && cr.Arc < 9000f &&
                cr.Name.Contains("阪急") && cr.Name.Contains("京都"))
                return 1; // Hankyu Kyoto line passes over at Muko-machi
        }
        return cr.RelLayer;
    }

    public static void BuildChunkMap(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder emissive, TokaidoMeshBuilder water,
        float s0, float s1)
    {
        EnsureLoaded();
        if (LandUseCount == 0) return;
        int chunk = (int)(s0 / TokaidoRoute.ChunkLength);
        BuildLandUse(matte, water, chunk);
        BuildCentreLines(matte, water, chunk);
        BuildCrossings(matte, emissive, chunk);
    }

    private static void BuildLandUse(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder water, int chunk)
    {
        List<LandUse> list;
        if (!landBuckets.TryGetValue(chunk, out list)) return;
        for (int i = 0; i < list.Count; i++)
        {
            LandUse lu = list[i];
            if (lu.Cat == 14) continue; // railway land: track bed owns it
            if (lu.Xs.Length > 400) continue; // perf guard, huge parcels
            float y = GroundY(lu.Arc, lu.Cx, lu.Cz);
            Color col; int tex = TokaidoMeshBuilder.TexGround;
            bool onWater = false;
            switch (lu.Cat)
            {
                case 1: // farmland; flags bit0 = paddy (rice)
                    if ((lu.Flags & 1) != 0)
                    {
                        col = C(0.42f, 0.62f, 0.5f); onWater = true;
                        tex = TokaidoMeshBuilder.TexWater;
                    }
                    else col = C(0.55f, 0.66f, 0.34f);
                    break;
                case 2: col = C(0.6f, 0.68f, 0.38f); break;
                case 3: col = C(0.36f, 0.58f, 0.32f); break;
                case 4: col = C(0.62f, 0.52f, 0.38f); break;
                case 5:
                    col = C(0.42f, 0.42f, 0.44f);
                    tex = TokaidoMeshBuilder.TexAsphalt; break;
                case 6: col = C(0.56f, 0.55f, 0.5f); break;
                case 7: col = C(0.52f, 0.52f, 0.5f); break;
                case 8: col = C(0.58f, 0.55f, 0.5f); break;
                case 9:
                    col = C(0.16f, 0.38f, 0.55f); onWater = true;
                    tex = TokaidoMeshBuilder.TexWater; break;
                case 11: col = C(0.28f, 0.46f, 0.28f); break;
                case 12: col = C(0.52f, 0.64f, 0.38f); break;
                case 13: col = C(0.5f, 0.56f, 0.46f); break;
                case 16: col = C(0.78f, 0.72f, 0.58f); break;
                case 17: col = C(0.44f, 0.58f, 0.42f); break;
                default: col = C(0.54f, 0.56f, 0.48f); break;
            }
            // stagger heights a touch so overlapping polygons do not
            // z-fight; water/paddy sit lowest
            float lift = onWater ? 0.06f : 0.1f + (lu.Cat % 5) * 0.015f;
            TokaidoMeshBuilder b = onWater ? water : matte;
            b.SetTexture(tex);
            // v1.8 altitude: each vertex sits on the DEM terrain
            var ys = new float[lu.Xs.Length];
            for (int v = 0; v < lu.Xs.Length; v++)
                ys[v] = GroundY(lu.Arc, lu.Xs[v], lu.Zs[v]) + lift;
            b.PolygonTerrain(lu.Xs, lu.Zs, ys, col);
            // paddy levees / field borders: outline the parcel
            if (lu.Cat == 1 || lu.Cat == 2)
            {
                matte.SetTexture(TokaidoMeshBuilder.TexGround);
                int n = lu.Xs.Length;
                for (int v = 0; v < n; v++)
                {
                    int w = (v + 1) % n;
                    matte.Ribbon(
                        new Vector3(lu.Xs[v], ys[v] + 0.05f, lu.Zs[v]),
                        new Vector3(lu.Xs[w], ys[w] + 0.05f, lu.Zs[w]),
                        0.7f, 0f, C(0.48f, 0.52f, 0.34f));
                }
            }
        }
    }

    private static void BuildCentreLines(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder water, int chunk)
    {
        List<CentreLine> list;
        if (!lineBuckets.TryGetValue(chunk, out list)) return;
        for (int i = 0; i < list.Count; i++)
        {
            CentreLine cl = list[i];
            bool tunnel = (cl.Flags & 2) != 0 || cl.Layer <= -1;
            if (tunnel) continue;
            if (cl.Kind == 2 && (cl.Flags & 16) != 0) continue; // own line
            bool bridge = (cl.Flags & 1) != 0 || cl.Layer >= 1;
            float width = TokaidoRoute.Clamp(cl.Width, 2.5f, 26f);
            for (int v = 0; v + 1 < cl.Xs.Length; v++)
            {
                float ax = cl.Xs[v], az = cl.Zs[v];
                float bx = cl.Xs[v + 1], bz = cl.Zs[v + 1];
                float segLen = (float)Math.Sqrt(
                    (bx - ax) * (bx - ax) + (bz - az) * (bz - az));
                if (segLen < 1f) continue;
                float ay = GroundY(cl.Arc, ax, az);
                float by = GroundY(cl.Arc, bx, bz);
                if (bridge)
                {
                    float deck = Math.Max(ay, by) + 6.5f;
                    ay = deck; by = deck;
                }
                Vector3 a = new Vector3(ax, ay, az);
                Vector3 b = new Vector3(bx, by, bz);
                if (cl.Kind == 0)
                {
                    matte.SetTexture(TokaidoMeshBuilder.TexAsphalt);
                    Color road = cl.Cls <= 1 ? C(0.36f, 0.36f, 0.38f)
                        : cl.Cls <= 4 ? C(0.4f, 0.4f, 0.42f)
                        : C(0.46f, 0.46f, 0.46f);
                    matte.Ribbon(a, b, width, 0.12f, road);
                    // centre line on through roads
                    if (cl.Cls <= 4 && width >= 6f)
                    {
                        matte.SetTexture(TokaidoMeshBuilder.TexPlain);
                        matte.Ribbon(a, b, 0.18f, 0.16f,
                            C(0.88f, 0.88f, 0.84f));
                    }
                    if (bridge && (v % 3 == 0))
                    {
                        matte.SetTexture(TokaidoMeshBuilder.TexConcrete);
                        float pierH = Math.Max(1f, ay - GroundY(cl.Arc, ax, az));
                        matte.Box(new Vector3(ax, ay - pierH * 0.5f, az),
                            new Vector3(1.4f, pierH, 1.4f), 0f,
                            C(0.56f, 0.56f, 0.55f));
                    }
                }
                else if (cl.Kind == 1)
                {
                    water.SetTexture(TokaidoMeshBuilder.TexWater);
                    water.Ribbon(a, b, width, -0.4f, C(0.16f, 0.38f, 0.55f));
                    matte.SetTexture(TokaidoMeshBuilder.TexConcrete);
                    matte.Ribbon(a, b, width + 1.6f, -0.55f,
                        C(0.58f, 0.58f, 0.55f));
                }
                else
                {
                    // other railway: ballast + rails, catenary posts
                    matte.SetTexture(TokaidoMeshBuilder.TexBallast);
                    matte.RibbonUv(a, b, 4.4f, 0.25f,
                        C(0.5f, 0.48f, 0.45f), 0f,
                        v * segLen / 0.65f, (v + 1) * segLen / 0.65f);
                    float dx = (bx - ax) / segLen, dz = (bz - az) / segLen;
                    for (int r = 0; r < 2; r++)
                    {
                        float off = r == 0 ? -0.72f : 0.72f;
                        matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
                        matte.Ribbon(
                            new Vector3(ax - dz * off, ay + 0.42f, az + dx * off),
                            new Vector3(bx - dz * off, by + 0.42f, bz + dx * off),
                            0.12f, 0f, C(0.75f, 0.78f, 0.8f));
                    }
                }
            }
        }
    }

    private static void BuildCrossings(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder emissive, int chunk)
    {
        List<Crossing> list;
        if (!crossBuckets.TryGetValue(chunk, out list)) return;
        bool loop = TokaidoRoute.IsLoop;
        float span = loop ? 26f : 58f;
        for (int i = 0; i < list.Count; i++)
        {
            Crossing cr = list[i];
            int rel = CorrectedRel(cr);
            float yaw = TokaidoRoute.YawAt(cr.Arc, 0f);
            Vector3 c = TokaidoRoute.Pos(cr.Arc, loop ? 0f : -5f);
            float elev = TokaidoRoute.Elevation(cr.Arc);
            if (cr.Type == 1)
            {
                // level crossing: deck plates, barriers, warning lights
                matte.SetTexture(TokaidoMeshBuilder.TexAsphalt);
                matte.Box(new Vector3(c.x, elev - 0.12f, c.z),
                    new Vector3(span, 0.24f, 7f), yaw, C(0.4f, 0.4f, 0.42f));
                // barrier livery varies by crossing (v1.7)
                int variant = (int)(cr.Arc / 137f) % 3;
                Color armCol = variant == 0 ? C(0.92f, 0.85f, 0.2f)
                    : variant == 1 ? C(0.9f, 0.9f, 0.88f)
                    : C(0.85f, 0.3f, 0.22f);
                Color boxCol = variant == 1 ? C(0.6f, 0.62f, 0.64f)
                    : C(0.85f, 0.8f, 0.2f);
                for (int side = 0; side < 2; side++)
                {
                    float lat = loop
                        ? (side == 0 ? 8f : -8f)
                        : (side == 0 ? 16f : -26f);
                    Vector3 p = TokaidoRoute.Pos(cr.Arc, lat);
                    matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
                    matte.Box(new Vector3(p.x, elev + 0.6f, p.z),
                        new Vector3(0.4f, 1.2f, 0.4f), yaw, boxCol);
                    Vector3 arm = TokaidoWorld.Offset(p, yaw,
                        side == 0 ? -3.4f : 3.4f, 1.05f, 3.2f);
                    matte.Box(arm, new Vector3(6.8f, 0.16f, 0.16f), yaw,
                        armCol);
                    // striped tip + crossbuck sign
                    Vector3 tip = TokaidoWorld.Offset(p, yaw,
                        side == 0 ? -6.4f : 6.4f, 1.05f, 3.2f);
                    matte.Box(tip, new Vector3(0.9f, 0.2f, 0.2f), yaw,
                        C(0.12f, 0.12f, 0.13f));
                    matte.SetTexture(TokaidoMeshBuilder.TexPlain);
                    Vector3 buck = TokaidoWorld.Offset(p, yaw, 0f, 3.85f,
                        0f);
                    matte.Box(buck, new Vector3(1.15f, 0.22f, 0.06f),
                        yaw + 32f, C(0.94f, 0.94f, 0.9f));
                    matte.Box(buck, new Vector3(1.15f, 0.22f, 0.06f),
                        yaw - 32f, C(0.94f, 0.94f, 0.9f));
                    matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
                    emissive.SetTexture(TokaidoMeshBuilder.TexPlain);
                    Vector3 lamp = TokaidoWorld.Offset(p, yaw, 0f, 3.1f, 0f);
                    matte.Box(new Vector3(p.x, elev + 1.9f, p.z),
                        new Vector3(0.16f, 2.6f, 0.16f), yaw,
                        C(0.4f, 0.42f, 0.44f));
                    emissive.Box(lamp, new Vector3(0.9f, 0.32f, 0.2f), yaw,
                        C(1f, 0.2f, 0.14f));
                }
            }
            else if ((cr.Type == 0 || cr.Type == 2) && rel >= 1)
            {
                // road / other line passes over: deck, parapets, piers
                // outside the vehicle gauge
                float deckY = elev + 7.4f;
                float deckW = cr.Type == 2 ? 9f
                    : (cr.Cls <= 2 ? 13f : 9f);
                matte.SetTexture(cr.Type == 2
                    ? TokaidoMeshBuilder.TexBallast
                    : TokaidoMeshBuilder.TexAsphalt);
                matte.Box(new Vector3(c.x, deckY, c.z),
                    new Vector3(span + 34f, 0.9f, deckW), yaw,
                    cr.Type == 2 ? C(0.5f, 0.48f, 0.45f)
                                 : C(0.44f, 0.44f, 0.46f));
                int parVariant = (int)(cr.Arc / 211f) % 3;
                matte.SetTexture(parVariant == 0
                    ? TokaidoMeshBuilder.TexConcrete
                    : parVariant == 1
                        ? TokaidoMeshBuilder.TexBrick
                        : TokaidoMeshBuilder.TexMetalPanel);
                Color parCol = parVariant == 0 ? C(0.62f, 0.63f, 0.62f)
                    : parVariant == 1 ? C(0.6f, 0.44f, 0.38f)
                    : C(0.46f, 0.54f, 0.52f);
                for (int side = 0; side < 2; side++)
                {
                    float off = (deckW * 0.5f - 0.25f) *
                        (side == 0 ? 1f : -1f);
                    Vector3 par = TokaidoWorld.Offset(c, yaw, 0f,
                        7.4f + 0.85f, off);
                    matte.Box(par, new Vector3(span + 34f, 0.85f, 0.45f),
                        yaw, parCol);
                    float lat = loop
                        ? (side == 0 ? 10f : -10f)
                        : (side == 0 ? 17f : -27f);
                    Vector3 pier = TokaidoRoute.GroundPos(cr.Arc, lat);
                    float pierH = Math.Max(1f, deckY - 0.45f - pier.y);
                    matte.Box(new Vector3(pier.x, pier.y + pierH * 0.5f,
                        pier.z), new Vector3(1.8f, pierH, deckW * 0.7f),
                        yaw, C(0.57f, 0.57f, 0.56f));
                }
            }
            else if (cr.Type == 0 && rel <= -1)
            {
                // road passes under: retaining walls either side,
                // concrete / stone / brick by location (v1.7)
                int wallVariant = (int)(cr.Arc / 173f) % 3;
                matte.SetTexture(wallVariant == 2
                    ? TokaidoMeshBuilder.TexBrick
                    : TokaidoMeshBuilder.TexConcrete);
                Color wallCol = wallVariant == 0
                    ? C(0.58f, 0.58f, 0.56f)
                    : wallVariant == 1 ? C(0.52f, 0.5f, 0.46f)
                    : C(0.58f, 0.42f, 0.36f);
                for (int side = 0; side < 2; side++)
                {
                    float lat = loop
                        ? (side == 0 ? 9f : -9f)
                        : (side == 0 ? 16f : -26f);
                    Vector3 p = TokaidoRoute.Pos(cr.Arc, lat);
                    matte.Box(new Vector3(p.x, elev - 2.2f, p.z),
                        new Vector3(0.7f, 4.6f, 11f), yaw, wallCol);
                    matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
                    matte.Box(new Vector3(p.x, elev + 0.65f, p.z),
                        new Vector3(0.12f, 1.1f, 11f), yaw,
                        C(0.5f, 0.56f, 0.54f));
                }
            }
        }
    }
}
