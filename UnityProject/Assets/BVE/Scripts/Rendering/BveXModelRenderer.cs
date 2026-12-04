using System.Collections.Generic;
using System.IO;
using BVE.Unity.Import;
using UnityEngine;
using UnityEngine.Rendering;

namespace BVE.Unity.Rendering
{
    /// <summary>
    /// Loads supported text .x meshes into child GameObjects.
    /// Texture filenames are retained by the reader, but DDS decoding is a separate stage.
    /// </summary>
    public sealed class BveXModelRenderer : MonoBehaviour
    {
        [SerializeField] private bool useUnlitFallback;
        [SerializeField] private bool logDiagnostics = true;

        private readonly List<Mesh> generatedMeshes = new List<Mesh>();
        private readonly List<Material> generatedMaterials = new List<Material>();
        private readonly List<GameObject> generatedObjects = new List<GameObject>();

        public bool LoadModel(string modelPath)
        {
            ClearGenerated();
            BveXModelData model = BveXTextModelReader.Load(modelPath);
            if (logDiagnostics)
            {
                foreach (string diagnostic in model.Diagnostics)
                    Debug.LogWarning("[BVE .x] " + diagnostic, this);
            }
            if (model.Meshes.Count == 0) return false;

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
                    materials[sub] = CreateMaterial(sourceMaterial);
                    generatedMaterials.Add(materials[sub]);
                }
                renderer.sharedMaterials = materials;
                generatedObjects.Add(child);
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
        }

        private Material CreateMaterial(BveXMaterialData source)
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
            if (shader == null) return new Material(Shader.Find("Hidden/InternalErrorShader"));
            var material = new Material(shader);
            if (source != null)
            {
                material.color = source.Diffuse;
                material.name = source.Name;
            }
            else
            {
                material.color = Color.white;
                material.name = "BVE X Default";
            }
            return material;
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
