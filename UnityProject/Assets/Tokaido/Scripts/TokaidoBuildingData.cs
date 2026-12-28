using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEngine;

// Real building footprints from OpenStreetMap (© OpenStreetMap
// contributors, ODbL), baked offline into gzip+Base64 TextAssets:
//   Resources/Buildings/tokaido.txt, Resources/Buildings/loop.txt
// Binary format "OLB1" (little endian):
//   header: 4s magic, u32 count, u32 quant_step_mm (=250)
//   per building (sorted by arc metres along the line):
//     u32 arc_m, u16 height_dm, u8 category, u8 flags,
//     u8 vcount, u8 name_len, name bytes (UTF-8),
//     i32 x0_q, i32 z0_q (first vertex, 0.25 m units, design metres
//     relative to the Shin-Osaka projection origin),
//     (vcount-1) x (i16 dx_q, i16 dz_q) deltas in 0.25 m units.
// Categories: 0 other, 1 residential, 2 office, 3 commercial,
// 4 industrial, 5 school, 6 hospital, 7 religious.
public static class TokaidoBuildingData
{
    private class Building
    {
        public float Arc;
        public float Height;
        public int HeightSource; // 0 height tag, 1 levels, 2 estimated
        public int Category;
        public float[] Xs;
        public float[] Zs;
        public float Cx;
        public float Cz;
    }

    private static readonly Dictionary<int, List<Building>> Buckets =
        new Dictionary<int, List<Building>>();
    private static TokaidoRoute.Line loadedLine;
    private static bool loaded;
    public static int BuildingCount { get; private set; }
    public static string SourceNote =
        "建物: © OpenStreetMap contributors (ODbL)";

    public static bool HasData
    {
        get { EnsureLoaded(); return BuildingCount > 0; }
    }

    private static void EnsureLoaded()
    {
        if (loaded && loadedLine == TokaidoRoute.ActiveLine) return;
        loaded = true;
        loadedLine = TokaidoRoute.ActiveLine;
        Buckets.Clear();
        BuildingCount = 0;
        string resource = TokaidoRoute.IsLoop
            ? "Buildings/loop" : "Buildings/tokaido";
        TextAsset asset = Resources.Load<TextAsset>(resource);
        if (asset == null) return;
        try
        {
            string text = asset.text;
            int nl = text.IndexOf('\n');
            if (nl > 0 && text.Substring(0, nl).Contains("B64"))
                text = text.Substring(nl + 1);
            byte[] raw = Convert.FromBase64String(
                text.Replace("\n", "").Replace("\r", "")
                    .Replace(" ", ""));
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
            Buckets.Clear();
            BuildingCount = 0;
        }
    }

    private static void Parse(byte[] data)
    {
        if (data.Length < 12) return;
        string magic = Encoding.ASCII.GetString(data, 0, 4);
        if (magic == "TKBD") { ParseTkbd(data); return; }
        if (magic != "OLB1") return;
        int count = BitConverter.ToInt32(data, 4);
        int pos = 12;
        float total = TokaidoRoute.TotalLength;
        for (int i = 0; i < count && pos < data.Length; i++)
        {
            float arc = BitConverter.ToUInt32(data, pos); pos += 4;
            float height = BitConverter.ToUInt16(data, pos) / 10f; pos += 2;
            int category = data[pos++];
            int flags = data[pos++]; // 1 height, 2 levels, 4 default
            int vcount = data[pos++];
            int nameLen = data[pos++];
            pos += nameLen;
            if (vcount < 3 || pos + 8 + (vcount - 1) * 4 > data.Length)
                break;
            var xs = new float[vcount];
            var zs = new float[vcount];
            int qx = BitConverter.ToInt32(data, pos); pos += 4;
            int qz = BitConverter.ToInt32(data, pos); pos += 4;
            xs[0] = qx * 0.25f;
            zs[0] = qz * 0.25f;
            float cx = xs[0], cz = zs[0];
            for (int v = 1; v < vcount; v++)
            {
                qx += BitConverter.ToInt16(data, pos); pos += 2;
                qz += BitConverter.ToInt16(data, pos); pos += 2;
                xs[v] = qx * 0.25f;
                zs[v] = qz * 0.25f;
                cx += xs[v];
                cz += zs[v];
            }
            var b = new Building
            {
                Arc = TokaidoRoute.IsLoop
                    ? TokaidoRoute.WrapS(arc)
                    : TokaidoRoute.Clamp(arc, 0f, total),
                Height = TokaidoRoute.Clamp(height, 2.5f, 320f),
                HeightSource = flags == 1 ? 0 : flags == 2 ? 1 : 2,
                Category = category,
                Xs = xs,
                Zs = zs,
                Cx = cx / vcount,
                Cz = cz / vcount
            };
            int chunk = (int)(b.Arc / TokaidoRoute.ChunkLength);
            List<Building> list;
            if (!Buckets.TryGetValue(chunk, out list))
            {
                list = new List<Building>();
                Buckets[chunk] = list;
            }
            list.Add(b);
            BuildingCount++;
        }
    }


    // Tokaido format "TKBD1": u32 count, u32 namedCount, then per
    // building u8 vcount, u16 height_dm, u8 type code, u8 height
    // source, zigzag-varint lat/lon deltas in microdegrees (first
    // vertex delta from 34.9, 135.1; then vertex-to-vertex).
    private static int ReadUVarint(byte[] d, ref int pos)
    {
        int result = 0;
        int shift = 0;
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

    private static readonly int[] TkbdCategory =
        { 0, 1, 1, 2, 3, 4, 4, 5, 3, 3, 7, 2, 0 };

    private static void ParseTkbd(byte[] data)
    {
        int count = BitConverter.ToInt32(data, 5);
        int pos = 13;
        int prevLat = 34900000;
        int prevLon = 135100000;
        // Coarse centreline grid for nearest-arc lookup.
        var grid = new Dictionary<long, List<float>>();
        float total = TokaidoRoute.TotalLength;
        for (float s = 0f; s <= total; s += 150f)
        {
            Vector3 c = TokaidoRoute.Pos(s, 0f);
            long key = GridKey(c.x, c.z);
            List<float> cell;
            if (!grid.TryGetValue(key, out cell))
            {
                cell = new List<float>();
                grid[key] = cell;
            }
            cell.Add(s);
        }
        for (int i = 0; i < count && pos < data.Length; i++)
        {
            int vcount = data[pos++];
            float height = BitConverter.ToUInt16(data, pos) / 10f;
            pos += 2;
            int code = data[pos++];
            int hsrc = data[pos++]; // 0 tag, 1 levels, 2 est, 3 part
            if (vcount < 3) break;
            var xs = new float[vcount];
            var zs = new float[vcount];
            int la = prevLat + ReadZigzag(data, ref pos);
            int lo = prevLon + ReadZigzag(data, ref pos);
            prevLat = la;
            prevLon = lo;
            float cx = 0f, cz = 0f;
            for (int v = 0; v < vcount; v++)
            {
                if (v > 0)
                {
                    la += ReadZigzag(data, ref pos);
                    lo += ReadZigzag(data, ref pos);
                }
                float px, pz;
                TokaidoRoute.Project(la / 1000000.0, lo / 1000000.0,
                    out px, out pz);
                xs[v] = px;
                zs[v] = pz;
                cx += px;
                cz += pz;
            }
            cx /= vcount;
            cz /= vcount;
            float arc = NearestArc(grid, cx, cz);
            var b = new Building
            {
                Arc = arc,
                Height = TokaidoRoute.Clamp(height, 2.5f, 320f),
                HeightSource = hsrc == 1 ? 1 : hsrc == 2 ? 2 : 0,
                Category = code < TkbdCategory.Length
                    ? TkbdCategory[code] : 0,
                Xs = xs,
                Zs = zs,
                Cx = cx,
                Cz = cz
            };
            int chunk = (int)(arc / TokaidoRoute.ChunkLength);
            List<Building> list;
            if (!Buckets.TryGetValue(chunk, out list))
            {
                list = new List<Building>();
                Buckets[chunk] = list;
            }
            list.Add(b);
            BuildingCount++;
        }
    }

    private static long GridKey(float x, float z)
    {
        long gx = (long)Math.Floor(x / 500f) + 512;
        long gz = (long)Math.Floor(z / 500f) + 512;
        return gx * 4096 + gz;
    }

    private static float NearestArc(Dictionary<long, List<float>> grid,
        float x, float z)
    {
        float best = 0f;
        float bestD = float.MaxValue;
        long gx = (long)Math.Floor(x / 500f) + 512;
        long gz = (long)Math.Floor(z / 500f) + 512;
        for (long ix = gx - 1; ix <= gx + 1; ix++)
        for (long iz = gz - 1; iz <= gz + 1; iz++)
        {
            List<float> cell;
            if (!grid.TryGetValue(ix * 4096 + iz, out cell)) continue;
            for (int i = 0; i < cell.Count; i++)
            {
                Vector3 c = TokaidoRoute.Pos(cell[i], 0f);
                float dx = c.x - x;
                float dz = c.z - z;
                float d = dx * dx + dz * dz;
                if (d < bestD) { bestD = d; best = cell[i]; }
            }
        }
        // Refine around the coarse hit.
        for (float s = best - 150f; s <= best + 150f; s += 15f)
        {
            if (s < 0f || s > TokaidoRoute.TotalLength) continue;
            Vector3 c = TokaidoRoute.Pos(s, 0f);
            float dx = c.x - x;
            float dz = c.z - z;
            float d = dx * dx + dz * dz;
            if (d < bestD) { bestD = d; best = s; }
        }
        return best;
    }

    // v1.9: estimated heights (no height / levels tag in OSM) were
    // baked from footprint area alone, which invented 28-45 m
    // blocks in suburbs. Cap estimates by use, footprint and how
    // urban the nearest station area is; measured heights and
    // levels-derived heights are left untouched.
    private static float CorrectedHeight(Building b)
    {
        if (b.HeightSource != 2) return b.Height;
        float area = FootprintArea(b);
        float cap;
        switch (b.Category)
        {
            case 1: cap = area > 1000f ? 18f : 15f; break;
            case 2: case 3: cap = area > 3000f ? 30f : 24f; break;
            case 4: cap = 12f; break;
            case 5: cap = 12f; break;
            case 6: cap = 18f; break;
            case 7: cap = 12f; break;
            default:
                cap = area < 250f ? 9f : area < 800f ? 12f
                    : area < 2500f ? 16f : 20f;
                break;
        }
        int urban = TokaidoRoute.UrbanAt(b.Arc);
        if (urban <= 0) cap = Math.Min(cap, 12f);
        else if (urban == 1) cap = Math.Min(cap, 16f);
        return Math.Min(b.Height, cap);
    }

    // Height distribution over the whole loaded line, for the
    // validation census (v1.9 tall-building audit).
    public static void HeightCensus(out int total, out int over30,
        out int over50, out int estimatedOver30, out float mean)
    {
        EnsureLoaded();
        total = 0; over30 = 0; over50 = 0; estimatedOver30 = 0;
        double sum = 0;
        foreach (List<Building> list in Buckets.Values)
            for (int i = 0; i < list.Count; i++)
            {
                Building b = list[i];
                float h = CorrectedHeight(b);
                total++;
                sum += h;
                if (h > 30f) over30++;
                if (h > 50f) over50++;
                if (h > 30f && b.HeightSource == 2)
                    estimatedOver30++;
            }
        mean = total > 0 ? (float)(sum / total) : 0f;
    }

    // Signed lateral offset of a point from the centreline at arc s
    // (positive = left of the direction of increasing s).
    private static float LateralAt(float s, float x, float z)
    {
        Vector3 c = TokaidoRoute.Pos(s, 0f);
        float yaw = TokaidoRoute.YawAt(s, 0f) * (float)(Math.PI / 180.0);
        float dx = x - c.x;
        float dz = z - c.z;
        // forward = (sin yaw, cos yaw); left = (-cos yaw, sin yaw)
        // (v1.6: sign was inverted, swapping north/south clearance)
        return -(dx * (float)Math.Cos(yaw) - dz * (float)Math.Sin(yaw));
    }

    // Pack-building statistics for the HUD diagnostic. v1.8: every
    // emitted building wears a structure-pack image, so PackCount
    // (near pack models) + PrismCount (pack-image prisms) must equal
    // TotalCount; the HUD shows that ratio in one screenshot.
    public sealed class PackStats
    {
        public int PackCount;
        public int PackTriangles;
        public int PrismCount;
        public int FallbackCount;
        public int TotalCount;
        public int OverlapBefore;
        public int OverlapAfter;
        public int SkippedOverlap;
        public int SkippedZone;
        public float GroundErrorMax;
        public int TallCount;   // emitted buildings over 30 m
        public float MaxHeight;
    }

    // All pack building names the chooser can emit (validation
    // asserts each one carries a real facade image, v1.8).
    public static string[] PackCandidateNames()
    {
        var names = new List<string>();
        Cand[][] pools =
        {
            HousePool, ApartmentLowPool, OfficeLowPool, OfficeMidPool,
            WidePool, TowerPool, MansionSmallPool, MansionWidePool,
            WarehousePool, GaragePool, GasStationPool
        };
        for (int i = 0; i < pools.Length; i++)
            for (int j = 0; j < pools[i].Length; j++)
                if (!names.Contains(pools[i][j].Name))
                    names.Add(pools[i][j].Name);
        return names.ToArray();
    }

    private struct Cand
    {
        public string Name;
        public float W, D, H;
        public Cand(string name, float w, float d, float h)
        {
            Name = name; W = w; D = d; H = h;
        }
    }

    // Structure-pack building candidates by size class. Existing
    // structures.txt objects plus the 36 converted in structures2.txt;
    // every variant is in a pool so hash selection uses them all.
    private static readonly Cand[] HousePool =
    {
        new Cand("house-10x10-h9-c01", 10f, 10f, 9.5f),
        new Cand("house-10x10-h9-c02", 10f, 10f, 9.5f),
        new Cand("house-10x10-h9-c03", 10f, 10f, 9.5f),
        new Cand("house-10x10-h9-c04", 10f, 10f, 9.5f),
        new Cand("house-10x10-h9-c06", 10f, 10f, 9.5f),
        new Cand("house-10x10-h9-c07", 10f, 10f, 9.5f),
        new Cand("house-10x10-h9-c08", 10f, 10f, 9.5f),
        new Cand("house-10x10-h9-c09", 10f, 10f, 9.5f),
        new Cand("house-10x10-h9-c10", 10f, 10f, 9.5f),
        new Cand("house-10x10-h9-c11", 10f, 10f, 9.5f),
        new Cand("house-10x10-h9-c12", 10f, 10f, 9.5f),
        new Cand("house-10x10-h9-c13", 10f, 10f, 9.5f),
        new Cand("house-10x10-h9-c14", 10f, 10f, 9.5f)
    };
    private static readonly Cand[] ApartmentLowPool =
    {
        new Cand("apartment-low-21x10-h7-c02", 21f, 10.5f, 7.45f),
        new Cand("apartment-low-21x10-h7-c03", 21f, 10.5f, 7.45f)
    };
    private static readonly Cand[] OfficeLowPool =
    {
        new Cand("office-10x10-h11-c02", 10f, 10f, 10.75f),
        new Cand("office-10x10-h11-c03", 10f, 10f, 10.75f),
        new Cand("office-10x10-h11-c05", 10f, 10f, 11.3f),
        new Cand("office-10x10-h11-c06", 10f, 10f, 11.3f),
        new Cand("office-10x10-h11-c07", 10f, 10f, 11.3f),
        new Cand("office-10x10-h11-c08", 10f, 10f, 11.3f)
    };
    private static readonly Cand[] OfficeMidPool =
    {
        new Cand("office-10x10-h16-c01", 10f, 10f, 16f),
        new Cand("office-10x10-h20-c101", 10f, 10f, 20.5f),
        new Cand("office-10x10-h20-c102", 10f, 10f, 20.5f),
        new Cand("office-10x10-h20-c103", 10f, 10f, 20.5f)
    };
    private static readonly Cand[] WidePool =
    {
        new Cand("building-wide-40x20-h14", 40f, 20f, 14f),
        new Cand("building-wide-49x14-h21", 49f, 14f, 21f)
    };
    private static readonly Cand[] TowerPool =
    {
        new Cand("building-tower-40x20-h32", 40f, 20f, 32f),
        new Cand("mansion-40x40-h62-c02", 40f, 39.7f, 62.4f)
    };
    private static readonly Cand[] MansionSmallPool =
    {
        new Cand("mansion-18x20-h40-c04", 17.75f, 19.8f, 40.6f),
        new Cand("mansion-18x20-h40-c05", 17.75f, 19.8f, 40.6f),
        new Cand("mansion-18x20-h40-c06", 17.75f, 19.8f, 40.6f)
    };
    private static readonly Cand[] MansionWidePool =
    {
        new Cand("mansion-50x15-h45-c08", 50f, 15f, 45.4f),
        new Cand("mansion-50x15-h45-c09", 50f, 15f, 45.4f),
        new Cand("mansion-72x15-h45-c11", 72f, 15f, 45.4f),
        new Cand("mansion-36x20-h48-c01", 36f, 20f, 48f)
    };
    private static readonly Cand[] WarehousePool =
    {
        new Cand("warehouse-26x64-h17", 25.7f, 64f, 17.5f),
        new Cand("warehouse-26x64-h17b", 25.7f, 64f, 17.5f),
        new Cand("warehouse-26x64-h17-c02", 25.7f, 64f, 17.5f),
        new Cand("warehouse-26x64-h17-c04", 25.7f, 64f, 17.5f),
        new Cand("warehouse-26x64-h17-c05", 25.7f, 64f, 17.5f)
    };
    private static readonly Cand[] MansionTowerPool =
    {
        new Cand("mansion-50x15-h45-c08", 50f, 15f, 45.4f),
        new Cand("mansion-72x15-h45-c11", 72f, 15f, 45.4f),
        new Cand("mansion-36x20-h48-c01", 36f, 20f, 48f),
        new Cand("building-tower-40x20-h32", 40f, 20f, 32f),
        new Cand("mansion-40x40-h62-c02", 40f, 39.7f, 62.4f)
    };
    private static readonly Cand[] GaragePool =
    {
        new Cand("garage-15x10-h9", 14.75f, 10f, 9.3f)
    };
    private static readonly Cand[] GasStationPool =
    {
        new Cand("gas-station-20x20-h11", 20f, 20f, 11.5f)
    };

    private static int HashOf(float x, float z)
    {
        int h = (int)(x * 12.9898f + z * 78.233f);
        h = h * 1103515245 + 12345;
        return (h >> 8) & 0x7fffffff;
    }

    // Pick a pack building for an OSM footprint by category, height,
    // footprint area and aspect. Returns null to keep the prism.
    private static Cand? ChoosePack(Building b, float area, float aspect,
        int hash)
    {
        float h = b.Height;
        Cand[] pool = null;
        switch (b.Category)
        {
            case 1: // residential
                if (h <= 11f)
                    pool = area > 220f && aspect > 1.5f
                        ? ApartmentLowPool : HousePool;
                else if (h <= 18f)
                    pool = area > 300f ? ApartmentLowPool : HousePool;
                else if (h <= 42f)
                    pool = area > 650f ? MansionWidePool
                        : MansionSmallPool;
                else
                    pool = MansionTowerPool;
                break;
            case 2: // office
                if (h <= 13f) pool = OfficeLowPool;
                else if (h <= 24f)
                    pool = area > 550f ? WidePool : OfficeMidPool;
                else pool = TowerPool;
                break;
            case 3: // commercial
                if (h <= 9f)
                    pool = area > 280f && area < 650f && hash % 5 == 0
                        ? GasStationPool : ApartmentLowPool;
                else if (h <= 16f)
                    pool = area > 550f ? WidePool : OfficeLowPool;
                else if (h <= 26f)
                    pool = area > 550f ? WidePool : OfficeMidPool;
                else pool = TowerPool;
                break;
            case 4: // industrial
                if (area > 800f && h >= 7f) pool = WarehousePool;
                else if (area > 450f) pool = WidePool;
                else pool = GaragePool;
                break;
            case 5: // school
                pool = area > 500f ? WidePool : ApartmentLowPool;
                break;
            case 6: // hospital
                pool = h > 24f ? TowerPool : WidePool;
                break;
            case 7: // religious: house form with a pitched roof
                pool = HousePool;
                break;
            default: // unknown: height/area driven
                if (h <= 8f)
                    pool = area > 240f && aspect > 1.5f
                        ? ApartmentLowPool : HousePool;
                else if (h <= 14f)
                    pool = area > 420f ? ApartmentLowPool
                        : (hash % 3 == 0 ? HousePool : OfficeLowPool);
                else if (h <= 24f)
                    pool = area > 650f ? WidePool
                        : (hash % 2 == 0 ? OfficeMidPool
                            : MansionSmallPool);
                else if (h <= 42f)
                    pool = area > 650f ? MansionWidePool
                        : MansionSmallPool;
                else
                    pool = area > 650f ? MansionWidePool : TowerPool;
                break;
        }
        if (pool == null || pool.Length == 0) return null;
        // v1.9: pick the candidate whose real height is closest to
        // the building, so the model is never squashed or stretched
        // into a different number of floors (hash breaks ties
        // between colour variants of the same size).
        Cand best = pool[0];
        float bestScore = float.MaxValue;
        for (int i = 0; i < pool.Length; i++)
        {
            float score = (float)Math.Abs(Math.Log(
                Math.Max(2f, h) / pool[i].H));
            score += ((hash >> (i % 8)) % 10) * 0.004f;
            if (score < bestScore) { bestScore = score; best = pool[i]; }
        }
        return best;
    }

    private static float FootprintArea(Building b)
    {
        float area = 0f;
        int n = b.Xs.Length;
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            area += b.Xs[i] * b.Zs[j] - b.Xs[j] * b.Zs[i];
        }
        return Math.Abs(area) * 0.5f;
    }

    // Longest footprint edge: length and yaw of its direction.
    private static void LongestEdge(Building b, out float length,
        out float yawDeg)
    {
        length = 0f;
        yawDeg = 0f;
        int n = b.Xs.Length;
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            float dx = b.Xs[j] - b.Xs[i];
            float dz = b.Zs[j] - b.Zs[i];
            float len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (len > length)
            {
                length = len;
                yawDeg = (float)(Math.Atan2(dx, dz) * 180.0 / Math.PI);
            }
        }
    }

    // True when a lineside prop at (arc, lat) would hit a real
    // building footprint (approximate centre-distance test).
    public static bool IsOccupied(float arc, float lat, float radius)
    {
        EnsureLoaded();
        if (BuildingCount == 0) return false;
        Vector3 p = TokaidoRoute.Pos(arc, lat);
        int chunk = (int)(arc / TokaidoRoute.ChunkLength);
        for (int dc = -1; dc <= 1; dc++)
        {
            List<Building> list;
            if (!Buckets.TryGetValue(chunk + dc, out list)) continue;
            for (int i = 0; i < list.Count; i++)
            {
                Building b = list[i];
                if (Math.Abs(TokaidoRoute.DeltaS(arc, b.Arc)) > 90f)
                    continue;
                float dx = b.Cx - p.x;
                float dz = b.Cz - p.z;
                float dist = (float)Math.Sqrt(dx * dx + dz * dz);
                float br = 6f;
                for (int v = 0; v < b.Xs.Length; v++)
                {
                    float vx = b.Xs[v] - b.Cx;
                    float vz = b.Zs[v] - b.Cz;
                    br = Math.Max(br,
                        (float)Math.Sqrt(vx * vx + vz * vz));
                }
                if (dist < radius + br * 0.72f) return true;
            }
        }
        return false;
    }

    private static bool InExclusionZone(Building b, float lat)
    {
        if (TokaidoRoute.IsLoop) return false;
        // Miyara yard / Suita freight: depot buildings and sidings
        // already occupy the north side; keep prisms there.
        if (b.Arc > 35600f && b.Arc < 41000f && lat < -70f) return true;
        if (b.Arc > 32400f && b.Arc < 35000f && lat < -18f &&
            lat > -120f) return true;
        // Station building forecourt (south side)
        if (lat > 28f && lat < 62f)
        {
            for (int i = 0; i < TokaidoRoute.Stations.Length; i++)
                if (Math.Abs(b.Arc - TokaidoRoute.Stations[i].S) < 65f)
                    return true;
        }
        return false;
    }

    // v1.8: EVERY building wears a structure-pack image.
    //  - inside packRange: the pack building model itself, baked
    //    into packNear (hidden beyond the pack LOD distance, where
    //    the pack-image prism in packFallback shows instead);
    //  - outside packRange (mid / far / background): the real OSM
    //    footprint prism textured with a pack facade image, baked
    //    into packAll (always visible).
    // No procedural facade and no plain-colour building remains.
    // Overlapping footprints are thinned before emission, buildings
    // in depot/station-forecourt zones are skipped outright (the
    // procedural station/depot blocks already stand there), and the
    // base follows the lowest terrain under the footprint so
    // buildings neither float nor sink on slopes.
    public static bool BuildChunkBuildings(TokaidoMeshBuilder matte,
        TokaidoTrainModel.StructureBatchBuilder packNear,
        TokaidoTrainModel.StructureBatchBuilder packFallback,
        TokaidoTrainModel.StructureBatchBuilder packAll,
        float s0, float s1, float packRange, PackStats stats)
    {
        EnsureLoaded();
        if (BuildingCount == 0) return false;
        int chunk = (int)(s0 / TokaidoRoute.ChunkLength);
        List<Building> list;
        if (!Buckets.TryGetValue(chunk, out list) || list.Count == 0)
            return false;
        bool loop = TokaidoRoute.IsLoop;

        // Overlap thinning, including the neighbouring chunks so
        // pairs straddling a chunk boundary are caught too. Only
        // this chunk's buildings are emitted; neighbours take part
        // in the decision so both chunks agree on the survivor.
        var pool = new List<Building>();
        var own = new List<bool>();
        for (int dc = -1; dc <= 1; dc++)
        {
            int c = chunk + dc;
            if (loop)
            {
                int totalChunks = (int)Math.Ceiling(
                    TokaidoRoute.TotalLength / TokaidoRoute.ChunkLength);
                c = ((c % totalChunks) + totalChunks) % totalChunks;
            }
            List<Building> other;
            if (!Buckets.TryGetValue(c, out other)) continue;
            for (int i = 0; i < other.Count; i++)
            {
                pool.Add(other[i]);
                own.Add(dc == 0);
            }
        }
        bool[] keep = ResolveOverlaps(pool, stats);

        bool any = false;
        for (int i = 0; i < pool.Count; i++)
        {
            if (!own[i]) continue;
            Building b = pool[i];
            float lat = LateralAt(b.Arc, b.Cx, b.Cz);
            if (InExclusionZone(b, lat))
            {
                if (stats != null) stats.SkippedZone++;
                continue;
            }
            if (!keep[i])
            {
                if (stats != null) stats.SkippedOverlap++;
                continue;
            }
            // Building-gauge guard: never let a footprint foul the
            // tracks, even if the real building hugs the line.
            float minAbs = float.MaxValue;
            for (int v = 0; v < b.Xs.Length; v++)
            {
                float vl = LateralAt(b.Arc, b.Xs[v], b.Zs[v]);
                if (Math.Abs(vl) < minAbs) minAbs = Math.Abs(vl);
                if ((vl > 0f) != (lat > 0f)) minAbs = 0f;
            }
            float clearance = loop ? 8.5f : (lat > 0f ? 17f : 27f);
            if (minAbs < clearance) continue;
            // v1.10: tracks now sit at their real lateral offsets
            // (station shifts / loop inner-outer positions) and
            // other lines are drawn too: keep footprints off both.
            bool foulsTrack = false;
            for (int v = 0; v < b.Xs.Length && !foulsTrack; v++)
            {
                float vl = LateralAt(b.Arc, b.Xs[v], b.Zs[v]);
                for (int t = 0; t < TokaidoRoute.AllTrackOffsets.Length; t++)
                {
                    float tl = TokaidoRoute.TrackLateralAt(t, b.Arc);
                    if (Math.Abs(vl - tl) < 3.2f)
                    {
                        foulsTrack = true;
                        break;
                    }
                }
            }
            if (foulsTrack) continue;
            if (TokaidoMapData.NearOtherRail(b.Cx, b.Cz, 7f))
            {
                if (stats != null) stats.SkippedOverlap++;
                continue;
            }

            // Grounding (altitude): base at the lowest terrain
            // under the footprint, sunk 0.35 m; the top keeps the
            // real height above the highest ground point.
            float groundMin = float.MaxValue;
            float groundMax = float.MinValue;
            for (int v = 0; v < b.Xs.Length; v++)
            {
                float vl = LateralAt(b.Arc, b.Xs[v], b.Zs[v]);
                float g = TokaidoRoute.TerrainHeight(b.Arc, vl);
                groundMin = Math.Min(groundMin, g);
                groundMax = Math.Max(groundMax, g);
            }
            float centreGround = TokaidoRoute.TerrainHeight(b.Arc, lat);
            groundMin = Math.Min(groundMin, centreGround);
            groundMax = Math.Max(groundMax, centreGround);
            // Sink the base into the slope (capped) and keep the
            // real height above centre ground: never stretch the
            // building on a hillside.
            float sink = Math.Min(1.6f,
                (groundMax - groundMin) * 0.5f);
            float baseY = centreGround - 0.35f - sink;
            float effH = CorrectedHeight(b);
            float topY = centreGround + effH;
            if (stats != null)
            {
                if (effH > 30f) stats.TallCount++;
                stats.MaxHeight = Math.Max(stats.MaxHeight, effH);
            }
            if (stats != null)
                stats.GroundErrorMax = Math.Max(stats.GroundErrorMax,
                    groundMax - groundMin);

            bool near = packNear != null && packRange > 0f &&
                Math.Abs(lat) <= packRange;
            bool packed = false;
            float rawH = b.Height;
            b.Height = effH;
            if (near)
                packed = TryPackBuilding(b, lat, baseY, clearance,
                    packNear, stats);
            if (packed)
            {
                // LOD fallback: same building as a pack-image prism
                PackPrismBuilding(b, lat, baseY, topY, packFallback,
                    matte, stats, false);
                if (stats != null) stats.TotalCount++;
                any = true;
                b.Height = rawH;
                continue;
            }
            if (near && stats != null) stats.FallbackCount++;
            if (PackPrismBuilding(b, lat, baseY, topY, packAll, matte,
                    stats, true))
            {
                if (stats != null)
                {
                    stats.PrismCount++;
                    stats.TotalCount++;
                }
                any = true;
            }
            b.Height = rawH;
        }
        return any;
    }

    // Footprint overlap resolution: pairs whose AABBs intersect by
    // more than 12% of the smaller footprint AND that truly overlap
    // (a vertex or the centroid inside the other polygon) are
    // counted; the larger/taller building survives, the other is
    // thinned. Returns keep[] and fills overlap statistics.
    private static bool[] ResolveOverlaps(List<Building> pool,
        PackStats stats)
    {
        int n = pool.Count;
        var keep = new bool[n];
        var minX = new float[n]; var maxX = new float[n];
        var minZ = new float[n]; var maxZ = new float[n];
        var area = new float[n];
        for (int i = 0; i < n; i++)
        {
            keep[i] = true;
            Building b = pool[i];
            minX[i] = maxX[i] = b.Xs[0];
            minZ[i] = maxZ[i] = b.Zs[0];
            for (int v = 1; v < b.Xs.Length; v++)
            {
                minX[i] = Math.Min(minX[i], b.Xs[v]);
                maxX[i] = Math.Max(maxX[i], b.Xs[v]);
                minZ[i] = Math.Min(minZ[i], b.Zs[v]);
                maxZ[i] = Math.Max(maxZ[i], b.Zs[v]);
            }
            area[i] = Math.Max(1f, FootprintArea(b));
        }
        // Spatial grid, 48 m cells.
        var grid = new Dictionary<long, List<int>>();
        for (int i = 0; i < n; i++)
        {
            long gx0 = (long)Math.Floor(minX[i] / 48f);
            long gx1 = (long)Math.Floor(maxX[i] / 48f);
            long gz0 = (long)Math.Floor(minZ[i] / 48f);
            long gz1 = (long)Math.Floor(maxZ[i] / 48f);
            for (long gx = gx0; gx <= gx1; gx++)
            for (long gz = gz0; gz <= gz1; gz++)
            {
                long key = (gx + 4096) * 16384 + (gz + 4096);
                List<int> cell;
                if (!grid.TryGetValue(key, out cell))
                {
                    cell = new List<int>();
                    grid[key] = cell;
                }
                cell.Add(i);
            }
        }
        var pairs = new List<int[]>();
        var seen = new HashSet<long>();
        foreach (KeyValuePair<long, List<int>> pair in grid)
        {
            List<int> cell = pair.Value;
            for (int a = 0; a < cell.Count; a++)
            for (int bIdx = a + 1; bIdx < cell.Count; bIdx++)
            {
                int i = cell[a], j = cell[bIdx];
                long key = (long)Math.Min(i, j) * 1000003L +
                    Math.Max(i, j);
                if (!seen.Add(key)) continue;
                float ix = Math.Min(maxX[i], maxX[j]) -
                    Math.Max(minX[i], minX[j]);
                float iz = Math.Min(maxZ[i], maxZ[j]) -
                    Math.Max(minZ[i], minZ[j]);
                if (ix <= 0f || iz <= 0f) continue;
                if (ix * iz < 0.12f * Math.Min(area[i], area[j]))
                    continue;
                if (!PolygonsOverlap(pool[i], pool[j])) continue;
                pairs.Add(new[] { i, j });
            }
        }
        if (stats != null) stats.OverlapBefore += pairs.Count;
        // Greedy: strongest buildings (area x height) claim first.
        var order = new List<int>();
        for (int i = 0; i < n; i++) order.Add(i);
        order.Sort((x, y) =>
        {
            float sx = area[x] * pool[x].Height;
            float sy = area[y] * pool[y].Height;
            return sy.CompareTo(sx);
        });
        var rivals = new Dictionary<int, List<int>>();
        for (int p = 0; p < pairs.Count; p++)
        {
            int i = pairs[p][0], j = pairs[p][1];
            List<int> li, lj;
            if (!rivals.TryGetValue(i, out li))
            {
                li = new List<int>(); rivals[i] = li;
            }
            if (!rivals.TryGetValue(j, out lj))
            {
                lj = new List<int>(); rivals[j] = lj;
            }
            li.Add(j); lj.Add(i);
        }
        var claimed = new bool[n];
        for (int o = 0; o < order.Count; o++)
        {
            int i = order[o];
            if (claimed[i]) { keep[i] = false; continue; }
            List<int> r;
            if (rivals.TryGetValue(i, out r))
                for (int k = 0; k < r.Count; k++) claimed[r[k]] = true;
        }
        if (stats != null)
        {
            int after = 0;
            for (int p = 0; p < pairs.Count; p++)
                if (keep[pairs[p][0]] && keep[pairs[p][1]]) after++;
            stats.OverlapAfter += after;
        }
        return keep;
    }

    private static bool PolygonsOverlap(Building a, Building b)
    {
        if (PointInPolygon(a.Cx, a.Cz, b)) return true;
        if (PointInPolygon(b.Cx, b.Cz, a)) return true;
        for (int v = 0; v < a.Xs.Length; v++)
            if (PointInPolygon(a.Xs[v], a.Zs[v], b)) return true;
        for (int v = 0; v < b.Xs.Length; v++)
            if (PointInPolygon(b.Xs[v], b.Zs[v], a)) return true;
        return false;
    }

    private static bool PointInPolygon(float x, float z, Building b)
    {
        bool inside = false;
        int n = b.Xs.Length;
        for (int i = 0, j = n - 1; i < n; j = i++)
        {
            float xi = b.Xs[i], zi = b.Zs[i];
            float xj = b.Xs[j], zj = b.Zs[j];
            if ((zi > z) != (zj > z) &&
                x < (xj - xi) * (z - zi) / (zj - zi) + xi)
                inside = !inside;
        }
        return inside;
    }

    // Pack-image prism for one OSM building. The shape follows the
    // texture type (v1.9): houses get a gabled roof, mid/high
    // blocks a set-back top floor and parapet, shops/offices a
    // distinct ground floor; balconies, entrance canopies and
    // rooftop plant are small matte additions clear of the walls.
    // Returns false only if no pack facade image could be applied.
    private static bool PackPrismBuilding(Building b, float lat,
        float baseY, float topY,
        TokaidoTrainModel.StructureBatchBuilder pack,
        TokaidoMeshBuilder matte, PackStats stats, bool countTris)
    {
        float area = FootprintArea(b);
        float edgeLen, edgeYaw;
        LongestEdge(b, out edgeLen, out edgeYaw);
        float depth = edgeLen > 0.5f ? area / edgeLen : edgeLen;
        float aspect = depth > 0.5f
            ? Math.Max(edgeLen, depth) / Math.Min(edgeLen, depth) : 1f;
        int hash = HashOf(b.Cx, b.Cz);
        Cand? chosen = ChoosePack(b, area, aspect, hash);
        string name = chosen != null ? chosen.Value.Name
            : (b.Height > 16f ? "office-10x10-h16-c01"
                : "house-10x10-h9-c01");
        float bright = 0.86f + (hash % 100) / 100f * 0.22f;
        float warm = ((hash / 100) % 100) / 100f;
        var tint = new Color(
            bright * (0.96f + warm * 0.08f), bright,
            bright * (1.04f - warm * 0.08f), 0f);
        bool houseLike = name.StartsWith("house-") ||
            name.StartsWith("apartment-low-");
        int roofStyle = houseLike && b.Height <= 13f &&
            b.Category != 4 ? 1 : 0;
        bool setback = b.Height >= 19f && area > 260f;
        bool groundBand = (b.Category == 2 || b.Category == 3 ||
            b.Category == 6 || b.Height >= 13f) && roofStyle == 0;
        int tris = pack.AddPrismBuilding(name, b.Xs, b.Zs,
            baseY, topY, tint, roofStyle, setback, groundBand);
        if (tris <= 0)
        {
            // Never fall back to a plain/procedural facade: retry
            // with a known textured house/office image.
            tris = pack.AddPrismBuilding(
                b.Height > 16f ? "mansion-18x20-h40-c04"
                    : "house-10x10-h9-c03",
                b.Xs, b.Zs, baseY, topY, tint, roofStyle, setback,
                groundBand);
            if (tris <= 0) return false;
        }
        if (countTris && stats != null) stats.PackTriangles += tris;
        if (matte == null) return true;
        // Track-facing side for balconies / canopy: the longest
        // edge, offset toward the line.
        float yr = edgeYaw * (float)(Math.PI / 180.0);
        float ex = (float)Math.Sin(yr), ez = (float)Math.Cos(yr);
        float nx = ez, nz = -ex;
        // normal pointing back toward the centreline
        Vector3 centre = TokaidoRoute.Pos(b.Arc, 0f);
        if ((centre.x - b.Cx) * nx + (centre.z - b.Cz) * nz < 0f)
        { nx = -nx; nz = -nz; }
        float faceDist = depth * 0.5f;
        if (b.Category == 1 && b.Height >= 15f &&
            Math.Abs(lat) <= 170f && edgeLen > 12f)
        {
            // Balcony slabs + rails per floor on the track side,
            // matching the mansion facade texture.
            matte.SetTexture(TokaidoMeshBuilder.TexConcrete);
            int floors = (int)(b.Height / 3.1f);
            for (int f = 1; f < floors; f++)
            {
                float y = baseY + 0.4f + f * 3.1f;
                if (y > topY - 2.6f) break;
                float bx = b.Cx + nx * (faceDist + 0.55f);
                float bz = b.Cz + nz * (faceDist + 0.55f);
                matte.Box(new Vector3(bx, y, bz),
                    new Vector3(1.1f, 0.18f, edgeLen * 0.78f),
                    edgeYaw, new Color(0.72f, 0.72f, 0.7f, 1f));
                matte.Box(new Vector3(
                        b.Cx + nx * (faceDist + 1.05f), y + 0.55f,
                        b.Cz + nz * (faceDist + 1.05f)),
                    new Vector3(0.08f, 1.0f, edgeLen * 0.78f),
                    edgeYaw, new Color(0.45f, 0.47f, 0.5f, 1f));
            }
        }
        if ((b.Category == 2 || b.Category == 3 ||
             b.Category == 5 || b.Category == 6) &&
            Math.Abs(lat) <= 170f && edgeLen > 10f)
        {
            // Entrance canopy + sign band over the ground floor.
            matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
            matte.Box(new Vector3(
                    b.Cx + nx * (faceDist + 0.9f), baseY + 3.4f,
                    b.Cz + nz * (faceDist + 0.9f)),
                new Vector3(1.8f, 0.16f, edgeLen * 0.5f),
                edgeYaw, new Color(0.5f, 0.52f, 0.55f, 1f));
            matte.Box(new Vector3(
                    b.Cx + nx * (faceDist + 0.12f), baseY + 4.1f,
                    b.Cz + nz * (faceDist + 0.12f)),
                new Vector3(0.24f, 0.9f, edgeLen * 0.55f),
                edgeYaw, new Color(0.85f, 0.82f, 0.75f, 1f));
        }
        if (b.Height > 18f && roofStyle == 0)
        {
            matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
            int boxes = 1 + hash % 3;
            for (int k = 0; k < boxes; k++)
            {
                float ox = ((hash >> (k * 4)) % 7 - 3) * 1.6f;
                float oz = ((hash >> (k * 4 + 2)) % 7 - 3) * 1.6f;
                matte.Box(new Vector3(b.Cx + ox, topY + 1f, b.Cz + oz),
                    new Vector3(3.2f + (hash % 3), 2f, 4f + (hash % 4)),
                    edgeYaw, new Color(0.6f, 0.62f, 0.64f, 1f));
            }
        }
        return true;
    }

    private static bool TryPackBuilding(Building b, float lat,
        float baseY, float clearance,
        TokaidoTrainModel.StructureBatchBuilder pack, PackStats stats)
    {
        float area = FootprintArea(b);
        float edgeLen, edgeYaw;
        LongestEdge(b, out edgeLen, out edgeYaw);
        float depth = edgeLen > 0.5f ? area / edgeLen : edgeLen;
        float aspect = depth > 0.5f
            ? Math.Max(edgeLen, depth) / Math.Min(edgeLen, depth) : 1f;
        int hash = HashOf(b.Cx, b.Cz);
        Cand? chosen = ChoosePack(b, area, aspect, hash);
        if (chosen == null) return false;
        Cand cand = chosen.Value;

        float trackYaw = TokaidoRoute.YawAt(b.Arc, 0f);
        float yaw;
        if (aspect < 1.35f)
            yaw = cand.W >= cand.D ? trackYaw - 90f : trackYaw;
        else
            yaw = cand.W >= cand.D ? edgeYaw - 90f : edgeYaw;
        // Snap near-parallel / near-perpendicular to the line so the
        // facade faces the track cleanly on street-grid blocks.
        float rel = yaw - trackYaw;
        while (rel > 90f) rel -= 180f;
        while (rel < -90f) rel += 180f;
        if (Math.Abs(rel) < 18f) yaw = trackYaw;
        else if (Math.Abs(rel) > 72f)
            yaw = trackYaw + (rel > 0f ? 90f : -90f);

        // Footprint extents along the candidate's local axes.
        double yr = yaw * Math.PI / 180.0;
        float cy = (float)Math.Cos(yr);
        float sy = (float)Math.Sin(yr);
        // local +X world dir (cy,-sy), local +Z world dir (sy,cy)
        float minX = float.MaxValue, maxX = float.MinValue;
        float minZ = float.MaxValue, maxZ = float.MinValue;
        for (int v = 0; v < b.Xs.Length; v++)
        {
            float dx = b.Xs[v] - b.Cx;
            float dz = b.Zs[v] - b.Cz;
            float px = dx * cy - dz * sy;
            float pz = dx * sy + dz * cy;
            minX = Math.Min(minX, px); maxX = Math.Max(maxX, px);
            minZ = Math.Min(minZ, pz); maxZ = Math.Max(maxZ, pz);
        }
        // v1.8: never scale beyond the real footprint by more than
        // a hair, or the pack model eats into its neighbours.
        float rawSx = (maxX - minX) / cand.W;
        float rawSz = (maxZ - minZ) / cand.D;
        float syScale = b.Height / cand.H;
        // v1.9: a pack model squeezed to 0.55x vertically read as
        // a taller, distorted building. Only use the model when it
        // fits the real footprint/height closely; otherwise the
        // pack-image prism (real footprint, real floor tiling)
        // represents the building.
        if (syScale < 0.68f || syScale > 1.35f) return false;
        if (rawSx < 0.55f || rawSz < 0.55f) return false;
        float sx = TokaidoRoute.Clamp(rawSx, 0.6f, 1.08f);
        float sz = TokaidoRoute.Clamp(rawSz, 0.6f, 1.08f);

        // Building-gauge guard on centre + radius; shift away from
        // the line a little rather than dropping to a prism.
        float radius = 0.5f * (float)Math.Sqrt(
            cand.W * sx * cand.W * sx + cand.D * sz * cand.D * sz);
        float cx = b.Cx;
        float cz = b.Cz;
        float need = clearance + radius - Math.Abs(lat);
        if (need > 0f)
        {
            if (need > 9f) return false;
            Vector3 c0 = TokaidoRoute.Pos(b.Arc, lat);
            Vector3 c1 = TokaidoRoute.Pos(b.Arc,
                lat + (lat > 0f ? 10f : -10f));
            float ux = c1.x - c0.x;
            float uz = c1.z - c0.z;
            float ul = (float)Math.Sqrt(ux * ux + uz * uz);
            if (ul < 0.001f) return false;
            cx += ux / ul * need;
            cz += uz / ul * need;
        }

        // Hash tint: brightness and a slight warm/cool shift so the
        // same variant does not repeat identically along the line.
        float bright = 0.86f + (hash % 100) / 100f * 0.22f;
        float warm = ((hash / 100) % 100) / 100f;
        var tint = new Color(
            bright * (0.96f + warm * 0.08f),
            bright,
            bright * (1.04f - warm * 0.08f), 0f);
        int tris = pack.Add(cand.Name,
            new Vector3(cx, baseY, cz), yaw,
            new Vector3(sx, syScale, sz), tint);
        if (tris <= 0) return false;
        if (stats != null)
        {
            stats.PackCount++;
            stats.PackTriangles += tris;
        }
        return true;
    }

}
