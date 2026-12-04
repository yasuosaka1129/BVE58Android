using System;
using BVE.Unity.Core;
using BVE.Unity.Geometry;
using BVE.Unity.Import;
using BVE.Unity.Rendering;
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
        public string mapFilePath;
        [Header("Visible chainage window")]
        [Min(0f)] public float visibleStartMeters;
        [Min(1f)] public float visibleEndMeters = 1500f;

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
                var parser = new BveMapParser();
                BveRouteDocument route = parser.LoadMapFile(mapFilePath);
                foreach (string diagnostic in route.Diagnostics)
                    Debug.LogWarning("[BVE Route] " + diagnostic, this);

                if (route.Events.Count == 0)
                {
                    Debug.LogError("No route events were loaded. Check the selected Map 2.02 file.", this);
                    return;
                }

                BveTrackGeometry geometry = BveTrackGeometryBuilder.Build(route);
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
    }
}
