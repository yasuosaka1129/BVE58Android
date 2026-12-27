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

    public static bool BuildChunkBuildings(TokaidoMeshBuilder matte,
        TokaidoMeshBuilder emissive, TokaidoMeshBuilder glass,
        float s0, float s1)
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
            float topY = baseY + b.Height;
            int region;
            Color tint;
            switch (b.Category)
            {
                case 1:
                    region = b.Height > 18f
                        ? TokaidoMeshBuilder.TexFacadeHome
                        : TokaidoMeshBuilder.TexFacadeHome;
                    tint = HashTint(b.Cx, b.Cz, 0.82f, 0.78f, 0.72f);
                    break;
                case 2:
                    region = TokaidoMeshBuilder.TexFacadeOffice;
                    tint = HashTint(b.Cx, b.Cz, 0.72f, 0.78f, 0.86f);
                    break;
                case 3:
                    region = TokaidoMeshBuilder.TexFacadeOffice;
                    tint = HashTint(b.Cx, b.Cz, 0.86f, 0.8f, 0.74f);
                    break;
                case 4:
                    region = TokaidoMeshBuilder.TexFacadeFactory;
                    tint = HashTint(b.Cx, b.Cz, 0.68f, 0.7f, 0.72f);
                    break;
                case 5:
                    region = TokaidoMeshBuilder.TexFacadeHome;
                    tint = HashTint(b.Cx, b.Cz, 0.85f, 0.8f, 0.7f);
                    break;
                case 6:
                    region = TokaidoMeshBuilder.TexFacadeOffice;
                    tint = new Color(0.9f, 0.92f, 0.94f, 1f);
                    break;
                case 7:
                    region = TokaidoMeshBuilder.TexFacadeHome;
                    tint = new Color(0.55f, 0.42f, 0.34f, 1f);
                    break;
                default:
                    region = b.Height > 25f
                        ? TokaidoMeshBuilder.TexFacadeOffice
                        : TokaidoMeshBuilder.TexFacadeHome;
                    tint = HashTint(b.Cx, b.Cz, 0.8f, 0.79f, 0.76f);
                    break;
            }
            int roofRegion = b.Height < 12f && b.Category == 1
                ? TokaidoMeshBuilder.TexRoof
                : TokaidoMeshBuilder.TexRoof;
            Color roof = b.Category == 1 && b.Height < 12f
                ? new Color(0.42f, 0.36f, 0.34f, 1f)
                : new Color(0.5f, 0.52f, 0.54f, 1f);
            matte.SetTexture(region, 0f);
            matte.Prism(b.Xs, b.Zs, baseY, topY, tint, roof, roofRegion);
            any = true;

            // Rooftop plant room / water tank on taller blocks, and a
            // sign band on commercial buildings near the line.
            if (b.Height > 20f)
            {
                matte.SetTexture(TokaidoMeshBuilder.TexMetalPanel);
                matte.Box(new Vector3(b.Cx, topY + 1.1f, b.Cz),
                    new Vector3(4f, 2.2f, 5f), 0f,
                    new Color(0.62f, 0.64f, 0.66f, 1f));
            }
            if (b.Category == 3 && b.Height > 12f &&
                Math.Abs(lat) < 90f)
            {
                emissive.SetTexture(TokaidoMeshBuilder.TexPlain);
                Color sign = SignColor(b.Cx, b.Cz);
                emissive.Box(new Vector3(b.Cx, topY - 1.2f, b.Cz),
                    new Vector3(6f, 1.6f, 0.4f),
                    TokaidoRoute.YawAt(b.Arc, 0f), sign);
            }
        }
        return any;
    }

    private static Color HashTint(float x, float z, float r, float g,
        float b)
    {
        float h = Math.Abs((float)Math.Sin(x * 12.9898f + z * 78.233f) *
            43758.5453f) % 1f;
        float f = 0.88f + h * 0.24f;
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
