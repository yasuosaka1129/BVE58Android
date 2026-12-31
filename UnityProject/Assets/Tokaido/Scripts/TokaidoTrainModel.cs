using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEngine;

// Loader for the user's Blender train models (223 / 225 / 521 AK04 /
// 521 G30), converted offline: decimated, material colours baked to
// vertex colours, textures packed into one atlas per formation, then
// quantised + gzipped + Base64 into a TextAsset under Resources so the
// snapshot push stays inside its UTF-8 / 16 MiB limit. The Blender
// "switch" empty mechanisms are reproduced from the driver expressions:
// doors slide, wheelsets rotate with distance, the pantograph linkage
// and cab levers / needles interpolate between poses evaluated from
// the original driver formulas at their parameter extremes.
public static class TokaidoTrainModel
{
    // vehicle kind -> asset id (null = procedural model)
    public static string AssetIdForKind(int kind)
    {
        switch (kind)
        {
            case 0: return "225";
            case 4: return "223";
            case 5: return "221";
            case 22: return "521ak";
            case 23: return "521g30";
            case 24: return "223-2000";
            case 25: return "103mori";   // orange (ex-loop line)
            case 26: return "103hine";   // sky blue
            case 27: return "103nara";   // uguisu green
            case 28: return "103miha";   // canary yellow
            case 29: return "14kei";     // JNR livery coaches
            case 30: return "14kei-naniwa";
            case 32: return "223-2500";  // v1.7 Kansai/Kishu-ji rapid
            case 33: return "223-6000";  // v1.7 cab cars + 2000 middles
            case 34: return "14kei-sleeper"; // v1.7 14/15 sleeper
            case 35: return "14kei-ml";      // v1.7 ML livery
            default: return null;
        }
    }

    public static bool IsModelKind(int kind)
    {
        return AssetIdForKind(kind) != null;
    }

    public static int SetSizeForKind(int kind)
    {
        if (kind == 22 || kind == 23) return 2;
        if (kind == 0 || kind == 4) return 4;
        if (kind == 5) return 6;          // 221 structure pack set
        if (kind == 24) return 8;         // 223-2000 structure pack
        if (kind >= 25 && kind <= 28) return 5;  // 103 + trailer (v1.7)
        if (kind == 29 || kind == 30) return 4;  // 14-series coaches
        if (kind == 32) return 8;         // 223-2500 (v1.7)
        if (kind == 33) return 4;         // 223-6000 (v1.7)
        if (kind == 34 || kind == 35) return 4; // 14 sleeper / ML
        return 0;
    }

    // Structure-pack trains have no modelled cab interior; the game
    // uses the procedural cab desk for them instead of the model eye.
    public static bool HasModelledCab(int kind)
    {
        return kind == 0 || kind == 4 || kind == 22 || kind == 23;
    }

    private sealed class Group
    {
        public string Name;
        public string Cat;
        public bool Glass;
        public int Anim; // 0 none 1 door 2 bogie 3 wheel 4 pose
        public Vector3 Pivot;
        public float Slide;
        public string Param;
        public float ParamMin, ParamMax;
        public Vector3 PoseAPos, PoseBPos;
        public Quaternion PoseAQuat, PoseBQuat;
        public Mesh Mesh;
        // Raw geometry, kept only for structure-pack assets so chunk
        // scenery can bake pack objects into one mesh per atlas
        // (v1.7). Train formations do not retain these arrays.
        public Vector3[] RawVerts;
        public Vector3[] RawNormals;
        public Vector2[] RawUvs;
        public Color32[] RawColors;
        public int[] RawTris;
    }

    private sealed class CarModel
    {
        public string Name;
        public Vector3 Eye;
        public Vector3 Passenger;
        public readonly List<Group> Groups = new List<Group>();
    }

    private sealed class Formation
    {
        public string Id;
        public Texture2D Atlas;
        public Material Paint, Matte, Glass;
        public readonly List<CarModel> Cars = new List<CarModel>();
    }

    private static readonly Dictionary<string, Formation> Cache =
        new Dictionary<string, Formation>();

    public static Vector3 CabEyeForKind(int kind)
    {
        Formation f = Load(AssetIdForKind(kind));
        return f != null && f.Cars.Count > 0
            ? f.Cars[0].Eye : new Vector3(-0.55f, 2.8f, 8.4f);
    }

    public static Vector3 PassengerEyeForKind(int kind)
    {
        Formation f = Load(AssetIdForKind(kind));
        if (f == null || f.Cars.Count == 0)
            return new Vector3(0.55f, 2.35f, 2f);
        CarModel car = f.Cars[Math.Min(1, f.Cars.Count - 1)];
        return car.Passenger;
    }

    private static Formation Load(string id)
    {
        if (id == null) return null;
        Formation cached;
        if (Cache.TryGetValue(id, out cached)) return cached;
        TextAsset asset = Resources.Load<TextAsset>("TrainModels/" + id);
        if (asset == null)
        {
            Debug.LogError("Tokaido train model asset missing: " + id);
            Cache[id] = null;
            return null;
        }
        try
        {
            byte[] gz = Convert.FromBase64String(asset.text);
            byte[] raw;
            using (var ms = new MemoryStream(gz))
            using (var zip = new GZipStream(ms, CompressionMode.Decompress))
            using (var outMs = new MemoryStream())
            {
                zip.CopyTo(outMs);
                raw = outMs.ToArray();
            }
            Formation f = Parse(raw, id.StartsWith("structures"));
            f.Id = id;
            Cache[id] = f;
            return f;
        }
        catch (Exception e)
        {
            Debug.LogError("Tokaido train model load failed " + id +
                ": " + e.Message);
            Cache[id] = null;
            return null;
        }
    }

    private sealed class Reader
    {
        private readonly byte[] data;
        private int pos;
        public Reader(byte[] data) { this.data = data; }
        public string Str()
        {
            int len = U16();
            string s = Encoding.UTF8.GetString(data, pos, len);
            pos += len;
            return s;
        }
        public byte U8() { return data[pos++]; }
        public ushort U16()
        {
            ushort v = (ushort)(data[pos] | (data[pos + 1] << 8));
            pos += 2;
            return v;
        }
        public short I16() { return (short)U16(); }
        public sbyte I8() { return (sbyte)data[pos++]; }
        public uint U32()
        {
            uint v = (uint)(data[pos] | (data[pos + 1] << 8) |
                (data[pos + 2] << 16) | (data[pos + 3] << 24));
            pos += 4;
            return v;
        }
        public float F32()
        {
            float v = BitConverter.ToSingle(data, pos);
            pos += 4;
            return v;
        }
        public Vector3 Vec3() { return new Vector3(F32(), F32(), F32()); }
        public byte[] Bytes(int count)
        {
            var b = new byte[count];
            Array.Copy(data, pos, b, 0, count);
            pos += count;
            return b;
        }
    }

    private static Formation Parse(byte[] raw, bool keepRaw)
    {
        var r = new Reader(raw);
        string magic = r.Str();
        if (magic != "TOKAIDO-TRAIN-1")
            throw new InvalidDataException("bad magic " + magic);
        r.Str(); // formation id
        int atlasLen = (int)r.U32();
        byte[] atlasBytes = r.Bytes(atlasLen);
        var formation = new Formation();
        formation.Atlas = new Texture2D(2, 2, TextureFormat.RGBA32, true);
        ImageConversion.LoadImage(formation.Atlas, atlasBytes, false);
        formation.Atlas.wrapMode = TextureWrapMode.Clamp;
        // v1.9: pack facades looked coarse at grazing angles;
        // trilinear mips + full anisotropy keep windows readable
        // along the line without extra texture memory.
        formation.Atlas.filterMode = FilterMode.Trilinear;
        formation.Atlas.anisoLevel = 16;
        // v1.11 anti-blowout: paint gloss/specular lowered from the
        // v1.9 values that clipped white carbodies in daylight; the
        // shader soft knee and albedo cap do the rest.
        formation.Paint = MakeMaterial("Tokaido/TrainModel", formation.Atlas,
            0.52f, new Color(0.34f, 0.37f, 0.42f));
        formation.Matte = MakeMaterial("Tokaido/TrainModel", formation.Atlas,
            0.18f, new Color(0.2f, 0.22f, 0.25f));
        formation.Glass = MakeMaterial("Tokaido/TrainGlass", formation.Atlas,
            0.78f, new Color(0.42f, 0.48f, 0.55f));
        int carCount = (int)r.U32();
        for (int ci = 0; ci < carCount; ci++)
        {
            var car = new CarModel();
            car.Name = r.Str();
            car.Eye = r.Vec3();
            car.Passenger = r.Vec3();
            int groupCount = (int)r.U32();
            for (int gi = 0; gi < groupCount; gi++)
            {
                var g = new Group();
                g.Name = r.Str();
                g.Cat = r.Str();
                g.Glass = r.U8() != 0;
                g.Anim = r.U8();
                g.Pivot = r.Vec3();
                g.Slide = r.F32();
                g.Param = r.Str();
                g.ParamMin = r.F32();
                g.ParamMax = r.F32();
                g.PoseAPos = r.Vec3();
                g.PoseAQuat = new Quaternion(r.F32(), r.F32(), r.F32(),
                    r.F32());
                g.PoseBPos = r.Vec3();
                g.PoseBQuat = new Quaternion(r.F32(), r.F32(), r.F32(),
                    r.F32());
                int nv = (int)r.U32();
                int ni = (int)r.U32();
                Vector3 mn = r.Vec3();
                Vector3 mx = r.Vec3();
                var verts = new Vector3[nv];
                var normals = new Vector3[nv];
                var uvs = new Vector2[nv];
                var colors = new Color32[nv];
                for (int i = 0; i < nv; i++)
                {
                    float qx = (r.I16() + 32768) / 65535f;
                    float qy = (r.I16() + 32768) / 65535f;
                    float qz = (r.I16() + 32768) / 65535f;
                    verts[i] = new Vector3(
                        mn.x + qx * (mx.x - mn.x),
                        mn.y + qy * (mx.y - mn.y),
                        mn.z + qz * (mx.z - mn.z));
                    float ox = r.I8() / 127f;
                    float oy = r.I8() / 127f;
                    normals[i] = OctDecode(ox, oy);
                    uvs[i] = new Vector2(r.U16() / 65535f,
                        r.U16() / 65535f);
                    colors[i] = new Color32(r.U8(), r.U8(), r.U8(), r.U8());
                }
                var tris = new int[ni * 3];
                for (int i = 0; i < ni; i++)
                {
                    tris[i * 3] = r.U16();
                    tris[i * 3 + 1] = r.U16();
                    tris[i * 3 + 2] = r.U16();
                }
                var mesh = new Mesh();
                mesh.name = car.Name + "/" + g.Name;
                if (nv > 65535)
                    mesh.indexFormat =
                        UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.vertices = verts;
                mesh.normals = normals;
                mesh.uv = uvs;
                mesh.colors32 = colors;
                mesh.triangles = tris;
                mesh.RecalculateBounds();
                g.Mesh = mesh;
                if (keepRaw)
                {
                    g.RawVerts = verts;
                    g.RawNormals = normals;
                    g.RawUvs = uvs;
                    g.RawColors = colors;
                    g.RawTris = tris;
                }
                car.Groups.Add(g);
            }
            formation.Cars.Add(car);
        }
        return formation;
    }

    private static Vector3 OctDecode(float ox, float oy)
    {
        float z = 1f - Math.Abs(ox) - Math.Abs(oy);
        float x = ox, y = oy;
        if (z < 0f)
        {
            x = (1f - Math.Abs(oy)) * (ox >= 0f ? 1f : -1f);
            y = (1f - Math.Abs(ox)) * (oy >= 0f ? 1f : -1f);
        }
        var v = new Vector3(x, y, z);
        return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.up;
    }

    // Time-of-day emission for pack models (v1.7): vertex alpha is
    // the Blender emission factor; _NightWindowScale drives the
    // shader's dark-window mask so pack building windows light up
    // at night even though their vertex alpha is 0.
    private static float emissionScale = 0.55f;
    private static float nightWindowScale = 0f;

    public static void SetNightEmission(float emission, float windows)
    {
        emissionScale = emission;
        nightWindowScale = windows;
        foreach (Formation f in Cache.Values)
        {
            if (f == null) continue;
            Material[] mats = { f.Paint, f.Matte, f.Glass };
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                if (mats[i].HasProperty("_EmissionScale"))
                    mats[i].SetFloat("_EmissionScale", emission);
                if (mats[i].HasProperty("_NightWindowScale"))
                    mats[i].SetFloat("_NightWindowScale", windows);
            }
        }
    }

    private static Material MakeMaterial(string shaderName, Texture2D atlas,
        float gloss, Color spec)
    {
        Shader shader = Shader.Find(shaderName);
        if (shader == null) shader = Shader.Find("Standard");
        var m = new Material(shader);
        m.mainTexture = atlas;
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", gloss);
        if (m.HasProperty("_SpecColor")) m.SetColor("_SpecColor", spec);
        if (m.HasProperty("_EmissionScale"))
            m.SetFloat("_EmissionScale", emissionScale);
        if (m.HasProperty("_NightWindowScale"))
            m.SetFloat("_NightWindowScale", nightWindowScale);
        return m;
    }

    // Build one car. detailed=false uses the merged exterior LOD group
    // (opposing / parked trains); detailed=true builds every group with
    // its mechanism pivots (player train).
    public static Transform BuildCar(Transform parent, int kind,
        int carIndexInSet, bool detailed, bool showInterior)
    {
        Formation f = Load(AssetIdForKind(kind));
        if (f == null || f.Cars.Count == 0) return null;
        CarModel car = f.Cars[carIndexInSet % f.Cars.Count];
        var root = new GameObject(car.Name);
        root.transform.SetParent(parent, false);
        var anim = root.AddComponent<TokaidoTrainCarAnim>();
        var bogiePivots = new List<Transform>();
        foreach (Group g in car.Groups)
        {
            bool isLod = g.Cat == "lod";
            if (detailed == isLod) continue;
            if (!detailed && g.Cat != "lod") continue;
            bool interior = g.Cat == "interior" || g.Cat == "cab" ||
                g.Cat == "lever";
            var go = new GameObject(g.Name);
            go.transform.SetParent(root.transform, false);
            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = g.Mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = g.Glass ? f.Glass
                : (g.Cat == "body" || g.Cat == "door" ||
                   g.Cat == "pantograph" || g.Cat == "lod")
                    ? f.Paint : f.Matte;
            renderer.shadowCastingMode = interior
                ? UnityEngine.Rendering.ShadowCastingMode.Off
                : UnityEngine.Rendering.ShadowCastingMode.On;
            renderer.receiveShadows = !g.Glass;
            if (interior && !showInterior)
                renderer.enabled = false;
            anim.RegisterRenderer(g.Cat, renderer, interior && showInterior);
            if (!detailed) continue;
            switch (g.Anim)
            {
                case 1: // door leaf group slides along local Z
                    anim.AddDoor(go.transform, g.Slide);
                    break;
                case 2: // bogie pivot (yaw on curves)
                    go.transform.localPosition = g.Pivot;
                    anim.AddBogie(go.transform, g.Pivot.z);
                    bogiePivots.Add(go.transform);
                    break;
                case 3: // wheelset (parented under nearest bogie later)
                    go.transform.localPosition = g.Pivot;
                    anim.AddWheel(go.transform, g.ParamMin);
                    break;
                case 4: // pose-lerped part (pantograph linkage, levers)
                    anim.AddPose(go.transform, g.Param, g.ParamMin,
                        g.ParamMax, g.PoseAPos, g.PoseAQuat,
                        g.PoseBPos, g.PoseBQuat);
                    break;
            }
        }
        anim.FinishSetup();
        return root.transform;
    }

    // ---- structure-pack scenery (v1.7) ----
    // Objects live in structures.txt (26) and structures2.txt (90).
    // Origin is XZ-centred; buildings/cars/road sit on y=0, bridges
    // have the railhead at y=0 and run along local Z. Cars: plain
    // variants face -Z, "b" variants face +Z.
    private static readonly string[] StructureAssetIds =
        { "structures", "structures2" };

    public sealed class StructureInfo
    {
        public string Name;
        public string AssetId;
        public Vector3 Min;
        public Vector3 Max;
        public int Triangles;
        public Vector3 Size { get { return Max - Min; } }
    }

    private static CarModel FindStructure(string name, out Formation f)
    {
        for (int a = 0; a < StructureAssetIds.Length; a++)
        {
            f = Load(StructureAssetIds[a]);
            if (f == null) continue;
            for (int i = 0; i < f.Cars.Count; i++)
                if (f.Cars[i].Name == name) return f.Cars[i];
        }
        f = null;
        return null;
    }

    public static bool TryGetStructure(string name, out StructureInfo info)
    {
        Formation f;
        CarModel found = FindStructure(name, out f);
        info = null;
        if (found == null) return false;
        info = new StructureInfo
        {
            Name = name,
            AssetId = f.Id,
            Min = new Vector3(float.MaxValue, float.MaxValue,
                float.MaxValue),
            Max = new Vector3(float.MinValue, float.MinValue,
                float.MinValue),
            Triangles = 0
        };
        foreach (Group g in found.Groups)
        {
            if (g.Cat == "lod" || g.RawVerts == null) continue;
            info.Triangles += g.RawTris.Length / 3;
            for (int i = 0; i < g.RawVerts.Length; i++)
            {
                Vector3 v = g.RawVerts[i];
                info.Min = new Vector3(Math.Min(info.Min.x, v.x),
                    Math.Min(info.Min.y, v.y),
                    Math.Min(info.Min.z, v.z));
                info.Max = new Vector3(Math.Max(info.Max.x, v.x),
                    Math.Max(info.Max.y, v.y),
                    Math.Max(info.Max.z, v.z));
            }
        }
        return true;
    }

    // Place one structure-pack object as its own GameObject (moving
    // road cars). Static scenery should use StructureBatchBuilder.
    public static Transform CreateStructure(Transform parent, string name)
    {
        Formation f;
        CarModel found = FindStructure(name, out f);
        if (found == null) return null;
        var root = new GameObject(name);
        root.transform.SetParent(parent, false);
        foreach (Group g in found.Groups)
        {
            if (g.Cat == "lod") continue;
            var go = new GameObject(g.Name);
            go.transform.SetParent(root.transform, false);
            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = g.Mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = g.Glass ? f.Glass : f.Paint;
            renderer.shadowCastingMode =
                UnityEngine.Rendering.ShadowCastingMode.On;
            renderer.receiveShadows = true;
        }
        return root.transform;
    }

    public static bool PlaceStructure(Transform parent, string name,
        Vector3 position, float yawDeg, Vector3 scale)
    {
        Transform root = CreateStructure(parent, name);
        if (root == null) return false;
        root.localPosition = position;
        root.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
        root.localScale = scale;
        return true;
    }

    public static string[] StructureNames()
    {
        return StructureNames("structures");
    }

    public static string[] StructureNames(string assetId)
    {
        Formation f = Load(assetId);
        if (f == null) return new string[0];
        var names = new string[f.Cars.Count];
        for (int i = 0; i < f.Cars.Count; i++) names[i] = f.Cars[i].Name;
        return names;
    }

    public static string[] AllStructureNames()
    {
        var all = new List<string>();
        for (int a = 0; a < StructureAssetIds.Length; a++)
            all.AddRange(StructureNames(StructureAssetIds[a]));
        return all.ToArray();
    }

    // Bakes many pack objects into one mesh per atlas asset, so a
    // 400 m chunk with ~150 pack buildings costs ~2 draw calls
    // instead of one per building (v1.7 plan A). Tint multiplies
    // vertex RGB; tint alpha is a floor for the emission factor.
    public sealed class StructureBatchBuilder
    {
        private sealed class Batch
        {
            public readonly List<Vector3> Verts = new List<Vector3>();
            public readonly List<Vector3> Normals = new List<Vector3>();
            public readonly List<Vector2> Uvs = new List<Vector2>();
            public readonly List<Color> Colors = new List<Color>();
            public readonly List<int> Tris = new List<int>();
            public Material Material;
        }

        private readonly Dictionary<string, Batch> batches =
            new Dictionary<string, Batch>();
        public int Count { get; private set; }
        public int Triangles { get; private set; }
        public int Vertices { get; private set; }

        public int Add(string name, Vector3 position, float yawDeg,
            Vector3 scale, Color tint)
        {
            Formation f;
            CarModel found = FindStructure(name, out f);
            if (found == null) return 0;
            string assetId = f.Id;
            Batch batch;
            if (!batches.TryGetValue(assetId, out batch))
            {
                batch = new Batch { Material = f.Paint };
                batches[assetId] = batch;
            }
            double yr = yawDeg * Math.PI / 180.0;
            float cy = (float)Math.Cos(yr);
            float sy = (float)Math.Sin(yr);
            int added = 0;
            foreach (Group g in found.Groups)
            {
                if (g.Cat == "lod" || g.RawVerts == null) continue;
                int baseIndex = batch.Verts.Count;
                for (int i = 0; i < g.RawVerts.Length; i++)
                {
                    Vector3 v = g.RawVerts[i];
                    float lx = v.x * scale.x;
                    float lz = v.z * scale.z;
                    batch.Verts.Add(new Vector3(
                        position.x + lx * cy + lz * sy,
                        position.y + v.y * scale.y,
                        position.z - lx * sy + lz * cy));
                    Vector3 n = g.RawNormals[i];
                    float nx = n.x / Math.Max(0.05f, scale.x);
                    float ny = n.y / Math.Max(0.05f, scale.y);
                    float nz = n.z / Math.Max(0.05f, scale.z);
                    var rn = new Vector3(nx * cy + nz * sy, ny,
                        -nx * sy + nz * cy);
                    batch.Normals.Add(rn.sqrMagnitude > 0.0001f
                        ? rn.normalized : Vector3.up);
                    batch.Uvs.Add(g.RawUvs[i]);
                    Color32 c = g.RawColors[i];
                    batch.Colors.Add(new Color(
                        Math.Min(1f, c.r / 255f * tint.r),
                        Math.Min(1f, c.g / 255f * tint.g),
                        Math.Min(1f, c.b / 255f * tint.b),
                        Math.Max(c.a / 255f, tint.a)));
                }
                for (int i = 0; i < g.RawTris.Length; i++)
                    batch.Tris.Add(baseIndex + g.RawTris[i]);
                added += g.RawTris.Length / 3;
                Vertices += g.RawVerts.Length;
            }
            if (added > 0) Count++;
            Triangles += added;
            return added;
        }

        // ---- v1.8: pack-image prism buildings ----
        // Every building in the game must wear a structure-pack PNG.
        // Near buildings use the pack model itself; mid/far/background
        // buildings keep their real footprint prism but the walls are
        // textured with the facade image extracted from a pack
        // building (the UV rectangle of its largest textured vertical
        // face), tiled so windows stay at real size. The geometry is
        // baked into the same per-atlas batch, so the night-window
        // shader mask works exactly as on pack models.
        private sealed class FacadeRegion
        {
            public string AssetId;
            public float U0, V0, U1, V1;      // facade image rect
            public float WidthM, HeightM;     // metres the image spans
            public float RU0, RV0, RU1, RV1;  // roof image rect
            public int Floors;   // floors the facade image spans
            public bool Valid;
        }

        private static readonly Dictionary<string, FacadeRegion>
            FacadeCache = new Dictionary<string, FacadeRegion>();

        private static FacadeRegion FacadeFor(string name)
        {
            FacadeRegion cached;
            if (FacadeCache.TryGetValue(name, out cached)) return cached;
            var region = new FacadeRegion();
            Formation f;
            CarModel found = FindStructure(name, out f);
            if (found != null)
            {
                region.AssetId = f.Id;
                float bestScore = 0f;
                float bestRoofScore = 0f;
                foreach (Group g in found.Groups)
                {
                    if (g.Cat == "lod" || g.RawVerts == null) continue;
                    for (int t = 0; t + 2 < g.RawTris.Length; t += 3)
                    {
                        Vector3 p0 = g.RawVerts[g.RawTris[t]];
                        Vector3 p1 = g.RawVerts[g.RawTris[t + 1]];
                        Vector3 p2 = g.RawVerts[g.RawTris[t + 2]];
                        Vector3 e1 = p1 - p0, e2 = p2 - p0;
                        var cr = new Vector3(
                            e1.y * e2.z - e1.z * e2.y,
                            e1.z * e2.x - e1.x * e2.z,
                            e1.x * e2.y - e1.y * e2.x);
                        float area = cr.magnitude * 0.5f;
                        if (area < 6f) continue;
                        float ny = Math.Abs(cr.y) / (2f * area);
                        Vector2 a = g.RawUvs[g.RawTris[t]];
                        Vector2 b = g.RawUvs[g.RawTris[t + 1]];
                        Vector2 c = g.RawUvs[g.RawTris[t + 2]];
                        float u0 = Math.Min(a.x, Math.Min(b.x, c.x));
                        float u1 = Math.Max(a.x, Math.Max(b.x, c.x));
                        float v0 = Math.Min(a.y, Math.Min(b.y, c.y));
                        float v1 = Math.Max(a.y, Math.Max(b.y, c.y));
                        float du = u1 - u0, dv = v1 - v0;
                        if (du < 0.02f || dv < 0.02f) continue;
                        if (ny < 0.35f)
                        {
                            float score = area * du * dv;
                            if (score > bestScore)
                            {
                                bestScore = score;
                                region.U0 = u0; region.U1 = u1;
                                region.V0 = v0; region.V1 = v1;
                                float w = Math.Max(
                                    HorizDist(p0, p1),
                                    Math.Max(HorizDist(p1, p2),
                                        HorizDist(p2, p0)));
                                float h = Math.Max(p0.y,
                                    Math.Max(p1.y, p2.y)) -
                                    Math.Min(p0.y,
                                        Math.Min(p1.y, p2.y));
                                region.WidthM = Math.Max(4f, w);
                                region.HeightM = Math.Max(3f, h);
                                region.Valid = true;
                            }
                        }
                        else if (ny > 0.8f)
                        {
                            float score = area * du * dv;
                            if (score > bestRoofScore)
                            {
                                bestRoofScore = score;
                                region.RU0 = u0; region.RU1 = u1;
                                region.RV0 = v0; region.RV1 = v1;
                            }
                        }
                    }
                }
                if (region.Valid && bestRoofScore <= 0f)
                {
                    region.RU0 = region.U0; region.RU1 = region.U1;
                    region.RV0 = region.V0; region.RV1 = region.V1;
                }
            }
            if (region.Valid)
                region.Floors = Math.Max(1, Math.Min(20,
                    (int)Math.Round(region.HeightM / 3.1f)));
            FacadeCache[name] = region;
            return region;
        }

        private static float HorizDist(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        // True when the named pack building carries a real facade
        // image (some v1.5 conversions have point UVs = plain colour;
        // those must never be used for buildings, v1.8).
        public static bool HasPackFacade(string name)
        {
            return FacadeFor(name).Valid;
        }

        private Batch BatchFor(string assetId)
        {
            Batch batch;
            if (!batches.TryGetValue(assetId, out batch))
            {
                Formation f = Load(assetId);
                batch = new Batch
                {
                    Material = f != null ? f.Paint : null
                };
                batches[assetId] = batch;
            }
            return batch;
        }

        private void AddQuad(Batch batch, Vector3 a, Vector3 b,
            Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc,
            Vector2 ud, Vector3 normal, Color tint)
        {
            int baseIndex = batch.Verts.Count;
            batch.Verts.Add(a); batch.Verts.Add(b);
            batch.Verts.Add(c); batch.Verts.Add(d);
            for (int i = 0; i < 4; i++) batch.Normals.Add(normal);
            batch.Uvs.Add(ua); batch.Uvs.Add(ub);
            batch.Uvs.Add(uc); batch.Uvs.Add(ud);
            for (int i = 0; i < 4; i++) batch.Colors.Add(tint);
            batch.Tris.Add(baseIndex); batch.Tris.Add(baseIndex + 1);
            batch.Tris.Add(baseIndex + 2);
            batch.Tris.Add(baseIndex); batch.Tris.Add(baseIndex + 2);
            batch.Tris.Add(baseIndex + 3);
            Triangles += 2;
            Vertices += 4;
        }

        // Footprint prism wearing the named pack building's facade
        // image on every wall and its roof image on top (v1.9 shape
        // options: roofStyle 1 = gabled roof for houses, setback =
        // inset top floor, groundBand = distinct ground floor).
        // Facade tiling keeps windows at real size: narrow walls
        // crop the image instead of squashing a whole facade into
        // them, and low walls show the ground floors only.
        // Returns triangles added (0 = no usable facade image).
        public int AddPrismBuilding(string name, float[] xs, float[] zs,
            float baseY, float topY, Color tint,
            int roofStyle = 0, bool setback = false,
            bool groundBand = false)
        {
            FacadeRegion r = FacadeFor(name);
            if (!r.Valid || xs == null || xs.Length < 3) return 0;
            Batch batch = BatchFor(r.AssetId);
            if (batch.Material == null) return 0;
            int added = PrismBody(batch, r, xs, zs, baseY, topY, tint,
                roofStyle, setback, groundBand, 0);
            if (added > 0) Count++;
            return added;
        }

        private int PrismBody(Batch batch, FacadeRegion r,
            float[] xs, float[] zs, float baseY, float topY,
            Color tint, int roofStyle, bool setback, bool groundBand,
            int depth)
        {
            int n = xs.Length;
            float signed = 0f;
            float cx = 0f, cz = 0f;
            float minX = float.MaxValue, maxX = float.MinValue;
            float minZ = float.MaxValue, maxZ = float.MinValue;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                signed += xs[i] * zs[j] - xs[j] * zs[i];
                cx += xs[i]; cz += zs[i];
                minX = Math.Min(minX, xs[i]);
                maxX = Math.Max(maxX, xs[i]);
                minZ = Math.Min(minZ, zs[i]);
                maxZ = Math.Max(maxZ, zs[i]);
            }
            cx /= n; cz /= n;
            float orient = signed >= 0f ? 1f : -1f;
            float height = Math.Max(1f, topY - baseY);
            float spanX = Math.Max(1f, maxX - minX);
            float spanZ = Math.Max(1f, maxZ - minZ);
            Color wallTint = new Color(tint.r, tint.g, tint.b, 0f);

            // Set-back top floor: main walls stop one floor below
            // the top, an inset prism finishes the building, and a
            // terrace ring (roof image) joins the two.
            if (setback && depth == 0 && height >= 15f)
            {
                float mainTop = topY - 3.1f;
                int setbackAdded = PrismBody(batch, r, xs, zs, baseY,
                    mainTop,
                    tint, 0, false, groundBand, 1);
                float inset = Math.Max(0.68f,
                    1f - 3.6f / Math.Min(spanX, spanZ));
                var ixs = new float[n];
                var izs = new float[n];
                for (int i = 0; i < n; i++)
                {
                    ixs[i] = cx + (xs[i] - cx) * inset;
                    izs[i] = cz + (zs[i] - cz) * inset;
                }
                // terrace ring at mainTop
                Color roofTint = new Color(tint.r * 0.82f,
                    tint.g * 0.82f, tint.b * 0.85f, 0f);
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    Vector3 a = new Vector3(xs[i], mainTop, zs[i]);
                    Vector3 b = new Vector3(xs[j], mainTop, zs[j]);
                    Vector3 c = new Vector3(ixs[j], mainTop, izs[j]);
                    Vector3 d = new Vector3(ixs[i], mainTop, izs[i]);
                    var ua = RoofUv(r, xs[i], zs[i], minX, minZ,
                        spanX, spanZ);
                    var ub = RoofUv(r, xs[j], zs[j], minX, minZ,
                        spanX, spanZ);
                    var uc = RoofUv(r, ixs[j], izs[j], minX, minZ,
                        spanX, spanZ);
                    var ud = RoofUv(r, ixs[i], izs[i], minX, minZ,
                        spanX, spanZ);
                    if (orient > 0f)
                        AddQuad(batch, a, b, c, d, ua, ub, uc, ud,
                            Vector3.up, roofTint);
                    else
                        AddQuad(batch, b, a, d, c, ub, ua, ud, uc,
                            Vector3.up, roofTint);
                    setbackAdded += 2;
                }
                setbackAdded += PrismBody(batch, r, ixs, izs, mainTop,
                    topY, tint, 0, false, false, 1);
                return setbackAdded;
            }

            // Gabled roof: walls stop below the ridge; each edge
            // rises to the ridge line along the longest edge.
            float wallTop = topY;
            float ridgeY = topY;
            float ux = 1f, uz = 0f;
            float uMin = 0f, uMax = 0f, vCentre = 0f;
            if (roofStyle == 1 && height > 4f)
            {
                float bestLen = 0f;
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    float dx = xs[j] - xs[i], dz = zs[j] - zs[i];
                    float len = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (len > bestLen)
                    {
                        bestLen = len;
                        ux = dx / len; uz = dz / len;
                    }
                }
                float vx = -uz, vz = ux;
                uMin = float.MaxValue; uMax = float.MinValue;
                float vMin = float.MaxValue, vMax = float.MinValue;
                for (int i = 0; i < n; i++)
                {
                    float pu = (xs[i] - cx) * ux + (zs[i] - cz) * uz;
                    float pv = (xs[i] - cx) * vx + (zs[i] - cz) * vz;
                    uMin = Math.Min(uMin, pu);
                    uMax = Math.Max(uMax, pu);
                    vMin = Math.Min(vMin, pv);
                    vMax = Math.Max(vMax, pv);
                }
                vCentre = (vMin + vMax) * 0.5f;
                float roofH = Math.Max(1.1f, Math.Min(3.0f,
                    (vMax - vMin) * 0.30f));
                roofH = Math.Min(roofH, height * 0.38f);
                wallTop = topY - roofH;
                ridgeY = topY;
            }

            // Vertical bands: [y0, y1, v0, v1] facade-image slices.
            var bands = new List<float[]>();
            float wallH = Math.Max(0.5f, wallTop - baseY);
            float fullV = r.V1 - r.V0;
            if (groundBand && wallH > 7.5f && r.Floors >= 2)
            {
                float groundH = 3.6f;
                float slice = fullV / r.Floors;
                bands.Add(new[] { baseY, baseY + groundH,
                    r.V0, r.V0 + slice });
                float upperH = wallH - groundH;
                float upperImageH = r.HeightM *
                    (r.Floors - 1f) / r.Floors;
                int rep = Math.Max(1, Math.Min(14,
                    (int)Math.Round(upperH / upperImageH)));
                for (int k = 0; k < rep; k++)
                    bands.Add(new[] {
                        baseY + groundH + upperH * k / rep,
                        baseY + groundH + upperH * (k + 1) / rep,
                        r.V0 + slice, r.V1 });
            }
            else
            {
                int rep = Math.Max(1, Math.Min(14,
                    (int)Math.Round(wallH / r.HeightM)));
                for (int k = 0; k < rep; k++)
                {
                    // Low building: crop to the ground floors of
                    // the image instead of squashing every floor.
                    float vTop = r.V1;
                    float bandH = wallH / rep;
                    if (rep == 1 && bandH < r.HeightM * 0.85f)
                        vTop = r.V0 + fullV *
                            Math.Max(0.25f, bandH / r.HeightM);
                    bands.Add(new[] {
                        baseY + wallH * k / rep,
                        baseY + wallH * (k + 1) / rep,
                        r.V0, vTop });
                }
            }
            // Parapet fascia band (roof image) on flat roofs.
            bool parapet = roofStyle == 0 && height >= 6f && depth <= 1;
            float parapetH = parapet ? 0.45f : 0f;

            int added = 0;
            float fullU = r.U1 - r.U0;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                float dx = xs[j] - xs[i], dz = zs[j] - zs[i];
                float len = (float)Math.Sqrt(dx * dx + dz * dz);
                if (len < 0.4f) continue;
                var normal = new Vector3(
                    orient * dz / len, 0f, -orient * dx / len);
                int repX = Math.Max(1, Math.Min(16,
                    (int)Math.Ceiling(len / r.WidthM)));
                float segSpan = fullU * len / r.WidthM / repX;
                if (segSpan > fullU) segSpan = fullU;
                float uStart = r.U0 + (fullU - segSpan) * 0.5f;
                float iu = fullU * 0.004f;
                for (int rx = 0; rx < repX; rx++)
                {
                    float t0 = (float)rx / repX;
                    float t1 = (float)(rx + 1) / repX;
                    float ax = xs[i] + dx * t0, az = zs[i] + dz * t0;
                    float bx = xs[i] + dx * t1, bz = zs[i] + dz * t1;
                    for (int bi = 0; bi < bands.Count; bi++)
                    {
                        float[] band = bands[bi];
                        float y0 = band[0];
                        float y1 = band[1];
                        if (bi == bands.Count - 1)
                            y1 -= parapetH;
                        if (y1 - y0 < 0.2f) continue;
                        float iv = (band[3] - band[2]) * 0.004f;
                        AddQuad(batch,
                            new Vector3(ax, y0, az),
                            new Vector3(bx, y0, bz),
                            new Vector3(bx, y1, bz),
                            new Vector3(ax, y1, az),
                            new Vector2(uStart + iu, band[2] + iv),
                            new Vector2(uStart + segSpan - iu,
                                band[2] + iv),
                            new Vector2(uStart + segSpan - iu,
                                band[3] - iv),
                            new Vector2(uStart + iu, band[3] - iv),
                            normal, wallTint);
                        added += 2;
                    }
                    if (parapet)
                    {
                        Color fascia = new Color(tint.r * 0.8f,
                            tint.g * 0.8f, tint.b * 0.83f, 0f);
                        AddQuad(batch,
                            new Vector3(ax, wallTop - parapetH, az),
                            new Vector3(bx, wallTop - parapetH, bz),
                            new Vector3(bx, wallTop, bz),
                            new Vector3(ax, wallTop, az),
                            new Vector2(r.RU0, r.RV0),
                            new Vector2(r.RU1, r.RV0),
                            new Vector2(r.RU1, r.RV1),
                            new Vector2(r.RU0, r.RV1),
                            normal, fascia);
                        added += 2;
                    }
                }
            }

            Color roofTint2 = new Color(
                tint.r * 0.82f, tint.g * 0.82f, tint.b * 0.85f, 0f);
            if (roofStyle == 1 && height > 4f)
            {
                float vx = -uz, vz = ux;
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    Vector3 a = new Vector3(xs[i], wallTop, zs[i]);
                    Vector3 b = new Vector3(xs[j], wallTop, zs[j]);
                    Vector3 ra = RidgePoint(xs[i], zs[i], cx, cz,
                        ux, uz, vx, vz, uMin, uMax, vCentre, ridgeY);
                    Vector3 rb = RidgePoint(xs[j], zs[j], cx, cz,
                        ux, uz, vx, vz, uMin, uMax, vCentre, ridgeY);
                    var ua = RoofUv(r, xs[i], zs[i], minX, minZ,
                        spanX, spanZ);
                    var ub = RoofUv(r, xs[j], zs[j], minX, minZ,
                        spanX, spanZ);
                    var urb = RoofUv(r, rb.x, rb.z, minX, minZ,
                        spanX, spanZ);
                    var ura = RoofUv(r, ra.x, ra.z, minX, minZ,
                        spanX, spanZ);
                    Vector3 e1 = b - a, e2 = ra - a;
                    var nrm = new Vector3(
                        e1.y * e2.z - e1.z * e2.y,
                        e1.z * e2.x - e1.x * e2.z,
                        e1.x * e2.y - e1.y * e2.x);
                    nrm = nrm.sqrMagnitude > 0.0001f
                        ? nrm.normalized : Vector3.up;
                    if (orient > 0f)
                        AddQuad(batch, a, b, rb, ra, ua, ub, urb, ura,
                            nrm, roofTint2);
                    else
                        AddQuad(batch, b, a, ra, rb, ub, ua, ura, urb,
                            nrm, roofTint2);
                    added += 2;
                }
                return added;
            }
            // Flat roof: fan from the centroid in the pack roof image.
            int roofBase = batch.Verts.Count;
            batch.Verts.Add(new Vector3(cx, topY, cz));
            batch.Normals.Add(Vector3.up);
            batch.Uvs.Add(new Vector2(
                (r.RU0 + r.RU1) * 0.5f, (r.RV0 + r.RV1) * 0.5f));
            batch.Colors.Add(roofTint2);
            for (int i = 0; i < n; i++)
            {
                batch.Verts.Add(new Vector3(xs[i], topY, zs[i]));
                batch.Normals.Add(Vector3.up);
                batch.Uvs.Add(RoofUv(r, xs[i], zs[i], minX, minZ,
                    spanX, spanZ));
                batch.Colors.Add(roofTint2);
            }
            for (int i = 0; i < n; i++)
            {
                int a = roofBase + 1 + i;
                int b = roofBase + 1 + (i + 1) % n;
                if (orient > 0f)
                {
                    batch.Tris.Add(roofBase);
                    batch.Tris.Add(b);
                    batch.Tris.Add(a);
                }
                else
                {
                    batch.Tris.Add(roofBase);
                    batch.Tris.Add(a);
                    batch.Tris.Add(b);
                }
                Triangles++;
                added++;
            }
            Vertices += n + 1;
            return added;
        }

        private static Vector2 RoofUv(FacadeRegion r, float x, float z,
            float minX, float minZ, float spanX, float spanZ)
        {
            return new Vector2(
                r.RU0 + (x - minX) / spanX * (r.RU1 - r.RU0),
                r.RV0 + (z - minZ) / spanZ * (r.RV1 - r.RV0));
        }

        private static Vector3 RidgePoint(float x, float z,
            float cx, float cz, float ux, float uz, float vx, float vz,
            float uMin, float uMax, float vCentre, float ridgeY)
        {
            float pu = (x - cx) * ux + (z - cz) * uz;
            float inset = Math.Min(1.2f, (uMax - uMin) * 0.08f);
            pu = Math.Max(uMin + inset, Math.Min(uMax - inset, pu));
            return new Vector3(
                cx + ux * pu + vx * vCentre, ridgeY,
                cz + uz * pu + vz * vCentre);
        }

        // Rectangular building (background skyline, station blocks,
        // depot sheds) wearing a pack facade image.
        public int AddBoxBuilding(string name, Vector3 centre,
            float width, float depth, float height, float yawDeg,
            Color tint, int roofStyle = 0, bool setback = false,
            bool groundBand = false)
        {
            double yr = yawDeg * Math.PI / 180.0;
            float cy = (float)Math.Cos(yr), sy = (float)Math.Sin(yr);
            float hw = width * 0.5f, hd = depth * 0.5f;
            float[] lx = { -hw, hw, hw, -hw };
            float[] lz = { -hd, -hd, hd, hd };
            var xs = new float[4];
            var zs = new float[4];
            for (int i = 0; i < 4; i++)
            {
                xs[i] = centre.x + lx[i] * cy + lz[i] * sy;
                zs[i] = centre.z - lx[i] * sy + lz[i] * cy;
            }
            return AddPrismBuilding(name, xs, zs, centre.y,
                centre.y + height, tint, roofStyle, setback,
                groundBand);
        }

        public GameObject[] Build(Transform parent, string namePrefix,
            bool castShadow)
        {
            var made = new List<GameObject>();
            foreach (KeyValuePair<string, Batch> pair in batches)
            {
                Batch batch = pair.Value;
                if (batch.Verts.Count == 0) continue;
                var mesh = new Mesh();
                mesh.name = namePrefix + "-" + pair.Key;
                if (batch.Verts.Count > 65535)
                    mesh.indexFormat =
                        UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(batch.Verts);
                mesh.SetNormals(batch.Normals);
                mesh.SetColors(batch.Colors);
                mesh.SetUVs(0, batch.Uvs);
                mesh.SetTriangles(batch.Tris, 0, true);
                mesh.RecalculateBounds();
                var go = new GameObject(mesh.name);
                go.transform.SetParent(parent, false);
                var filter = go.AddComponent<MeshFilter>();
                filter.sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = batch.Material;
                renderer.shadowCastingMode = castShadow
                    ? UnityEngine.Rendering.ShadowCastingMode.On
                    : UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = true;
                made.Add(go);
            }
            return made.ToArray();
        }
    }
}

// Per-car mechanism animation for Blender-model trains. Values mirror
// the Blender switch properties: ドア右/左 (0..1), パンタ (0..1),
// マスコン, ブレーキ, レバーサー, 速度, 走行距離 (wheel rotation).
public sealed class TokaidoTrainCarAnim : MonoBehaviour
{
    private sealed class DoorPart
    {
        public Transform T;
        public float Slide;
    }
    private sealed class BogiePart
    {
        public Transform T;
        public float Z;
    }
    private sealed class WheelPart
    {
        public Transform T;
        public float Radius;
        public Vector3 BasePos;
    }
    private sealed class PosePart
    {
        public Transform T;
        public string Param;
        public float Min, Max;
        public Vector3 PosA, PosB;
        public Quaternion QuatA, QuatB;
    }

    private sealed class RendererPart
    {
        public string Cat;
        public MeshRenderer Renderer;
        public bool InteriorShown;
    }
    private readonly List<RendererPart> renderers =
        new List<RendererPart>();

    public void RegisterRenderer(string cat, MeshRenderer renderer,
        bool interiorShown)
    {
        renderers.Add(new RendererPart
        {
            Cat = cat, Renderer = renderer,
            InteriorShown = interiorShown
        });
    }

    // View-dependent group visibility (v1.5 cab fix). From the
    // driver's seat the exterior shell is seen from inside: its
    // back faces are culled, so the front wall and window frame
    // fragment into floating white boxes (the v1.3 screenshot).
    // In cab view we hide the shell + saloon and keep the modelled
    // desk / levers; in passenger view we hide the shell + cab and
    // keep the saloon. Exterior views show everything as built.
    // mode: 0 cab, 1 passenger, 2 exterior/front.
    public void SetViewMode(int mode)
    {
        for (int i = 0; i < renderers.Count; i++)
        {
            RendererPart part = renderers[i];
            if (part.Renderer == null) continue;
            bool interior = part.Cat == "interior" || part.Cat == "cab" ||
                part.Cat == "lever";
            bool on;
            if (mode == 0)
                // v1.6: keep the body shell (front wall, window
                // pillars, side walls) - the train shader is
                // Cull Off so interior faces render; hiding it
                // left the cab open on the right (v1.5 screenshot)
                on = part.Cat != "interior";
            else if (mode == 1)
                on = part.Cat != "body" && part.Cat != "cab" &&
                    part.Cat != "lever";
            else
                on = !interior || part.InteriorShown;
            part.Renderer.enabled = on;
        }
    }

    private readonly List<DoorPart> doors = new List<DoorPart>();
    private readonly List<BogiePart> bogies = new List<BogiePart>();
    private readonly List<WheelPart> wheels = new List<WheelPart>();
    private readonly List<PosePart> poses = new List<PosePart>();

    public void AddDoor(Transform t, float slide)
    {
        doors.Add(new DoorPart { T = t, Slide = slide });
    }

    public void AddBogie(Transform t, float z)
    {
        bogies.Add(new BogiePart { T = t, Z = z });
    }

    public void AddWheel(Transform t, float radius)
    {
        wheels.Add(new WheelPart
        {
            T = t,
            Radius = radius > 0.1f ? radius : 0.43f,
            BasePos = t.localPosition
        });
    }

    public void AddPose(Transform t, string param, float min, float max,
        Vector3 posA, Quaternion quatA, Vector3 posB, Quaternion quatB)
    {
        poses.Add(new PosePart
        {
            T = t, Param = param, Min = min, Max = max,
            PosA = posA, QuatA = quatA, PosB = posB, QuatB = quatB
        });
    }

    public void FinishSetup()
    {
        SetDoors(0f);
        SetPantograph(1f);
        SetCab(0f, 8f, 1f, 0f);
    }

    public void SetDoors(float amount)
    {
        for (int i = 0; i < doors.Count; i++)
        {
            Vector3 p = doors[i].T.localPosition;
            p.z = doors[i].Slide * amount;
            doors[i].T.localPosition = p;
        }
    }

    public void SetPantograph(float amount)
    {
        ApplyPose("パンタ", amount);
    }

    public void SetCab(float power, float brake, float reverser,
        float speedKmh)
    {
        ApplyPose("マスコン", power);
        ApplyPose("ブレーキ", brake);
        ApplyPose("レバーサー", reverser);
        ApplyPose("速度", Math.Abs(speedKmh));
    }

    private void ApplyPose(string param, float value)
    {
        for (int i = 0; i < poses.Count; i++)
        {
            PosePart p = poses[i];
            if (p.Param != param) continue;
            float t = p.Max > p.Min
                ? Mathf.Clamp01((value - p.Min) / (p.Max - p.Min)) : 0f;
            p.T.localPosition = Vector3.Lerp(p.PosA, p.PosB, t);
            p.T.localRotation = Quaternion.Slerp(p.QuatA, p.QuatB, t);
        }
    }

    // Bogie yaw from curve curvature and wheelset rotation from the
    // car's route distance (the Blender 走行距離 driver: angle =
    // distance / tread radius).
    public void UpdateTrack(float centreS, float curvature, int direction)
    {
        for (int i = 0; i < bogies.Count; i++)
        {
            float yaw = -Mathf.Atan(curvature * bogies[i].Z) *
                Mathf.Rad2Deg * direction;
            bogies[i].T.localRotation = Quaternion.Euler(0f, yaw, 0f);
        }
        for (int i = 0; i < wheels.Count; i++)
        {
            float angle = centreS / wheels[i].Radius * Mathf.Rad2Deg;
            wheels[i].T.localRotation =
                Quaternion.Euler(angle * direction, 0f, 0f);
        }
    }
}
