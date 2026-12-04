using System;
using BVE.Unity.Core;
using BVE.Unity.Geometry;
using BVE.Unity.Import;
using BVE.Unity.Rendering;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace BVE.Unity
{
    /// <summary>
    /// Small scene entry point for testing a directly supplied BVE Map 2.02 route file.
    /// Assign the extracted route's Train_*.txt map file path in the Inspector, then use
    /// the component context menu to load a visible structure preview.
    /// </summary>
    public sealed class BveMapPreviewBootstrap : MonoBehaviour
    {
        [Header("Route input")]
        public string mapFilePath = "BVE/Routes/Train_1107_1.txt";
        public bool loadOnStart = true;
        [Header("Visible chainage window")]
        [Min(0f)] public float visibleStartMeters;
        [Min(1f)] public float visibleEndMeters = 1500f;
        [Header("Preview rendering")]
        public bool createPreviewCameraIfMissing = true;
        public bool createGround = true;
        public float trackSampleSpacingMeters = 0.5f;
        private GameObject generatedTrack;
        private GameObject generatedGround;
        private readonly List<Material> generatedMaterials = new List<Material>();

        private void Start()
        {
            if (loadOnStart) LoadRoutePreview();
        }

        [ContextMenu("Load BVE Map Preview")]
        public void LoadRoutePreview()
        {
            if (String.IsNullOrWhiteSpace(mapFilePath))
            {
                Debug.LogError("Set Map File Path before loading the BVE preview.", this);
                return;
            }

            try
            {
                string resolvedMapPath = Path.IsPathRooted(mapFilePath)
                    ? mapFilePath : Path.Combine(Application.persistentDataPath, mapFilePath);
                if (!File.Exists(resolvedMapPath))
                {
                    Debug.LogWarning("BVE Map file not found. Copy the extracted route to " +
                        Path.Combine(Application.persistentDataPath, "BVE/Routes") +
                        " and set mapFilePath to its relative path.", this);
                    return;
                }
                var parser = new BveMapParser();
                BveRouteDocument route = parser.LoadMapFile(resolvedMapPath);
                foreach (string diagnostic in route.Diagnostics)
                    Debug.LogWarning("[BVE Route] " + diagnostic, this);

                if (route.Events.Count == 0)
                {
                    Debug.LogError("No route events were loaded. Check the selected Map 2.02 file.", this);
                    return;
                }

                BveTrackGeometry geometry = BveTrackGeometryBuilder.Build(route);
                BuildTrackPreview(geometry, route.LengthMeters);
                if (createPreviewCameraIfMissing) EnsurePreviewCamera();
                if (createGround) EnsureGround(route.LengthMeters);
                BveStructureSceneRenderer structureRenderer =
                    GetComponent<BveStructureSceneRenderer>();
                if (structureRenderer == null)
                    structureRenderer = gameObject.AddComponent<BveStructureSceneRenderer>();

                structureRenderer.Build(route, geometry,
                    Math.Max(0.0, visibleStartMeters),
                    Math.Max(visibleStartMeters, visibleEndMeters));

                foreach (string diagnostic in structureRenderer.Diagnostics)
                    Debug.LogWarning("[BVE Structure Preview] " + diagnostic, this);

                Debug.Log("BVE preview loaded: " + route.Title +
                    " / events=" + route.Events.Count +
                    " / structures=" + route.StructurePlacements.Count +
                    " / repeaters=" + route.RepeaterSegments.Count +
                    " / visible=" + visibleStartMeters + "-" + visibleEndMeters + " m", this);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex, this);
            }
        }

        private void BuildTrackPreview(BveTrackGeometry geometry, double routeLength)
        {
            if (generatedTrack != null) DestroyGenerated(generatedTrack);
            DestroyGeneratedMaterials();
            generatedTrack = new GameObject("BVE Generated Track");
            generatedTrack.transform.SetParent(transform, false);

            generatedTrack.AddComponent<MeshFilter>();
            var renderer = generatedTrack.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = CreatePreviewMaterial("BVE Track", new Color(0.28f, 0.29f, 0.30f));

            var track = generatedTrack.AddComponent<BveTrackMeshRenderer>();
            track.lengthMeters = Mathf.Max(10f, (float)Math.Max(routeLength, visibleEndMeters));
            track.sampleSpacingMeters = Mathf.Clamp(trackSampleSpacingMeters, 0.1f, 2f);
            track.SetGeometry(geometry);
        }

        private Material CreatePreviewMaterial(string materialName, Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            var material = new Material(shader);
            material.name = materialName;
            material.color = color;
            generatedMaterials.Add(material);
            return material;
        }

        private void EnsurePreviewCamera()
        {
            if (Camera.main == null)
            {
            var cameraObject = new GameObject("BVE Preview Camera");
            cameraObject.transform.SetParent(transform, false);
            cameraObject.transform.position = new Vector3(0f, 3.2f, -8f);
            cameraObject.transform.rotation = Quaternion.Euler(10f, 0f, 0f);
            var camera = cameraObject.AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.fieldOfView = 65f;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 3000f;
            cameraObject.AddComponent<AudioListener>();
            }
            if (FindObjectOfType<Light>() == null)
            {
                var lightObject = new GameObject("BVE Preview Directional Light");
                lightObject.transform.SetParent(transform, false);
                lightObject.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
                var light = lightObject.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.1f;
            }
        }

        private void EnsureGround(double routeLength)
        {
            if (generatedGround != null) DestroyGenerated(generatedGround);
            generatedGround = GameObject.CreatePrimitive(PrimitiveType.Plane);
            generatedGround.name = "BVE Preview Ground";
            generatedGround.transform.SetParent(transform, false);
            generatedGround.transform.position = new Vector3(0f, -0.15f, (float)Math.Max(100f, routeLength * 0.5));
            generatedGround.transform.localScale = new Vector3(300f, 1f, Mathf.Max(100f, (float)routeLength / 10f));
            generatedGround.GetComponent<MeshRenderer>().sharedMaterial =
                CreatePreviewMaterial("BVE Ground", new Color(0.20f, 0.34f, 0.22f));
        }

        private static void DestroyGenerated(GameObject value)
        {
            if (value == null) return;
            if (Application.isPlaying) Destroy(value);
            else DestroyImmediate(value);
        }

        private void DestroyGeneratedMaterials()
        {
            for (int i = 0; i < generatedMaterials.Count; i++)
                if (generatedMaterials[i] != null)
                {
                    if (Application.isPlaying) Destroy(generatedMaterials[i]);
                    else DestroyImmediate(generatedMaterials[i]);
                }
            generatedMaterials.Clear();
        }

        private void OnDestroy()
        {
            if (generatedTrack != null) DestroyGenerated(generatedTrack);
            if (generatedGround != null) DestroyGenerated(generatedGround);
            DestroyGeneratedMaterials();
        }

    }
}
