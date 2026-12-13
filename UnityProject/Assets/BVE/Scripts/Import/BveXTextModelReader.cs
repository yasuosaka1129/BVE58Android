using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace BVE.Unity.Import
{
    [Serializable]
    public sealed class BveXMaterialData
    {
        public string Name;
        public Color Diffuse = Color.white;
        public float Power;
        public Color Specular = Color.black;
        public Color Emissive = Color.black;
        public string TextureFile;
    }

    [Serializable]
    public sealed class BveXMeshData
    {
        public string Name;
        public Vector3[] Vertices = new Vector3[0];
        public Vector2[] UV = new Vector2[0];
        public Vector3[] Normals = new Vector3[0];
        public int[][] SubmeshTriangles = new int[0][];
        public BveXMaterialData[] Materials = new BveXMaterialData[0];
    }

    [Serializable]
    public sealed class BveXModelData
    {
        public string SourcePath;
        public readonly List<BveXMeshData> Meshes = new List<BveXMeshData>();
        public readonly List<string> Diagnostics = new List<string>();
    }

    /// <summary>
    /// Reads the text-encoded DirectX .x mesh subset used by the supplied Osaka Monorail assets,
    /// including standard nested Frame / FrameTransformMatrix transforms.
    /// Binary/compressed .x, animation, skinning, and arbitrary custom templates are intentionally
    /// not interpreted by this reader.
    /// </summary>
    public static class BveXTextModelReader
    {
        private struct Token
        {
            public string Value;
            public int Start;
            public int End;
            public Token(string value, int start, int end)
            {
                Value = value;
                Start = start;
                End = end;
            }
        }

        private sealed class RawFace
        {
            public int[] Vertices;
        }

        private sealed class RawMesh
        {
            public string Name;
            public Vector3[] Vertices;
            public List<RawFace> Faces = new List<RawFace>();
            public Vector2[] UV;
            public Vector3[] Normals;
            public List<int[]> FaceNormalIndices;
            public int[] FaceMaterialIndices;
            public List<BveXMaterialData> Materials = new List<BveXMaterialData>();
        }

        private sealed class ModelCacheEntry
        {
            public BveXModelData Model;
            public long FileLength;
            public long LastWriteTicks;
            public long LastUse;
            public long VertexCount;
        }

        // Structure repeaters often instantiate the same rail, sleeper, pole and
        // platform model hundreds of times. Cache parsed CPU-side .x data, not Unity
        // Mesh objects, so each instance can still be independently deformed.
        private static readonly Dictionary<string, ModelCacheEntry> ModelCache =
            new Dictionary<string, ModelCacheEntry>(StringComparer.OrdinalIgnoreCase);
        private static long modelCacheClock;
        private static long modelCacheVertexCount;
        private const int MaximumCachedModels = 96;
        private const long MaximumCachedVertices = 350000;

        public static BveXModelData LoadCached(string path)
        {
            string fullPath;
            long fileLength;
            long lastWriteTicks;
            try
            {
                fullPath = Path.GetFullPath(path);
                var info = new FileInfo(fullPath);
                if (!info.Exists) return Load(path);
                fileLength = info.Length;
                lastWriteTicks = info.LastWriteTimeUtc.Ticks;
            }
            catch
            {
                return Load(path);
            }

            ModelCacheEntry cached;
            if (ModelCache.TryGetValue(fullPath, out cached) &&
                cached.FileLength == fileLength &&
                cached.LastWriteTicks == lastWriteTicks)
            {
                cached.LastUse = ++modelCacheClock;
                return cached.Model;
            }

            BveXModelData loaded = Load(fullPath);
            if (loaded == null || loaded.Meshes.Count == 0) return loaded;

            long vertices = 0;
            for (int i = 0; i < loaded.Meshes.Count; i++)
                if (loaded.Meshes[i] != null && loaded.Meshes[i].Vertices != null)
                    vertices += loaded.Meshes[i].Vertices.LongLength;

            // A single unusually large asset is still loadable, but is not retained
            // in the shared cache where it could evict the rest of a route's models.
            if (vertices <= 0 || vertices > MaximumCachedVertices) return loaded;

            if (ModelCache.TryGetValue(fullPath, out cached))
            {
                modelCacheVertexCount -= cached.VertexCount;
                ModelCache.Remove(fullPath);
            }

            ModelCache[fullPath] = new ModelCacheEntry {
                Model = loaded,
                FileLength = fileLength,
                LastWriteTicks = lastWriteTicks,
                LastUse = ++modelCacheClock,
                VertexCount = vertices
            };
            modelCacheVertexCount += vertices;
            TrimModelCache();
            return loaded;
        }

        private static void TrimModelCache()
        {
            while (ModelCache.Count > MaximumCachedModels ||
                modelCacheVertexCount > MaximumCachedVertices)
            {
                string oldestPath = null;
                long oldestUse = Int64.MaxValue;
                foreach (KeyValuePair<string, ModelCacheEntry> item in ModelCache)
                {
                    if (item.Value.LastUse < oldestUse)
                    {
                        oldestUse = item.Value.LastUse;
                        oldestPath = item.Key;
                    }
                }
                if (oldestPath == null) break;
                ModelCacheEntry removed = ModelCache[oldestPath];
                modelCacheVertexCount -= removed.VertexCount;
                ModelCache.Remove(oldestPath);
            }
        }

        public static BveXModelData Load(string path)
        {
            var result = new BveXModelData { SourcePath = path };
            if (String.IsNullOrEmpty(path) || !File.Exists(path))
            {
                result.Diagnostics.Add("X model file not found: " + path);
                return result;
            }

            string text;
            try { text = BveTextEncoding.ReadAllText(path); }
            catch (Exception ex)
            {
                result.Diagnostics.Add("Cannot read X model: " + ex.Message);
                return result;
            }

            string header = text.Length >= 16 ? text.Substring(0, 16) : text;
            if (!header.StartsWith("xof ", StringComparison.OrdinalIgnoreCase) ||
                header.IndexOf("txt", StringComparison.OrdinalIgnoreCase) < 0)
            {
                result.Diagnostics.Add("Only text-encoded DirectX .x files are supported by this reader.");
                return result;
            }

            List<Token> tokens = Tokenize(text, result.Diagnostics);
            ReadScope(tokens, 0, tokens.Count, Matrix4x4.identity, result, 0);

            if (result.Meshes.Count == 0)
                result.Diagnostics.Add("No supported Mesh objects were found in the text .x file.");
            return result;
        }

        // DirectX .x stores row-vector matrices in row-major text order, with
        // translation in the fourth row. Transpose once into Unity's column-vector
        // convention, then compose parent * local for nested Frame scopes.
        private static void ReadScope(List<Token> tokens, int start, int limit,
            Matrix4x4 parentTransform, BveXModelData result, int depth)
        {
            if (depth > 128)
            {
                result.Diagnostics.Add("Frame nesting limit exceeded; remaining X scope was skipped.");
                return;
            }

            Matrix4x4 accumulatedTransform = parentTransform;

            // Resolve this Frame's transform before visiting meshes so the file's
            // placement of FrameTransformMatrix does not change mesh results.
            for (int i = start; i < limit; i++)
            {
                if (EqualsToken(tokens[i], "FrameTransformMatrix") &&
                    !(i > 0 && EqualsToken(tokens[i - 1], "template")))
                {
                    int open = FindBlockOpen(tokens, i, limit);
                    int close = open >= 0 ? FindMatchingBrace(tokens, open) : -1;
                    if (open >= 0 && close >= 0 && close < limit)
                    {
                        Matrix4x4 local;
                        if (TryReadFrameTransform(tokens, open, close, out local))
                            accumulatedTransform = parentTransform * local;
                        else
                            result.Diagnostics.Add("Invalid FrameTransformMatrix near token " + i +
                                "; identity transform was used.");
                        i = close;
                        continue;
                    }
                }

                // Skip an entire nested/unknown block while looking only at the
                // immediate children of this scope.
                if (tokens[i].Value == "{")
                {
                    int close = FindMatchingBrace(tokens, i);
                    if (close > i && close < limit) i = close;
                }
            }

            for (int i = start; i < limit; i++)
            {
                if (EqualsToken(tokens[i], "Frame") &&
                    !(i > 0 && EqualsToken(tokens[i - 1], "template")))
                {
                    int open = FindBlockOpen(tokens, i, limit);
                    int close = open >= 0 ? FindMatchingBrace(tokens, open) : -1;
                    if (open >= 0 && close >= 0 && close < limit)
                    {
                        ReadScope(tokens, open + 1, close,
                            accumulatedTransform, result, depth + 1);
                        i = close;
                        continue;
                    }
                    result.Diagnostics.Add("Unclosed Frame block near token " + i);
                }
                else if (EqualsToken(tokens[i], "Mesh") &&
                    !(i > 0 && EqualsToken(tokens[i - 1], "template")))
                {
                    int open = FindBlockOpen(tokens, i, limit);
                    int close = open >= 0 ? FindMatchingBrace(tokens, open) : -1;
                    if (open >= 0 && close >= 0 && close < limit)
                    {
                        string meshName = open == i + 1 ? String.Empty : tokens[open - 1].Value;
                        RawMesh raw;
                        if (TryReadMesh(tokens, open, close, meshName, out raw))
                        {
                            BveXMeshData built = BuildUnityMesh(raw, result.Diagnostics);
                            if (built != null)
                            {
                                ApplyFrameTransform(built, accumulatedTransform,
                                    result.Diagnostics);
                                result.Meshes.Add(built);
                            }
                        }
                        else
                        {
                            result.Diagnostics.Add("Could not decode Mesh block: " +
                                (String.IsNullOrEmpty(meshName) ? "(unnamed)" : meshName));
                        }
                        i = close;
                        continue;
                    }
                    result.Diagnostics.Add("Unclosed Mesh block near token " + i);
                }

                if (tokens[i].Value == "{")
                {
                    int close = FindMatchingBrace(tokens, i);
                    if (close > i && close < limit) i = close;
                }
            }
        }

        private static int FindBlockOpen(List<Token> tokens, int keywordIndex, int limit)
        {
            int open = keywordIndex + 1;
            if (open < limit && tokens[open].Value != "{") open++;
            return open < limit && tokens[open].Value == "{" ? open : -1;
        }

        private static bool TryReadFrameTransform(List<Token> tokens, int open,
            int close, out Matrix4x4 unityMatrix)
        {
            unityMatrix = Matrix4x4.identity;
            int cursor = open + 1;
            var directXValues = new float[16];
            for (int i = 0; i < directXValues.Length; i++)
            {
                double value;
                if (!ReadDouble(tokens, ref cursor, close, out value) ||
                    Double.IsNaN(value) || Double.IsInfinity(value) ||
                    value > Single.MaxValue || value < -Single.MaxValue)
                    return false;
                directXValues[i] = (float)value;
            }

            var directXMatrix = Matrix4x4.zero;
            for (int row = 0; row < 4; row++)
                for (int column = 0; column < 4; column++)
                    directXMatrix[row, column] = directXValues[row * 4 + column];

            unityMatrix = directXMatrix.transpose;
            return true;
        }

        private static void ApplyFrameTransform(BveXMeshData mesh,
            Matrix4x4 transform, List<string> diagnostics)
        {
            if (mesh == null || mesh.Vertices == null) return;

            for (int i = 0; i < mesh.Vertices.Length; i++)
                mesh.Vertices[i] = transform.MultiplyPoint3x4(mesh.Vertices[i]);

            float determinant = transform.determinant;
            if (mesh.Normals != null && mesh.Normals.Length == mesh.Vertices.Length)
            {
                if (Mathf.Abs(determinant) > 1e-8f)
                {
                    Matrix4x4 normalMatrix = transform.inverse.transpose;
                    for (int i = 0; i < mesh.Normals.Length; i++)
                        mesh.Normals[i] = normalMatrix.MultiplyVector(mesh.Normals[i]).normalized;
                }
                else
                {
                    mesh.Normals = new Vector3[0];
                    diagnostics.Add("Mesh " + mesh.Name +
                        " has a singular FrameTransformMatrix; normals will be recalculated.");
                }
            }

            // A reflection reverses triangle orientation. Preserve the renderer's
            // existing DirectX-to-Unity winding conversion after applying the matrix.
            if (determinant < -1e-8f && mesh.SubmeshTriangles != null)
            {
                for (int submesh = 0; submesh < mesh.SubmeshTriangles.Length; submesh++)
                {
                    int[] triangles = mesh.SubmeshTriangles[submesh];
                    for (int i = 0; i + 2 < triangles.Length; i += 3)
                    {
                        int swap = triangles[i + 1];
                        triangles[i + 1] = triangles[i + 2];
                        triangles[i + 2] = swap;
                    }
                }
            }
        }

        private static bool TryReadMesh(List<Token> tokens, int open, int close,
            string name, out RawMesh mesh)
        {
            mesh = new RawMesh { Name = name };
            int cursor = open + 1;
            int vertexCount;
            if (!ReadInt(tokens, ref cursor, close, out vertexCount) ||
                vertexCount < 1 || vertexCount > 2000000) return false;

            mesh.Vertices = new Vector3[vertexCount];
            for (int i = 0; i < vertexCount; i++)
            {
                double x, y, z;
                if (!ReadDouble(tokens, ref cursor, close, out x) ||
                    !ReadDouble(tokens, ref cursor, close, out y) ||
                    !ReadDouble(tokens, ref cursor, close, out z)) return false;
                mesh.Vertices[i] = new Vector3((float)x, (float)y, (float)z);
            }

            int faceCount;
            if (!ReadInt(tokens, ref cursor, close, out faceCount) ||
                faceCount < 1 || faceCount > 2000000) return false;

            for (int f = 0; f < faceCount; f++)
            {
                int count;
                if (!ReadInt(tokens, ref cursor, close, out count) ||
                    count < 3 || count > 10000) return false;
                var face = new RawFace { Vertices = new int[count] };
                for (int v = 0; v < count; v++)
                {
                    if (!ReadInt(tokens, ref cursor, close, out face.Vertices[v])) return false;
                }
                mesh.Faces.Add(face);
            }

            ReadOptionalBlocks(tokens, cursor, close, mesh);
            return true;
        }

        private static void ReadOptionalBlocks(List<Token> tokens, int start, int close, RawMesh mesh)
        {
            for (int i = start; i < close; i++)
            {
                string type = tokens[i].Value;
                if (!IsOneOf(type, "MeshTextureCoords", "MeshNormals", "MeshMaterialList")) continue;
                int open = i + 1;
                if (open < close && tokens[open].Value != "{") open++;
                if (open >= close || tokens[open].Value != "{") continue;
                int end = FindMatchingBrace(tokens, open);
                if (end < 0 || end > close) continue;

                if (EqualsToken(tokens[i], "MeshTextureCoords"))
                    ReadTextureCoords(tokens, open, end, mesh);
                else if (EqualsToken(tokens[i], "MeshNormals"))
                    ReadNormals(tokens, open, end, mesh);
                else
                    ReadMaterials(tokens, open, end, mesh);
                i = end;
            }
        }

        private static void ReadTextureCoords(List<Token> tokens, int open, int close, RawMesh mesh)
        {
            int cursor = open + 1, count;
            if (!ReadInt(tokens, ref cursor, close, out count) || count < 0 || count > 2000000) return;
            var uv = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                double u, v;
                if (!ReadDouble(tokens, ref cursor, close, out u) ||
                    !ReadDouble(tokens, ref cursor, close, out v)) return;
                uv[i] = new Vector2((float)u, 1f - (float)v);
            }
            mesh.UV = uv;
        }

        private static void ReadNormals(List<Token> tokens, int open, int close, RawMesh mesh)
        {
            int cursor = open + 1, count;
            if (!ReadInt(tokens, ref cursor, close, out count) || count < 0 || count > 2000000) return;
            var normals = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                double x, y, z;
                if (!ReadDouble(tokens, ref cursor, close, out x) ||
                    !ReadDouble(tokens, ref cursor, close, out y) ||
                    !ReadDouble(tokens, ref cursor, close, out z)) return;
                normals[i] = new Vector3((float)x, (float)y, (float)z).normalized;
            }

            int faceCount;
            if (!ReadInt(tokens, ref cursor, close, out faceCount) ||
                faceCount < 0 || faceCount > 2000000) return;
            var faceNormals = new List<int[]>(faceCount);
            for (int f = 0; f < faceCount; f++)
            {
                int countForFace;
                if (!ReadInt(tokens, ref cursor, close, out countForFace) ||
                    countForFace < 0 || countForFace > 10000) return;
                var indices = new int[countForFace];
                for (int v = 0; v < countForFace; v++)
                    if (!ReadInt(tokens, ref cursor, close, out indices[v])) return;
                faceNormals.Add(indices);
            }
            mesh.Normals = normals;
            mesh.FaceNormalIndices = faceNormals;
        }

        private static void ReadMaterials(List<Token> tokens, int open, int close, RawMesh mesh)
        {
            int cursor = open + 1, materialCount, faceCount;
            if (!ReadInt(tokens, ref cursor, close, out materialCount) ||
                !ReadInt(tokens, ref cursor, close, out faceCount) ||
                materialCount < 0 || materialCount > 4096 ||
                faceCount < 0 || faceCount > 2000000) return;

            mesh.FaceMaterialIndices = new int[faceCount];
            for (int i = 0; i < faceCount; i++)
                if (!ReadInt(tokens, ref cursor, close, out mesh.FaceMaterialIndices[i])) return;

            for (int i = cursor; i < close && mesh.Materials.Count < materialCount; i++)
            {
                if (!EqualsToken(tokens[i], "Material")) continue;
                int blockOpen = i + 1;
                if (blockOpen < close && tokens[blockOpen].Value != "{") blockOpen++;
                if (blockOpen >= close || tokens[blockOpen].Value != "{") continue;
                int blockClose = FindMatchingBrace(tokens, blockOpen);
                if (blockClose < 0 || blockClose > close) continue;

                var material = ReadMaterial(tokens, blockOpen, blockClose);
                mesh.Materials.Add(material);
                i = blockClose;
            }

            if (mesh.Materials.Count == 0)
                mesh.Materials.Add(new BveXMaterialData { Name = "Default" });
        }

        private static BveXMaterialData ReadMaterial(List<Token> tokens, int open, int close)
        {
            int cursor = open + 1;
            double r, g, b, a, power, sr, sg, sb, er, eg, eb;
            var material = new BveXMaterialData { Name = "Material" };
            if (ReadDouble(tokens, ref cursor, close, out r) &&
                ReadDouble(tokens, ref cursor, close, out g) &&
                ReadDouble(tokens, ref cursor, close, out b) &&
                ReadDouble(tokens, ref cursor, close, out a))
                material.Diffuse = new Color((float)r, (float)g, (float)b, (float)a);
            if (ReadDouble(tokens, ref cursor, close, out power)) material.Power = (float)power;
            if (ReadDouble(tokens, ref cursor, close, out sr) &&
                ReadDouble(tokens, ref cursor, close, out sg) &&
                ReadDouble(tokens, ref cursor, close, out sb))
                material.Specular = new Color((float)sr, (float)sg, (float)sb, 1f);
            if (ReadDouble(tokens, ref cursor, close, out er) &&
                ReadDouble(tokens, ref cursor, close, out eg) &&
                ReadDouble(tokens, ref cursor, close, out eb))
                material.Emissive = new Color((float)er, (float)eg, (float)eb, 1f);

            for (int i = open + 1; i < close; i++)
            {
                if (!EqualsToken(tokens[i], "TextureFilename")) continue;
                int blockOpen = i + 1;
                if (blockOpen < close && tokens[blockOpen].Value != "{") blockOpen++;
                if (blockOpen < close && tokens[blockOpen].Value == "{" &&
                    blockOpen + 1 < close)
                {
                    material.TextureFile = tokens[blockOpen + 1].Value;
                    break;
                }
            }
            return material;
        }

        private static BveXMeshData BuildUnityMesh(RawMesh raw, List<string> diagnostics)
        {
            if (raw == null || raw.Vertices == null || raw.Faces.Count == 0) return null;
            int materialCount = Math.Max(1, raw.Materials.Count);
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var normals = new List<Vector3>();
            var submeshes = new List<int>[materialCount];
            for (int i = 0; i < materialCount; i++) submeshes[i] = new List<int>();

            for (int faceIndex = 0; faceIndex < raw.Faces.Count; faceIndex++)
            {
                int materialIndex = raw.FaceMaterialIndices != null &&
                    faceIndex < raw.FaceMaterialIndices.Length
                    ? raw.FaceMaterialIndices[faceIndex] : 0;
                if (materialIndex < 0 || materialIndex >= materialCount) materialIndex = 0;

                int[] face = raw.Faces[faceIndex].Vertices;
                int baseVertex = vertices.Count;
                for (int corner = 0; corner < face.Length; corner++)
                {
                    int sourceIndex = face[corner];
                    if (sourceIndex < 0 || sourceIndex >= raw.Vertices.Length)
                    {
                        diagnostics.Add("Mesh " + raw.Name + " contains an out-of-range vertex index.");
                        return null;
                    }
                    vertices.Add(raw.Vertices[sourceIndex]);
                    uv.Add(raw.UV != null && sourceIndex < raw.UV.Length
                        ? raw.UV[sourceIndex] : Vector2.zero);

                    int normalIndex = -1;
                    if (raw.FaceNormalIndices != null && faceIndex < raw.FaceNormalIndices.Count &&
                        corner < raw.FaceNormalIndices[faceIndex].Length)
                        normalIndex = raw.FaceNormalIndices[faceIndex][corner];
                    if (raw.Normals != null && normalIndex >= 0 && normalIndex < raw.Normals.Length)
                        normals.Add(raw.Normals[normalIndex]);
                    else
                        normals.Add(Vector3.zero);
                }

                List<int> faceTriangles;
                if (TryTriangulateFace(raw.Vertices, face, out faceTriangles))
                {
                    // Keep the same winding conversion as the previous fan triangulator.
                    for (int triangle = 0; triangle < faceTriangles.Count; triangle += 3)
                    {
                        submeshes[materialIndex].Add(baseVertex + faceTriangles[triangle]);
                        submeshes[materialIndex].Add(baseVertex + faceTriangles[triangle + 2]);
                        submeshes[materialIndex].Add(baseVertex + faceTriangles[triangle + 1]);
                    }
                }
                else
                {
                    diagnostics.Add("Mesh " + raw.Name + " contains a polygon that could not be ear-clipped; using fan fallback.");
                    for (int corner = 1; corner < face.Length - 1; corner++)
                    {
                        submeshes[materialIndex].Add(baseVertex);
                        submeshes[materialIndex].Add(baseVertex + corner + 1);
                        submeshes[materialIndex].Add(baseVertex + corner);
                    }
                }
            }

            bool hasNormals = normals.Count == vertices.Count;
            if (hasNormals)
            {
                for (int i = 0; i < normals.Count; i++)
                    if (normals[i].sqrMagnitude < 1e-8f) { hasNormals = false; break; }
            }

            var output = new BveXMeshData {
                Name = String.IsNullOrEmpty(raw.Name) ? "X Mesh" : raw.Name,
                Vertices = vertices.ToArray(),
                UV = uv.ToArray(),
                Normals = hasNormals ? normals.ToArray() : new Vector3[0],
                Materials = raw.Materials.ToArray(),
                SubmeshTriangles = new int[materialCount][]
            };
            for (int i = 0; i < materialCount; i++)
                output.SubmeshTriangles[i] = submeshes[i].ToArray();
            return output;
        }

        // Triangulates a simple polygon using ear clipping. Returned indices address the
        // face's corner list (not the source vertex array), preserving per-corner UVs/normals.
        private static bool TryTriangulateFace(Vector3[] sourceVertices, int[] face, out List<int> triangles)
        {
            triangles = new List<int>();
            if (sourceVertices == null || face == null || face.Length < 3) return false;
            if (face.Length == 3)
            {
                triangles.Add(0); triangles.Add(1); triangles.Add(2);
                return true;
            }

            Vector3 normal = Vector3.zero;
            for (int i = 0; i < face.Length; i++)
            {
                Vector3 a = sourceVertices[face[i]];
                Vector3 b = sourceVertices[face[(i + 1) % face.Length]];
                normal.x += (a.y - b.y) * (a.z + b.z);
                normal.y += (a.z - b.z) * (a.x + b.x);
                normal.z += (a.x - b.x) * (a.y + b.y);
            }
            if (normal.sqrMagnitude < 1e-12f) return false;

            Vector3 abs = new Vector3(Mathf.Abs(normal.x), Mathf.Abs(normal.y), Mathf.Abs(normal.z));
            int dropAxis = abs.x >= abs.y && abs.x >= abs.z ? 0 : (abs.y >= abs.z ? 1 : 2);
            var projected = new Vector2[face.Length];
            float minX = Single.PositiveInfinity, minY = Single.PositiveInfinity;
            float maxX = Single.NegativeInfinity, maxY = Single.NegativeInfinity;
            for (int i = 0; i < face.Length; i++)
            {
                Vector3 p = sourceVertices[face[i]];
                Vector2 q = dropAxis == 0 ? new Vector2(p.y, p.z) :
                    (dropAxis == 1 ? new Vector2(p.x, p.z) : new Vector2(p.x, p.y));
                projected[i] = q;
                minX = Mathf.Min(minX, q.x); minY = Mathf.Min(minY, q.y);
                maxX = Mathf.Max(maxX, q.x); maxY = Mathf.Max(maxY, q.y);
            }

            float scale = Mathf.Max(maxX - minX, maxY - minY, 1f);
            float epsilon = scale * scale * 1e-7f;
            float signedArea = 0f;
            for (int i = 0; i < projected.Length; i++)
            {
                Vector2 a = projected[i], b = projected[(i + 1) % projected.Length];
                signedArea += a.x * b.y - b.x * a.y;
            }
            if (Mathf.Abs(signedArea) <= epsilon) return false;
            float winding = signedArea > 0f ? 1f : -1f;

            var remaining = new List<int>(face.Length);
            for (int i = 0; i < face.Length; i++) remaining.Add(i);
            int guard = face.Length * face.Length;
            while (remaining.Count > 3 && guard-- > 0)
            {
                bool clipped = false;
                for (int i = 0; i < remaining.Count; i++)
                {
                    int previous = remaining[(i + remaining.Count - 1) % remaining.Count];
                    int current = remaining[i];
                    int next = remaining[(i + 1) % remaining.Count];
                    float cross = Cross(projected[current] - projected[previous],
                        projected[next] - projected[current]) * winding;
                    if (cross <= epsilon) continue;

                    bool containsPoint = false;
                    for (int p = 0; p < remaining.Count; p++)
                    {
                        int candidate = remaining[p];
                        if (candidate == previous || candidate == current || candidate == next) continue;
                        if (PointInTriangle(projected[candidate], projected[previous],
                            projected[current], projected[next], winding, epsilon))
                        {
                            containsPoint = true;
                            break;
                        }
                    }
                    if (containsPoint) continue;

                    triangles.Add(previous);
                    triangles.Add(current);
                    triangles.Add(next);
                    remaining.RemoveAt(i);
                    clipped = true;
                    break;
                }
                if (!clipped) return false;
            }

            if (remaining.Count != 3) return false;
            triangles.Add(remaining[0]);
            triangles.Add(remaining[1]);
            triangles.Add(remaining[2]);
            return true;
        }

        private static float Cross(Vector2 a, Vector2 b)
        {
            return a.x * b.y - a.y * b.x;
        }

        private static bool PointInTriangle(Vector2 point, Vector2 a, Vector2 b, Vector2 c,
            float winding, float epsilon)
        {
            float ab = Cross(b - a, point - a) * winding;
            float bc = Cross(c - b, point - b) * winding;
            float ca = Cross(a - c, point - c) * winding;
            return ab >= -epsilon && bc >= -epsilon && ca >= -epsilon;
        }

        private static List<Token> Tokenize(string source, List<string> diagnostics)
        {
            var result = new List<Token>();
            int i = 0;
            while (i < source.Length)
            {
                char c = source[i];
                if (Char.IsWhiteSpace(c)) { i++; continue; }
                if (c == '/' && i + 1 < source.Length && source[i + 1] == '/')
                {
                    i += 2;
                    while (i < source.Length && source[i] != '\n') i++;
                    continue;
                }
                if (c == '/' && i + 1 < source.Length && source[i + 1] == '*')
                {
                    int endComment = source.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    if (endComment < 0) { diagnostics.Add("Unclosed block comment in .x file."); break; }
                    i = endComment + 2;
                    continue;
                }
                int start = i;
                if (c == '"')
                {
                    i++;
                    var value = new StringBuilder();
                    while (i < source.Length && source[i] != '"')
                    {
                        if (source[i] == '\\' && i + 1 < source.Length) i++;
                        value.Append(source[i++]);
                    }
                    if (i < source.Length) i++;
                    result.Add(new Token(value.ToString(), start, i));
                    continue;
                }
                if ("{};,<>".IndexOf(c) >= 0)
                {
                    result.Add(new Token(c.ToString(), i, i + 1));
                    i++;
                    continue;
                }

                i++;
                while (i < source.Length && !Char.IsWhiteSpace(source[i]) &&
                    "{};,<>\"".IndexOf(source[i]) < 0)
                {
                    if (source[i] == '/' && i + 1 < source.Length &&
                        (source[i + 1] == '/' || source[i + 1] == '*')) break;
                    i++;
                }
                result.Add(new Token(source.Substring(start, i - start), start, i));
            }
            return result;
        }

        private static int FindMatchingBrace(List<Token> tokens, int open)
        {
            int depth = 0;
            for (int i = open; i < tokens.Count; i++)
            {
                if (tokens[i].Value == "{") depth++;
                else if (tokens[i].Value == "}" && --depth == 0) return i;
            }
            return -1;
        }

        private static bool ReadInt(List<Token> tokens, ref int cursor, int limit, out int value)
        {
            double number;
            if (!ReadDouble(tokens, ref cursor, limit, out number) ||
                number < 0 || number > Int32.MaxValue ||
                Math.Abs(number - Math.Round(number)) > 1e-6)
            {
                value = 0;
                return false;
            }
            value = (int)Math.Round(number);
            return true;
        }

        private static bool ReadDouble(List<Token> tokens, ref int cursor, int limit, out double value)
        {
            value = 0.0;
            while (cursor < limit && IsSeparator(tokens[cursor].Value)) cursor++;
            if (cursor >= limit ||
                !Double.TryParse(tokens[cursor].Value, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out value)) return false;
            cursor++;
            while (cursor < limit && IsSeparator(tokens[cursor].Value)) cursor++;
            return true;
        }

        private static bool IsSeparator(string value)
        {
            return value == ";" || value == ",";
        }

        private static bool EqualsToken(Token token, string value)
        {
            return String.Equals(token.Value, value, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsOneOf(string value, params string[] choices)
        {
            foreach (string choice in choices)
                if (String.Equals(value, choice, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

    }
}
