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
    // ---- v1.10 other railway lines (TKOT1) ----
    private sealed class OtherPiece
    {
        public string Name; public int Cls; public int Layer;
        public int Flags; public int Service; public int Elec;
        public int Gauge; public float H; public float Arc;
        public float[] Xs; public float[] Zs;
        public bool Hidden { get { return (Flags & 64) != 0; } }
    }
    private sealed class OtherPlatform
    {
        public string Ref; public int Layer; public int Flags;
        public float H; public float Arc; public float Length;
        public float Width; public float[] Xs; public float[] Zs;
    }
    private static readonly Dictionary<int, List<OtherPiece>>
        otherBuckets = new Dictionary<int, List<OtherPiece>>();
    private static readonly Dictionary<int, List<OtherPlatform>>
        otherPlatBuckets = new Dictionary<int, List<OtherPlatform>>();
    private static readonly Dictionary<long, List<Vector2>>
        otherGrid = new Dictionary<long, List<Vector2>>();
    public static int OtherRailCount { get; private set; }
    public static int OtherPieceCount { get; private set; }
    public static int OtherHiddenCount { get; private set; }
    public static int OtherPlatformCount { get; private set; }
    public static string OtherRailNames { get; private set; }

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

    // v1.10 structure form actually drawn at arc s:
    // 0 ground, 1 viaduct, 2 embankment, 3 cutting/掘割, 4 tunnel.
    // The OSM/DEM section judgement (FormAt) wins; railhead height
    // above terrain is only the fallback where no section data
    // exists, so an embankment section never gets viaduct piers and
    // a viaduct section is never buried in fill.
    public static int StructureFormAt(float s)
    {
        int form = FormAt(s);
        float structure = TokaidoRoute.StructureHeight(s);
        if (form == 4) return 4;
        // a railhead well below terrain is a cutting/掘割 whatever
        // the section tag says (Tennoji), and a near-zero embankment
        // reads as ground level
        if (structure < -1.5f) return 3;
        if (form == 2 && structure < 0.8f) return 0;
        if (form >= 0) return form;
        if (structure > 4.6f) return 1;
        if (structure < -1.5f) return 3;
        if (structure > 1.2f) return 2;
        return 0;
    }

    public static string StructureFormName(float s)
    {
        switch (StructureFormAt(s))
        {
            case 1: return "高架";
            case 2: return "築堤";
            case 3: return TokaidoRoute.StructureHeight(s) < -3f
                ? "掘割" : "切取";
            case 4: return "トンネル";
            default: return "地上";
        }
    }

    // Total section length per form (validation census, metres).
    public static float[] FormLengths()
    {
        EnsureLoaded();
        var totals = new float[5];
        for (int i = 0; i < sections.Count; i++)
        {
            int form = sections[i].Form;
            if (form >= 0 && form < totals.Length)
                totals[form] += Math.Max(0f,
                    sections[i].End - sections[i].Start);
        }
        return totals;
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
        otherBuckets.Clear(); otherPlatBuckets.Clear(); otherGrid.Clear();
        LandUseCount = 0; CentreLineCount = 0; CrossingCount = 0;
        OtherRailCount = 0; OtherPieceCount = 0;
        OtherHiddenCount = 0; OtherPlatformCount = 0;
        OtherRailNames = "";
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
        LoadOtherLines();
    }

    // Other lines within ~320 m of our centreline, with railhead
    // height above local ground estimated from OSM bridge / tunnel /
    // embankment / cutting / layer tags and anchored against our
    // line at crossings (offline). Fully underground pieces are
    // flagged hidden and not drawn.
    private static void LoadOtherLines()
    {
        string resource = TokaidoRoute.IsLoop
            ? "Map/other_loop" : "Map/other_tokaido";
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
            byte[] d;
            using (var ms = new MemoryStream(raw))
            using (var gz = new GZipStream(ms, CompressionMode.Decompress))
            using (var outMs = new MemoryStream())
            {
                gz.CopyTo(outMs);
                d = outMs.ToArray();
            }
            if (d.Length < 9 ||
                Encoding.ASCII.GetString(d, 0, 5) != "TKOT1") return;
            int pos = 9;
            var names = new List<string>();
            var visibleNames = new HashSet<string>();
            while (pos + 5 <= d.Length)
            {
                int sectionId = d[pos++];
                int count = BitConverter.ToInt32(d, pos); pos += 4;
                int prevX = 0, prevZ = 0;
                for (int i = 0; i < count && pos < d.Length; i++)
                {
                    if (sectionId == 1)
                    {
                        names.Add(ReadName(d, ref pos));
                    }
                    else if (sectionId == 2)
                    {
                        int nameIdx = BitConverter.ToUInt16(d, pos);
                        pos += 2;
                        int cls = d[pos++];
                        int layer = (sbyte)d[pos++];
                        int flags = d[pos++];
                        int service = d[pos++];
                        pos++; // usage
                        int elec = d[pos++];
                        int gauge = BitConverter.ToUInt16(d, pos);
                        pos += 2;
                        float h = BitConverter.ToInt16(d, pos) / 10f;
                        pos += 2;
                        pos++; // confidence
                        float arc = BitConverter.ToUInt32(d, pos);
                        pos += 4;
                        int vc = BitConverter.ToUInt16(d, pos); pos += 2;
                        float[] xs, zs;
                        ReadVertices(d, ref pos, vc, ref prevX,
                            ref prevZ, out xs, out zs);
                        string name = nameIdx < names.Count
                            ? names[nameIdx] : "";
                        var piece = new OtherPiece
                        {
                            Name = name, Cls = cls, Layer = layer,
                            Flags = flags, Service = service,
                            Elec = elec, Gauge = gauge, H = h,
                            Arc = arc, Xs = xs, Zs = zs
                        };
                        Add(otherBuckets, arc, piece);
                        OtherPieceCount++;
                        if (piece.Hidden) OtherHiddenCount++;
                        else if (name.Length > 0)
                            visibleNames.Add(name);
                        if (!piece.Hidden)
                            for (int v = 0; v < xs.Length; v++)
                            {
                                long key = GridKey(xs[v], zs[v]);
                                List<Vector2> cell;
                                if (!otherGrid.TryGetValue(key, out cell))
                                {
                                    cell = new List<Vector2>();
                                    otherGrid[key] = cell;
                                }
                                cell.Add(new Vector2(xs[v], zs[v]));
                            }
                    }
                    else if (sectionId == 3)
                    {
                        int nameIdx = BitConverter.ToUInt16(d, pos);
                        pos += 2;
                        int layer = (sbyte)d[pos++];
                        int flags = d[pos++];
                        float h = BitConverter.ToInt16(d, pos) / 10f;
                        pos += 2;
                        pos++; // confidence
                        float arc = BitConverter.ToUInt32(d, pos);
                        pos += 4;
                        pos += 2; // lateral
                        float length = BitConverter.ToUInt16(d, pos);
                        pos += 2;
                        float width = BitConverter.ToUInt16(d, pos) / 10f;
                        pos += 2;
                        int vc = BitConverter.ToUInt16(d, pos); pos += 2;
                        float[] xs, zs;
                        ReadVertices(d, ref pos, vc, ref prevX,
                            ref prevZ, out xs, out zs);
                        Add(otherPlatBuckets, arc, new OtherPlatform
                        {
                            Ref = nameIdx < names.Count
                                ? names[nameIdx] : "",
                            Layer = layer, Flags = flags, H = h,
                            Arc = arc, Length = length, Width = width,
                            Xs = xs, Zs = zs
                        });
                        OtherPlatformCount++;
                    }
                    else return;
                }
            }
            OtherRailCount = visibleNames.Count;
            var sorted = new List<string>(visibleNames);
            sorted.Sort();
            OtherRailNames = string.Join("、", sorted.ToArray());
        }
        catch (Exception)
        {
            otherBuckets.Clear(); otherPlatBuckets.Clear();
            otherGrid.Clear();
            OtherRailCount = 0; OtherPieceCount = 0;
        }
    }

    private static long GridKey(float x, float z)
    {
        long gx = (long)Math.Floor(x / 25f) + 100000;
        long gz = (long)Math.Floor(z / 25f) + 100000;
        return gx * 1000000 + gz;
    }

    // True when a building footprint centre sits on another line's
    // track (used to thin buildings off other railways too).
    public static bool NearOtherRail(float x, float z, float dist)
    {
        EnsureLoaded();
        for (int gx = -1; gx <= 1; gx++)
            for (int gz = -1; gz <= 1; gz++)
            {
                List<Vector2> cell;
                if (!otherGrid.TryGetValue(
                    GridKey(x + gx * 25f, z + gz * 25f), out cell))
                    continue;
                for (int i = 0; i < cell.Count; i++)
                {
                    float dx = cell[i].x - x, dz = cell[i].y - z;
                    if (dx * dx + dz * dz < dist * dist) return true;
                }
            }
        return false;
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
        BuildOtherLines(matte, emissive, chunk);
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
            // v1.10: other railways come from the TKOT1 data with
            // real heights; the flat centreline version is retired
            if (cl.Kind == 2 && OtherPieceCount > 0) continue;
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

    // Other railway lines with height differences (v1.10).
    // Structure form per piece from OSM flags + height:
    // viaduct = deck + parapets + piers, open underneath;
    // embankment = grassed trapezoid slopes, no piers;
    // cutting/掘割 = retaining walls; ground = formation only.
    // Ballast, rails (real gauge), catenary on electrified lines,
    // signals on main tracks, other-line platforms with canopies.
    private static void BuildOtherLines(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder emissive, int chunk)
    {
        List<OtherPiece> list;
        if (otherBuckets.TryGetValue(chunk, out list))
        {
            for (int i = 0; i < list.Count; i++)
                BuildOtherPiece(matte, emissive, list[i]);
        }
        List<OtherPlatform> plats;
        if (otherPlatBuckets.TryGetValue(chunk, out plats))
        {
            for (int i = 0; i < plats.Count; i++)
                BuildOtherPlatform(matte, plats[i]);
        }
    }

    private static void BuildOtherPiece(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder emissive, OtherPiece pc)
    {
        if (pc.Hidden || pc.Xs.Length < 2) return;
        bool bridge = (pc.Flags & 1) != 0;
        bool tunnel = (pc.Flags & 2) != 0;
        bool emb = (pc.Flags & 4) != 0;
        bool cut = (pc.Flags & 8) != 0;
        int form; // 0 ground 1 viaduct 2 embankment 3 cutting
        if (bridge || pc.H >= 4.6f) form = 1;
        else if (cut || tunnel || pc.H <= -1.2f) form = 3;
        else if (emb || pc.H >= 1.6f) form = 2;
        else form = 0;
        float gauge = pc.Gauge > 300 ? pc.Gauge / 1000f
            : (pc.Cls == 1 ? 1.435f : pc.Cls == 3 ? 1.435f : 1.067f);
        float bedW = pc.Cls == 4 ? 1.8f : pc.Cls == 3 ? 3.4f
            : pc.Cls == 1 ? 5.2f : 4.6f;
        bool wire = pc.Elec != 3 && pc.Cls != 4 && pc.Cls != 2;
        float distAcc = 0f;
        for (int v = 0; v + 1 < pc.Xs.Length; v++)
        {
            float ax = pc.Xs[v], az = pc.Zs[v];
            float bx = pc.Xs[v + 1], bz = pc.Zs[v + 1];
            float segLen = (float)Math.Sqrt(
                (bx - ax) * (bx - ax) + (bz - az) * (bz - az));
            if (segLen < 0.5f) continue;
            int sub = Math.Max(1, (int)Math.Ceiling(segLen / 14f));
            for (int k = 0; k < sub; k++)
            {
                float t0 = k / (float)sub, t1 = (k + 1) / (float)sub;
                float x0 = ax + (bx - ax) * t0, z0 = az + (bz - az) * t0;
                float x1 = ax + (bx - ax) * t1, z1 = az + (bz - az) * t1;
                float g0 = GroundY(pc.Arc, x0, z0);
                float g1 = GroundY(pc.Arc, x1, z1);
                float y0 = g0 + pc.H, y1 = g1 + pc.H;
                float dx = x1 - x0, dz = z1 - z0;
                float len = (float)Math.Sqrt(dx * dx + dz * dz);
                if (len < 0.3f) continue;
                float ux = dx / len, uz = dz / len;
                float px = -uz, pz = ux; // left perpendicular
                float yaw = (float)(Math.Atan2(dx, dz) * 180 / Math.PI);
                Vector3 a = new Vector3(x0, y0, z0);
                Vector3 b = new Vector3(x1, y1, z1);
                Vector3 mid = (a + b) * 0.5f;

                if (form == 1)
                {
                    // viaduct deck + parapets, piers to the ground
                    matte.SetTexture(TokaidoMeshBuilder.TexConcrete);
                    matte.Box(new Vector3(mid.x, mid.y - 1.0f, mid.z),
                        new Vector3(bedW, 1.3f, len + 0.3f), yaw,
                        C(0.6f, 0.6f, 0.59f));
                    for (int side = 0; side < 2; side++)
                    {
                        float off = (bedW * 0.5f - 0.2f) *
                            (side == 0 ? 1f : -1f);
                        matte.Box(new Vector3(mid.x + px * off,
                            mid.y + 0.55f, mid.z + pz * off),
                            new Vector3(0.4f, 1.7f, len + 0.3f), yaw,
                            C(0.66f, 0.67f, 0.65f));
                    }
                    if (pc.H > 2.5f &&
                        (int)(distAcc / 28f) !=
                        (int)((distAcc + len) / 28f))
                    {
                        float pierH = Math.Max(1f, y0 - 1.5f - g0);
                        matte.Box(new Vector3(x0, g0 + pierH * 0.5f, z0),
                            new Vector3(2f, pierH, 2f), yaw,
                            C(0.58f, 0.58f, 0.57f));
                    }
                }
                else if (form == 2)
                {
                    // embankment: grassed slopes both sides + ditch
                    float run = 2.2f + Math.Max(0f, pc.H) * 1.3f;
                    matte.SetTexture(TokaidoMeshBuilder.TexGround);
                    for (int side = 0; side < 2; side++)
                    {
                        float sgn = side == 0 ? 1f : -1f;
                        Vector3 i0 = new Vector3(
                            x0 + px * sgn * bedW * 0.5f, y0 - 0.42f,
                            z0 + pz * sgn * bedW * 0.5f);
                        Vector3 i1 = new Vector3(
                            x1 + px * sgn * bedW * 0.5f, y1 - 0.42f,
                            z1 + pz * sgn * bedW * 0.5f);
                        Vector3 o0 = new Vector3(
                            x0 + px * sgn * (bedW * 0.5f + run),
                            g0 - 0.6f,
                            z0 + pz * sgn * (bedW * 0.5f + run));
                        Vector3 o1 = new Vector3(
                            x1 + px * sgn * (bedW * 0.5f + run),
                            g1 - 0.6f,
                            z1 + pz * sgn * (bedW * 0.5f + run));
                        if (side == 0)
                            matte.QuadPublic(i0, o0, o1, i1,
                                C(0.4f, 0.53f, 0.33f));
                        else
                            matte.QuadPublic(o0, i0, i1, o1,
                                C(0.4f, 0.53f, 0.33f));
                    }
                    matte.Ribbon(a, b, bedW + 0.6f, -0.42f,
                        C(0.48f, 0.52f, 0.38f));
                }
                else if (form == 3)
                {
                    // cutting / 掘割: retaining walls to ground level
                    matte.SetTexture(TokaidoMeshBuilder.TexGround);
                    matte.Ribbon(a, b, bedW + 1f, -0.42f,
                        C(0.46f, 0.47f, 0.42f));
                    matte.SetTexture(TokaidoMeshBuilder.TexConcrete);
                    for (int side = 0; side < 2; side++)
                    {
                        float off = (bedW * 0.5f + 0.5f) *
                            (side == 0 ? 1f : -1f);
                        float wallTop = Math.Max(g0, g1) + 0.4f;
                        float wallBot = Math.Min(y0, y1) - 0.5f;
                        float wallH = Math.Max(0.8f, wallTop - wallBot);
                        matte.Box(new Vector3(mid.x + px * off,
                            wallBot + wallH * 0.5f, mid.z + pz * off),
                            new Vector3(0.7f, wallH, len + 0.3f), yaw,
                            C(0.56f, 0.55f, 0.52f));
                    }
                }
                else
                {
                    matte.SetTexture(TokaidoMeshBuilder.TexGround);
                    matte.Ribbon(a, b, bedW + 1.6f, -0.42f,
                        C(0.5f, 0.5f, 0.44f));
                }

                // ballast + rails (monorail: guideway beam only)
                if (pc.Cls != 4)
                {
                    matte.SetTexture(TokaidoMeshBuilder.TexBallast);
                    matte.RibbonUv(a, b, bedW - 0.8f, -0.18f,
                        C(0.52f, 0.5f, 0.47f), 0f,
                        distAcc / 0.65f, (distAcc + len) / 0.65f);
                    for (int r = 0; r < 2; r++)
                    {
                        float off = (r == 0 ? -0.5f : 0.5f) * gauge;
                        matte.SetTexture(
                            TokaidoMeshBuilder.TexMetalPanel);
                        matte.Ribbon(
                            new Vector3(x0 + px * off, y0, z0 + pz * off),
                            new Vector3(x1 + px * off, y1, z1 + pz * off),
                            0.09f, 0f, C(0.78f, 0.8f, 0.82f));
                    }
                }

                // catenary: contact + messenger wires, posts
                if (wire && pc.Cls != 3)
                {
                    matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
                    matte.Ribbon(new Vector3(x0, y0 + 5.2f, z0),
                        new Vector3(x1, y1 + 5.2f, z1), 0.05f, 0f,
                        C(0.25f, 0.26f, 0.28f));
                    matte.Ribbon(new Vector3(x0, y0 + 6.0f, z0),
                        new Vector3(x1, y1 + 6.0f, z1), 0.04f, 0f,
                        C(0.3f, 0.31f, 0.33f));
                    if ((int)(distAcc / 45f) !=
                        (int)((distAcc + len) / 45f))
                    {
                        float sgn = ((int)(distAcc / 45f) % 2 == 0)
                            ? 1f : -1f;
                        float off = sgn * (bedW * 0.5f + 0.7f);
                        float bx0 = x0 + px * off, bz0 = z0 + pz * off;
                        matte.Box(new Vector3(bx0, y0 + 3.1f, bz0),
                            new Vector3(0.28f, 6.6f, 0.28f), yaw,
                            C(0.45f, 0.47f, 0.49f));
                        matte.Beam(new Vector3(bx0, y0 + 6.2f, bz0),
                            new Vector3(x0, y0 + 5.9f, z0), 0.12f,
                            C(0.45f, 0.47f, 0.49f));
                    }
                }
                else if (wire && pc.Cls == 3)
                {
                    matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
                    matte.Ribbon(new Vector3(x0, y0 + 5.5f, z0),
                        new Vector3(x1, y1 + 5.5f, z1), 0.05f, 0f,
                        C(0.25f, 0.26f, 0.28f));
                }

                // signals on main tracks, roughly every 400 m
                if (pc.Service == 0 && pc.Cls != 3 && pc.Cls != 4 &&
                    (int)(distAcc / 400f) !=
                    (int)((distAcc + len) / 400f) && distAcc > 10f)
                {
                    float off = bedW * 0.5f + 1.1f;
                    float sx = x0 + px * off, sz = z0 + pz * off;
                    matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
                    matte.Box(new Vector3(sx, y0 + 1.9f, sz),
                        new Vector3(0.18f, 3.8f, 0.18f), yaw,
                        C(0.4f, 0.42f, 0.44f));
                    matte.Box(new Vector3(sx, y0 + 3.9f, sz),
                        new Vector3(0.42f, 1.1f, 0.24f), yaw,
                        C(0.16f, 0.17f, 0.18f));
                    emissive.SetTexture(TokaidoMeshBuilder.TexPlain);
                    emissive.Box(new Vector3(sx, y0 + 4.15f, sz),
                        new Vector3(0.2f, 0.2f, 0.28f), yaw,
                        C(0.2f, 1f, 0.35f));
                }
                distAcc += len;
            }
        }
        // tunnel portal faces where a shallow tunnel piece ends
        if (tunnel)
        {
            for (int e = 0; e < 2; e++)
            {
                int idx = e == 0 ? 0 : pc.Xs.Length - 1;
                float x = pc.Xs[idx], z = pc.Zs[idx];
                float g = GroundY(pc.Arc, x, z);
                float y = g + pc.H;
                int j = e == 0 ? 1 : pc.Xs.Length - 2;
                float yaw = (float)(Math.Atan2(pc.Xs[j] - x,
                    pc.Zs[j] - z) * 180 / Math.PI);
                matte.SetTexture(TokaidoMeshBuilder.TexConcrete);
                matte.Box(new Vector3(x, y + 3.4f, z),
                    new Vector3(bedW + 3.4f, 2.2f, 0.8f), yaw,
                    C(0.55f, 0.54f, 0.52f));
                for (int side = 0; side < 2; side++)
                {
                    float sgn = side == 0 ? 1f : -1f;
                    double yr = yaw * Math.PI / 180.0;
                    float ox = (float)Math.Cos(yr) * sgn *
                        (bedW * 0.5f + 1.2f);
                    float oz = -(float)Math.Sin(yr) * sgn *
                        (bedW * 0.5f + 1.2f);
                    matte.Box(new Vector3(x + ox, y + 1.4f, z + oz),
                        new Vector3(1.2f, 4.6f, 0.8f), yaw,
                        C(0.55f, 0.54f, 0.52f));
                }
            }
        }
    }

    private static void BuildOtherPlatform(TokaidoMeshBuilder matte,
        OtherPlatform pf)
    {
        if ((pf.Flags & 4) != 0) return; // underground
        if ((pf.Flags & 2) != 0) return; // shared: own station draws it
        int n = pf.Xs.Length;
        if (n < 3) return;
        var ys = new float[n];
        float cx = 0f, cz = 0f;
        for (int i = 0; i < n; i++)
        {
            ys[i] = GroundY(pf.Arc, pf.Xs[i], pf.Zs[i]) + pf.H + 1.1f;
            cx += pf.Xs[i]; cz += pf.Zs[i];
        }
        cx /= n; cz /= n;
        matte.SetTexture(TokaidoMeshBuilder.TexPlatform);
        matte.PolygonTerrain(pf.Xs, pf.Zs, ys, C(0.72f, 0.71f, 0.68f));
        // skirt down to the track formation
        matte.SetTexture(TokaidoMeshBuilder.TexConcrete);
        bool closed = (pf.Flags & 1) != 0;
        int edges = closed ? n : n - 1;
        for (int i = 0; i < edges; i++)
        {
            int j = (i + 1) % n;
            float baseY = Math.Min(ys[i], ys[j]) - 1.3f;
            matte.QuadPublic(
                new Vector3(pf.Xs[i], ys[i], pf.Zs[i]),
                new Vector3(pf.Xs[j], ys[j], pf.Zs[j]),
                new Vector3(pf.Xs[j], baseY, pf.Zs[j]),
                new Vector3(pf.Xs[i], baseY, pf.Zs[i]),
                C(0.6f, 0.59f, 0.57f));
        }
        // canopy along the platform's long axis
        if (pf.Length > 60f && pf.Width > 2f)
        {
            float ax = pf.Xs[0], az = pf.Zs[0];
            float bx = pf.Xs[n - 1], bz = pf.Zs[n - 1];
            float dx = bx - ax, dz = bz - az;
            float len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (len > 30f)
            {
                float ux = dx / len, uz = dz / len;
                float yaw = (float)(Math.Atan2(dx, dz) * 180 / Math.PI);
                float topY = GroundY(pf.Arc, cx, cz) + pf.H + 1.1f;
                float canW = Math.Min(pf.Width, 6.5f);
                float canLen = Math.Min(len, pf.Length) * 0.55f;
                matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
                matte.Box(new Vector3(cx, topY + 3.1f, cz),
                    new Vector3(canW, 0.18f, canLen), yaw,
                    C(0.62f, 0.66f, 0.68f));
                matte.SetTexture(TokaidoMeshBuilder.TexConcrete);
                for (float d = -canLen * 0.45f; d <= canLen * 0.45f;
                     d += 18f)
                {
                    matte.Box(new Vector3(cx + ux * d, topY + 1.55f,
                        cz + uz * d), new Vector3(0.35f, 3.1f, 0.35f),
                        yaw, C(0.58f, 0.58f, 0.57f));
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
            else if ((cr.Type == 0 || cr.Type == 2) && rel >= 1 &&
                !(cr.Type == 2 && OtherPieceCount > 0))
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
