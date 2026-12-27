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
            pos++; // flags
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
            pos++; // height source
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

    // v1.7 pack-building statistics for the HUD diagnostic.
    public sealed class PackStats
    {
        public int PackCount;
        public int PackTriangles;
        public int PrismCount;
        public int FallbackCount;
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
        new Cand("house-10x10-h9", 10f, 10f, 9.5f),
        new Cand("house-10x10-h9b", 10f, 10f, 9.5f),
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
        new Cand("building-low-21x10-h7", 21f, 10.5f, 7.45f),
        new Cand("apartment-low-21x10-h7-c02", 21f, 10.5f, 7.45f),
        new Cand("apartment-low-21x10-h7-c03", 21f, 10.5f, 7.45f)
    };
    private static readonly Cand[] OfficeLowPool =
    {
        new Cand("building-office-10x10-h11", 10f, 10f, 11.3f),
        new Cand("office-10x10-h11-c02", 10f, 10f, 10.75f),
        new Cand("office-10x10-h11-c03", 10f, 10f, 10.75f),
        new Cand("office-10x10-h11-c05", 10f, 10f, 11.3f),
        new Cand("office-10x10-h11-c06", 10f, 10f, 11.3f),
        new Cand("office-10x10-h11-c07", 10f, 10f, 11.3f),
        new Cand("office-10x10-h11-c08", 10f, 10f, 11.3f)
    };
    private static readonly Cand[] OfficeMidPool =
    {
        new Cand("building-office-10x10-h19", 10f, 10f, 19f),
        new Cand("office-10x10-h16-c01", 10f, 10f, 16f),
        new Cand("building-office-10x10-h20", 10f, 10f, 20.5f),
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
        new Cand("building-tower-24x24-h43", 24f, 24f, 43.3f),
        new Cand("building-tower-40x20-h32", 40f, 20f, 32f),
        new Cand("mansion-40x40-h62-c02", 40f, 39.7f, 62.4f)
    };
    private static readonly Cand[] MansionSmallPool =
    {
        new Cand("mansion-18x18-h37", 18.5f, 18.5f, 37.2f),
        new Cand("mansion-18x20-h40", 17.75f, 19.8f, 40.6f),
        new Cand("mansion-18x20-h40-c04", 17.75f, 19.8f, 40.6f),
        new Cand("mansion-18x20-h40-c05", 17.75f, 19.8f, 40.6f),
        new Cand("mansion-18x20-h40-c06", 17.75f, 19.8f, 40.6f)
    };
    private static readonly Cand[] MansionWidePool =
    {
        new Cand("mansion-50x15-h39", 50f, 15f, 39.8f),
        new Cand("mansion-50x15-h45-c08", 50f, 15f, 45.4f),
        new Cand("mansion-50x15-h45-c09", 50f, 15f, 45.4f),
        new Cand("mansion-72x15-h45", 72f, 15f, 45.4f),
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
                else if (h <= 30f)
                    pool = area > 650f ? MansionWidePool
                        : MansionSmallPool;
                else
                    pool = area > 650f ? MansionWidePool
                        : MansionSmallPool;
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
        return pool[hash % pool.Length];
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

    // Three lateral layers (v1.7): inside packRange the OSM prism is
    // replaced by a structure-pack building baked into the chunk
    // pack mesh (the prism is also emitted to nearPrism so the world
    // can swap back beyond the pack LOD distance); outside it the
    // prism stays, with facade orientation and colour variation.
    public static bool BuildChunkBuildings(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder emissive, TokaidoMeshBuilder glass,
        TokaidoMeshBuilder nearPrism,
        TokaidoTrainModel.StructureBatchBuilder pack,
        float s0, float s1, float packRange, PackStats stats)
    {
        EnsureLoaded();
        if (BuildingCount == 0) return false;
        int chunk = (int)(s0 / TokaidoRoute.ChunkLength);
        List<Building> list;
        if (!Buckets.TryGetValue(chunk, out list) || list.Count == 0)
            return false;
        bool loop = TokaidoRoute.IsLoop;
        bool any = false;
        for (int i = 0; i < list.Count; i++)
        {
            Building b = list[i];
            // Building-gauge guard: never let a footprint foul the
            // tracks, even if the real building hugs the line.
            float lat = LateralAt(b.Arc, b.Cx, b.Cz);
            float minAbs = float.MaxValue;
            for (int v = 0; v < b.Xs.Length; v++)
            {
                float vl = LateralAt(b.Arc, b.Xs[v], b.Zs[v]);
                if (Math.Abs(vl) < minAbs) minAbs = Math.Abs(vl);
                if ((vl > 0f) != (lat > 0f)) minAbs = 0f;
            }
            float clearance = loop ? 8.5f : (lat > 0f ? 17f : 27f);
            if (minAbs < clearance) continue;

            float baseY = TokaidoRoute.TerrainHeight(b.Arc, lat) - 0.4f;
            bool near = pack != null && packRange > 0f &&
                Math.Abs(lat) <= packRange &&
                !InExclusionZone(b, lat);
            bool packed = false;
            if (near)
                packed = TryPackBuilding(b, lat, baseY, clearance,
                    pack, stats);
            if (packed)
            {
                // LOD fallback prism, toggled by chunk distance
                PrismBuilding(b, lat, baseY, nearPrism, emissive);
                any = true;
                continue;
            }
            if (near && stats != null) stats.FallbackCount++;
            PrismBuilding(b, lat, baseY, matte, emissive);
            if (stats != null) stats.PrismCount++;
            any = true;
        }
        return any;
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
        float sx = TokaidoRoute.Clamp((maxX - minX) / cand.W,
            0.65f, 1.35f);
        float sz = TokaidoRoute.Clamp((maxZ - minZ) / cand.D,
            0.65f, 1.35f);
        float syScale = TokaidoRoute.Clamp(b.Height / cand.H,
            0.55f, 1.35f);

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

    private static readonly Color[] RoofPalette =
    {
        new Color(0.36f, 0.3f, 0.28f, 1f),
        new Color(0.3f, 0.36f, 0.42f, 1f),
        new Color(0.42f, 0.34f, 0.3f, 1f),
        new Color(0.32f, 0.4f, 0.36f, 1f),
        new Color(0.48f, 0.46f, 0.44f, 1f),
        new Color(0.4f, 0.32f, 0.36f, 1f)
    };

    // OSM footprint prism with v1.7 variation: facade UV follows the
    // footprint's longest edge (not world yaw 0), tint/roof palettes
    // vary by hash, low buildings get a pitched roof cap.
    private static void PrismBuilding(Building b, float lat,
        float baseY, TokaidoMeshBuilder matte,
        TokaidoMeshBuilder emissive)
    {
        float topY = baseY + b.Height;
        int hash = HashOf(b.Cx, b.Cz);
        int region;
        Color tint;
        switch (b.Category)
        {
            case 1:
                region = TokaidoMeshBuilder.TexFacadeHome;
                tint = HashTint(b.Cx, b.Cz, 0.84f, 0.79f, 0.72f);
                break;
            case 2:
                region = TokaidoMeshBuilder.TexFacadeOffice;
                tint = HashTint(b.Cx, b.Cz, 0.7f, 0.77f, 0.86f);
                break;
            case 3:
                region = TokaidoMeshBuilder.TexFacadeOffice;
                tint = HashTint(b.Cx, b.Cz, 0.88f, 0.79f, 0.71f);
                break;
            case 4:
                region = TokaidoMeshBuilder.TexFacadeFactory;
                tint = HashTint(b.Cx, b.Cz, 0.66f, 0.7f, 0.73f);
                break;
            case 5:
                region = TokaidoMeshBuilder.TexFacadeHome;
                tint = HashTint(b.Cx, b.Cz, 0.87f, 0.8f, 0.68f);
                break;
            case 6:
                region = TokaidoMeshBuilder.TexFacadeOffice;
                tint = new Color(0.9f, 0.92f, 0.94f, 1f);
                break;
            case 7:
                region = TokaidoMeshBuilder.TexFacadeHome;
                tint = new Color(0.56f, 0.43f, 0.35f, 1f);
                break;
            default:
                region = b.Height > 25f
                    ? TokaidoMeshBuilder.TexFacadeOffice
                    : (hash % 4 == 0
                        ? TokaidoMeshBuilder.TexFacadeFactory
                        : TokaidoMeshBuilder.TexFacadeHome);
                tint = HashTint(b.Cx, b.Cz, 0.81f, 0.79f, 0.75f);
                break;
        }
        float edgeLen, edgeYaw;
        LongestEdge(b, out edgeLen, out edgeYaw);
        Color roof = b.Height < 14f
            ? RoofPalette[hash % RoofPalette.Length]
            : new Color(0.48f + (hash % 5) * 0.03f,
                0.5f + (hash % 3) * 0.03f, 0.52f, 1f);
        matte.SetTexture(region, edgeYaw);
        matte.Prism(b.Xs, b.Zs, baseY, topY, tint, roof,
            TokaidoMeshBuilder.TexRoof);

        // Pitched roof cap on low buildings, aligned to the longest
        // footprint edge, sized from the footprint extents.
        if (b.Height < 13f && edgeLen > 5f &&
            (b.Category == 1 || b.Category == 0 || b.Category == 7))
        {
            double yr = edgeYaw * Math.PI / 180.0;
            float cy = (float)Math.Cos(yr);
            float sy = (float)Math.Sin(yr);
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
            float w = (maxX - minX) * 0.98f;
            float d = (maxZ - minZ) * 0.98f;
            if (w > 3f && d > 3f && w < 60f && d < 60f)
            {
                matte.SetTexture(TokaidoMeshBuilder.TexRoof, edgeYaw);
                // Roof() ridge runs along local Z; width is local X.
                matte.Roof(new Vector3(b.Cx, topY - 0.05f, b.Cz),
                    w, d, 1.4f + (hash % 3) * 0.55f, edgeYaw, roof);
            }
        }

        // Rooftop plant rooms / water tanks on taller blocks.
        if (b.Height > 18f)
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
        // Sign band on commercial / office buildings near the line.
        if ((b.Category == 3 || b.Category == 2) && b.Height > 10f &&
            Math.Abs(lat) < 110f)
        {
            emissive.SetTexture(TokaidoMeshBuilder.TexPlain);
            Color sign = SignColor(b.Cx, b.Cz);
            emissive.Box(new Vector3(b.Cx, topY - 1.2f, b.Cz),
                new Vector3(6f, 1.6f, 0.4f),
                TokaidoRoute.YawAt(b.Arc, 0f), sign);
        }
    }

    private static Color HashTint(float x, float z, float r, float g,
        float b)
    {
        float h = Math.Abs((float)Math.Sin(x * 12.9898f + z * 78.233f) *
            43758.5453f) % 1f;
        float f = 0.8f + h * 0.38f;
        return new Color(
            TokaidoRoute.Clamp01(r * f), TokaidoRoute.Clamp01(g * f),
            TokaidoRoute.Clamp01(b * f), 1f);
    }

    private static Color SignColor(float x, float z)
    {
        int h = (int)(Math.Abs(x * 7f + z * 13f)) % 5;
        switch (h)
        {
            case 0: return new Color(0.9f, 0.25f, 0.2f, 1f);
            case 1: return new Color(0.2f, 0.45f, 0.9f, 1f);
            case 2: return new Color(0.95f, 0.75f, 0.2f, 1f);
            case 3: return new Color(0.25f, 0.75f, 0.45f, 1f);
            default: return new Color(0.95f, 0.95f, 0.95f, 1f);
        }
    }
}
