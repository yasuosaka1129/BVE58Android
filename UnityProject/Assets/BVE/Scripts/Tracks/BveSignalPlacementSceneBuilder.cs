using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

/// <summary>
/// Builds static 3D signal heads from resolved Signal.Put model references.
/// Dynamic aspect changes and section-occupancy logic are intentionally
/// separate; this stage only places the models at their route positions.
/// </summary>
public static class BveSignalPlacementSceneBuilder
{
    public static GameObject Build(
        BveStructureModelLoadResult structureModels,
        IList<BveSignalStructureBinding> bindings,
        Dictionary<string, int> trackKeyToRailIndex,
        IList<BveTrackRailGeometry> railGeometries,
        Transform parent,
        List<string> diagnostics)
    {
        if (structureModels == null || structureModels.Models == null)
        {
            Add(diagnostics, "信号機の元になる Structure モデルがありません。");
            return null;
        }
        if (bindings == null || bindings.Count == 0)
            return null;

        GameObject root = null;
        int createdCount = 0;
        try
        {
            root = new GameObject("BVE Signal Models");
            BveSignalSceneController sceneController =
                root.AddComponent<BveSignalSceneController>();
            for (int i = 0; i < bindings.Count; i++)
            {
                BveSignalStructureBinding binding = bindings[i];
                BveSignalPlacement placement = binding == null ? null : binding.Placement;
                if (binding == null || placement == null ||
                    !binding.HasRenderableStructure || binding.Aspect == null)
                    continue;
                if (!binding.HasResolvedSection)
                {
                    Add(diagnostics, Source(placement) +
                        " Signal.Put の関連閉そくが未解決のため、信号機を配置しません。");
                    continue;
                }

                int railIndex;
                if (!TryResolveRail(placement.TrackKey, trackKeyToRailIndex, out railIndex))
                {
                    Add(diagnostics, Source(placement) +
                        " Signal.Put の trackKey を Track List から解決できません: " +
                        placement.TrackKey);
                    continue;
                }
                BveTrackRailGeometry rail = FindRail(railGeometries, railIndex);
                if (rail == null)
                {
                    Add(diagnostics, Source(placement) +
                        " Signal.Put の配置先 Rail geometry がありません: " + railIndex);
                    continue;
                }

                var transformPlacement = new BveStructurePlacement
                {
                    RailIndex = railIndex,
                    TrackPosition = placement.TrackPosition,
                    X = placement.X,
                    Y = placement.Y,
                    Z = placement.Z,
                    RotationX = placement.RotationX,
                    RotationY = placement.RotationY,
                    RotationZ = placement.RotationZ,
                    Tilt = placement.Tilt,
                    Span = placement.Span,
                    HasBveOrientation = placement.HasBveOrientation,
                    SourcePath = placement.SourcePath,
                    LineNumber = placement.LineNumber
                };
                BveRouteVector3 position, forward, up;
                string transformDiagnostic;
                if (!BveStructurePlacementTransform.TryEvaluate(
                    rail, transformPlacement,
                    out position, out forward, out up, out transformDiagnostic))
                {
                    Add(diagnostics, Source(placement) + " " + transformDiagnostic);
                    continue;
                }

                string signalKey = BuildSignalKey(placement);
                GameObject aspectRoot = sceneController.GetOrCreateAspectRoot(
                    signalKey, binding.ResolvedSectionIndex, binding.Aspect.Index);
                if (aspectRoot == null)
                {
                    Add(diagnostics, Source(placement) +
                        " 信号機の現示グループを作成できませんでした。");
                    continue;
                }

                var modelIndices = new List<int>();
                modelIndices.AddRange(binding.StructureModelIndices);
                for (int glareIndex = 0;
                    glareIndex < binding.GlareStructureModelIndices.Count; glareIndex++)
                    if (!modelIndices.Contains(binding.GlareStructureModelIndices[glareIndex]))
                        modelIndices.Add(binding.GlareStructureModelIndices[glareIndex]);

                for (int modelIndex = 0; modelIndex < modelIndices.Count; modelIndex++)
                {
                    List<GameObject> templates = null;
                    bool foundTemplate = structureModels.Templates != null &&
                        structureModels.Templates.TryGetValue(
                            modelIndices[modelIndex], out templates);
                    if (!foundTemplate)
                        foundTemplate = structureModels.Models.TryGetValue(
                            modelIndices[modelIndex], out templates);
                    if (!foundTemplate || templates == null ||
                        templates.Count == 0)
                    {
                        Add(diagnostics, Source(placement) +
                            " 信号機の Structure モデルがありません: " + modelIndices[modelIndex]);
                        continue;
                    }

                    for (int templateIndex = 0;
                        templateIndex < templates.Count; templateIndex++)
                    {
                        GameObject template = templates[templateIndex];
                        if (template == null) continue;
                        // Structure.Load may return a Frame root with no renderer
                        // on the root itself. All static and skinned meshes live
                        // below its Frame nodes, so validate and clone the complete
                        // hierarchy instead of flattening only a root MeshFilter.
                        Renderer[] sourceRenderers =
                            template.GetComponentsInChildren<Renderer>(true);
                        if (sourceRenderers == null || sourceRenderers.Length == 0)
                        {
                            Add(diagnostics, Source(placement) +
                                " 信号機モデル階層に Renderer がありません: " +
                                modelIndices[modelIndex]);
                            continue;
                        }

                        GameObject instance = UnityEngine.Object.Instantiate(template);
                        if (instance == null)
                        {
                            Add(diagnostics, Source(placement) +
                                " 信号機モデル階層を複製できません: " +
                                modelIndices[modelIndex]);
                            continue;
                        }
                        instance.name =
                            "Signal " + binding.Aspect.Key + " Structure " +
                            modelIndices[modelIndex] + " Model @" +
                            placement.TrackPosition + "m";
                        instance.SetActive(true);
                        instance.transform.SetParent(aspectRoot.transform, false);
                        BveXAnimationRuntime sourceAnimation =
                            template.GetComponent<BveXAnimationRuntime>();
                        if (sourceAnimation != null && sourceAnimation.IsInitialized)
                        {
                            BveXAnimationRuntime instanceAnimation =
                                instance.GetComponent<BveXAnimationRuntime>();
                            if (instanceAnimation == null)
                                instanceAnimation =
                                    instance.AddComponent<BveXAnimationRuntime>();
                            string animationDiagnostic;
                            if (!instanceAnimation.RebindFromClone(
                                sourceAnimation, instance,
                                out animationDiagnostic))
                                Add(diagnostics, Source(placement) +
                                    " 信号機AnimationSetを複製先へ再結合できません: " +
                                    animationDiagnostic);
                        }
                        instance.transform.position = new Vector3(
                            (float)position.X, (float)position.Y, (float)position.Z);
                        instance.transform.rotation = Quaternion.LookRotation(
                            new Vector3((float)forward.X, (float)forward.Y, (float)forward.Z),
                            new Vector3((float)up.X, (float)up.Y, (float)up.Z));
                        if (placement.HasBveOrientation)
                            instance.transform.rotation =
                                instance.transform.rotation * Quaternion.Euler(
                                    (float)placement.RotationX,
                                    (float)placement.RotationY,
                                    (float)placement.RotationZ);

                        Renderer[] instanceRenderers =
                            instance.GetComponentsInChildren<Renderer>(true);
                        for (int rendererIndex = 0;
                            rendererIndex < instanceRenderers.Length;
                            rendererIndex++)
                        {
                            Renderer renderer = instanceRenderers[rendererIndex];
                            if (renderer == null) continue;
                            // Structure templates are hidden after their route
                            // instances are built. Signal aspect clones need their
                            // own enabled renderers or the selected aspect stays blank.
                            renderer.enabled = true;
                            BveShadowRuntime.ConfigureRenderer(renderer);
                        }
                        createdCount++;
                    }
                }
            }

            if (createdCount == 0)
            {
                UnityEngine.Object.Destroy(root);
                return null;
            }
            if (parent != null) root.transform.SetParent(parent, false);
            BveShadowRuntime.ConfigureHierarchy(root);
            return root;
        }
        catch (Exception ex)
        {
            if (root != null) UnityEngine.Object.Destroy(root);
            Add(diagnostics, "信号機モデルの3D配置に失敗しました: " + ex.Message);
            return null;
        }
    }

    private static string BuildSignalKey(BveSignalPlacement placement)
    {
        CultureInfo culture = CultureInfo.InvariantCulture;
        return placement.SectionIndex + "|" +
            (placement.TrackKey ?? string.Empty) + "|" +
            placement.TrackPosition.ToString("R", culture) + "|" +
            placement.X.ToString("R", culture) + "|" +
            placement.Y.ToString("R", culture) + "|" +
            placement.Z.ToString("R", culture) + "|" +
            placement.RotationX.ToString("R", culture) + "|" +
            placement.RotationY.ToString("R", culture) + "|" +
            placement.RotationZ.ToString("R", culture);
    }

    private static bool TryResolveRail(
        string trackKey, Dictionary<string, int> namedTracks, out int railIndex)
    {
        railIndex = 0;
        // Empty trackKey is the player's own track (rail 0), matching
        // Structure[key].Put('') semantics.
        if (string.IsNullOrWhiteSpace(trackKey)) return true;
        // Named tracks win over the numeric parse: real BVE5 routes use
        // numeric track keys such as Track['7'].
        if (namedTracks != null && namedTracks.TryGetValue(trackKey, out railIndex))
            return true;
        return int.TryParse(trackKey, out railIndex) && railIndex >= 0;
    }

    private static BveTrackRailGeometry FindRail(
        IList<BveTrackRailGeometry> geometries, int railIndex)
    {
        if (geometries == null) return null;
        for (int i = 0; i < geometries.Count; i++)
            if (geometries[i] != null && geometries[i].RailIndex == railIndex)
                return geometries[i];
        return null;
    }

    private static void Add(List<string> diagnostics, string message)
    {
        if (diagnostics != null) diagnostics.Add(message);
    }

    private static string Source(BveSignalPlacement placement)
    {
        return "[" + (placement.SourcePath ?? string.Empty) + ":" +
            placement.LineNumber + " @" + placement.TrackPosition + "m]";
    }
}
