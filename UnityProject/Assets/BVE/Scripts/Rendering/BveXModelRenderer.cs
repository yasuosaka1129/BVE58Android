using System;
using System.Collections.Generic;
using System.IO;
using BVE.Unity.Import;
using UnityEngine;
using UnityEngine.Rendering;

namespace BVE.Unity.Rendering
{
    /// <summary>
    /// Loads supported text .x meshes into child GameObjects.
    /// Supports text .x meshes and the DXT1/DXT5 DDS textures referenced by their materials.
    /// </summary>
    public sealed class BveXModelRenderer : MonoBehaviour
    {
        [SerializeField] private bool useUnlitFallback;
        [SerializeField] private bool logDiagnostics = true;

        private readonly List<Mesh> generatedMeshes = new List<Mesh>();
        private readonly List<Material> generatedMaterials = new List<Material>();
        private readonly List<GameObject> generatedObjects = new List<GameObject>();
        private readonly List<string> acquiredTexturePaths = new List<string>();

        public bool LoadModel(string modelPath)
        {
            ClearGenerated();
            BveXModelData model = BveXTextModelReader.LoadCached(modelPath);
            if (logDiagnostics)
            {
                foreach (string diagnostic in model.Diagnostics)
                    Debug.LogWarning("[BVE .x] " + diagnostic, this);
            }
            if (model.Meshes.Count == 0) return false;
            string modelDirectory = Path.GetDirectoryName(Path.GetFullPath(modelPath));

            for (int i = 0; i < model.Meshes.Count; i++)
            {
                BveXMeshData source = model.Meshes[i];
                var mesh = new Mesh {
                    name = string.IsNullOrEmpty(source.Name) ? "BVE X Mesh " + i : source.Name
                };
                if (source.Vertices.Length > 65535) mesh.indexFormat = IndexFormat.UInt32;
                mesh.vertices = source.Vertices;
                if (source.UV != null && source.UV.Length == source.Vertices.Length)
                    mesh.uv = source.UV;
                if (source.Normals != null && source.Normals.Length == source.Vertices.Length)
                    mesh.normals = source.Normals;

                mesh.subMeshCount = source.SubmeshTriangles.Length;
                for (int sub = 0; sub < source.SubmeshTriangles.Length; sub++)
                    mesh.SetTriangles(source.SubmeshTriangles[sub], sub, false);
                if (mesh.normals == null || mesh.normals.Length != mesh.vertexCount)
                    mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                generatedMeshes.Add(mesh);

                var child = new GameObject(mesh.name);
                child.transform.SetParent(transform, false);
                var filter = child.AddComponent<MeshFilter>();
                var renderer = child.AddComponent<MeshRenderer>();
                filter.sharedMesh = mesh;

                var materials = new Material[Mathf.Max(1, mesh.subMeshCount)];
                for (int sub = 0; sub < materials.Length; sub++)
                {
                    BveXMaterialData sourceMaterial = source.Materials != null &&
                        sub < source.Materials.Length ? source.Materials[sub] : null;
                    materials[sub] = CreateMaterial(sourceMaterial, modelDirectory);
                    generatedMaterials.Add(materials[sub]);
                }
                renderer.sharedMaterials = materials;
                // Every imported BVE .x model (including structures and signal aspects)
                // participates in URP's real-time shadow map.
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.receiveShadows = true;
                generatedObjects.Add(child);
            }
            return true;
        }

        /// <summary>
        /// Stretches a model across two track samples. Flag 0 also skews vertex height
        /// between the two rails; flag 1 changes only the lateral span.
        /// </summary>
        public bool DeformBetweenTracks(float targetWidth, float verticalDifference,
            bool deformVertical)
        {
            if (generatedMeshes.Count == 0 || targetWidth <= 0.0001f) return false;

            float minX = float.PositiveInfinity;
            float maxX = float.NegativeInfinity;
            for (int meshIndex = 0; meshIndex < generatedMeshes.Count; meshIndex++)
            {
                Vector3[] vertices = generatedMeshes[meshIndex].vertices;
                for (int i = 0; i < vertices.Length; i++)
                {
                    minX = Mathf.Min(minX, vertices[i].x);
                    maxX = Mathf.Max(maxX, vertices[i].x);
                }
            }

            float sourceWidth = maxX - minX;
            if (sourceWidth <= 0.0001f) return false;
            float centerX = (minX + maxX) * 0.5f;
            float scaleX = targetWidth / sourceWidth;

            for (int meshIndex = 0; meshIndex < generatedMeshes.Count; meshIndex++)
            {
                Mesh mesh = generatedMeshes[meshIndex];
                Vector3[] vertices = mesh.vertices;
                for (int i = 0; i < vertices.Length; i++)
                {
                    float across = (vertices[i].x - minX) / sourceWidth;
                    vertices[i].x = (vertices[i].x - centerX) * scaleX;
                    if (deformVertical)
                        vertices[i].y += (across - 0.5f) * verticalDifference;
                }
                mesh.vertices = vertices;
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
            }
            return true;
        }

        public void ClearGenerated()
        {
            for (int i = 0; i < generatedObjects.Count; i++)
                if (generatedObjects[i] != null) DestroyObject(generatedObjects[i]);
            for (int i = 0; i < generatedMeshes.Count; i++)
                if (generatedMeshes[i] != null) DestroyObject(generatedMeshes[i]);
            for (int i = 0; i < generatedMaterials.Count; i++)
                if (generatedMaterials[i] != null) DestroyObject(generatedMaterials[i]);
            generatedObjects.Clear();
            generatedMeshes.Clear();
            generatedMaterials.Clear();
            for (int i = 0; i < acquiredTexturePaths.Count; i++)
                BveDdsTextureReader.Release(acquiredTexturePaths[i]);
            acquiredTexturePaths.Clear();
        }

        private Material CreateMaterial(BveXMaterialData source, string modelDirectory)
        {
            Shader shader = null;
            if (!useUnlitFallback)
                shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");

            if (shader == null)
            {
                Debug.LogError("No supported Unity shader was found for BVE model rendering.", this);
                shader = Shader.Find("Sprites/Default");
            }
            if (shader == null) return null;
            var material = new Material(shader);
            Color diffuse = source != null ? source.Diffuse : Color.white;
            material.color = diffuse;
            material.name = source != null && !String.IsNullOrEmpty(source.Name)
                ? source.Name : "BVE X Default";

            bool textureHasTransparency = false;
            if (source != null && !String.IsNullOrEmpty(source.TextureFile))
            {
                Texture2D texture = LoadReferencedTexture(
                    modelDirectory, source.TextureFile, out textureHasTransparency);
                if (texture != null)
                {
                    material.mainTexture = texture;
                    if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", texture);
                    if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", texture);
                }
            }

            // Diffuse opacity and decoded DDS pixel alpha both affect blending.
            ConfigureMaterialAlphaMode(material,
                diffuse.a < 0.999f || textureHasTransparency);
            return material;
        }

        private static void ConfigureMaterialAlphaMode(Material material, bool transparent)
        {
            if (material == null) return;

            if (material.HasProperty("_Surface"))
                material.SetFloat("_Surface", transparent ? 1f : 0f); // URP Lit
            if (material.HasProperty("_Mode"))
                material.SetFloat("_Mode", transparent ? 3f : 0f); // Built-in Standard
            if (material.HasProperty("_Blend"))
                material.SetFloat("_Blend", 0f); // Alpha blend
            if (material.HasProperty("_ZWrite"))
                material.SetFloat("_ZWrite", transparent ? 0f : 1f);
            if (material.HasProperty("_SrcBlend"))
                material.SetInt("_SrcBlend", (int)(transparent
                    ? BlendMode.SrcAlpha : BlendMode.One));
            if (material.HasProperty("_DstBlend"))
                material.SetInt("_DstBlend", (int)(transparent
                    ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero));
            if (material.HasProperty("_AlphaClip"))
                material.SetFloat("_AlphaClip", 0f);

            material.SetOverrideTag("RenderType", transparent ? "Transparent" : "");
            if (transparent)
            {
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.DisableKeyword("_ALPHATEST_ON");
                material.EnableKeyword("_ALPHABLEND_ON");
                material.renderQueue = (int)RenderQueue.Transparent;
            }
            else
            {
                material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.DisableKeyword("_ALPHABLEND_ON");
                material.renderQueue = (int)RenderQueue.Geometry;
            }
        }


        private Texture2D LoadReferencedTexture(string modelDirectory, string textureReference,
            out bool hasTransparency)
        {
            hasTransparency = false;
            string path = ResolveTexturePath(modelDirectory, textureReference);
            if (String.IsNullOrEmpty(path) || !File.Exists(path))
            {
                if (logDiagnostics)
                    Debug.LogWarning("[BVE DDS] Texture file not found: " + textureReference, this);
                return null;
            }

            string error;
            Texture2D texture = BveDdsTextureReader.Load(path, out error);
            if (texture == null)
            {
                if (logDiagnostics) Debug.LogWarning("[BVE DDS] " + error, this);
                return null;
            }
            acquiredTexturePaths.Add(path);
            hasTransparency = BveDdsTextureReader.HasTransparency(path);
            return texture;
        }

        private static string ResolveTexturePath(string directory, string relativePath)
        {
            try
            {
                string normalized = relativePath.Replace('\\', Path.DirectorySeparatorChar)
                    .Replace('/', Path.DirectorySeparatorChar);
                string candidate = Path.GetFullPath(Path.Combine(directory, normalized));
                if (File.Exists(candidate)) return candidate;

                string root = Path.GetPathRoot(candidate);
                string current = root;
                string remainder = candidate.Substring(root.Length);
                string[] parts = remainder.Split(new[] {
                    Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar
                }, StringSplitOptions.RemoveEmptyEntries);

                foreach (string part in parts)
                {
                    if (!Directory.Exists(current)) return candidate;
                    string match = null;
                    foreach (string entry in Directory.GetFileSystemEntries(current))
                    {
                        if (String.Equals(Path.GetFileName(entry), part,
                            StringComparison.OrdinalIgnoreCase))
                        {
                            match = entry;
                            break;
                        }
                    }
                    if (match == null) return candidate;
                    current = match;
                }
                return current;
            }
            catch { return null; }
        }

        private static void DestroyObject(Object value)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(value);
            else UnityEngine.Object.DestroyImmediate(value);
        }

        private void OnDestroy()
        {
            ClearGenerated();
        }
    }
}
