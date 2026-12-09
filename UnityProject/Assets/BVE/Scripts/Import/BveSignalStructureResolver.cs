using System;
using System.Collections.Generic;

/// <summary>
/// A resolved link from a route Signal.Put placement to the structure models
/// declared by its Signal Aspects List entry. This is a data binding only:
/// signal aspect changes and section occupancy are handled by later runtime
/// stages.
/// </summary>
[Serializable]
public sealed class BveSignalStructureBinding
{
    public BveSignalPlacement Placement;
    public BveSignalAspectEntry Aspect;
    public List<int> StructureModelIndices = new List<int>();
    public List<int> GlareStructureModelIndices = new List<int>();
    public List<string> MissingStructureKeys = new List<string>();
    public bool HasRenderableStructure;
    public int ResolvedSectionIndex = -1;
    public bool HasResolvedSection;
}

/// <summary>Resolves Signal.Put aspect keys and structure keys to loaded models.</summary>
public static class BveSignalStructureResolver
{
    public static List<BveSignalStructureBinding> Resolve(
        BveSignalPlacementCatalog placements,
        BveSignalAspectLoadResult signalAspects,
        BveStructureModelLoadResult structureModels,
        List<string> diagnostics)
    {
        return Resolve(placements, signalAspects, structureModels, null, diagnostics);
    }

    public static List<BveSignalStructureBinding> Resolve(
        BveSignalPlacementCatalog placements,
        BveSignalAspectLoadResult signalAspects,
        BveStructureModelLoadResult structureModels,
        BveRouteSignalRuntime signalRuntime,
        List<string> diagnostics)
    {
        var result = new List<BveSignalStructureBinding>();
        if (placements == null || placements.Placements == null ||
            placements.Placements.Count == 0)
            return result;

        if (signalAspects == null || signalAspects.Lists == null ||
            signalAspects.Lists.Count == 0)
        {
            AddDiagnostic(diagnostics, "Signal.Put の構造物を解決できません。Signal.Load がありません。");
            return result;
        }

        for (int i = 0; i < placements.Placements.Count; i++)
        {
            BveSignalPlacement placement = placements.Placements[i];
            if (placement == null) continue;

            BveSignalAspectEntry matched = null;
            int matchCount = 0;
            for (int listIndex = 0; listIndex < signalAspects.Lists.Count; listIndex++)
            {
                BveSignalAspectListDocument list = signalAspects.Lists[listIndex];
                BveSignalAspectEntry candidate;
                if (list == null || list.ByKey == null ||
                    !list.ByKey.TryGetValue(placement.SignalAspectKey, out candidate))
                    continue;
                matched = candidate;
                matchCount++;
            }

            var binding = new BveSignalStructureBinding { Placement = placement };
            if (signalRuntime != null)
            {
                binding.HasResolvedSection = signalRuntime.TryResolveSectionIndex(
                    placement.TrackPosition, placement.SectionIndex,
                    out binding.ResolvedSectionIndex);
                if (!binding.HasResolvedSection)
                    AddDiagnostic(diagnostics, Source(placement) +
                        " Signal.Put の相対閉そくインデックスを解決できません: " +
                        placement.SectionIndex);
            }
            result.Add(binding);
            if (matchCount == 0)
            {
                AddDiagnostic(diagnostics, Source(placement) +
                    " 信号現示が見つからず、構造物を解決できません: " +
                    placement.SignalAspectKey);
                continue;
            }
            if (matchCount > 1)
            {
                AddDiagnostic(diagnostics, Source(placement) +
                    " 複数の Signal.Load に同名の信号現示があります。誤ったリストを選ばないため、この信号の構造物解決を保留しました: " +
                    placement.SignalAspectKey);
                continue;
            }

            binding.Aspect = matched;
            ResolveKeys(matched.StructureKeys, structureModels,
                binding.StructureModelIndices, binding.MissingStructureKeys);
            ResolveKeys(matched.GlareStructureKeys, structureModels,
                binding.GlareStructureModelIndices, binding.MissingStructureKeys);
            binding.HasRenderableStructure =
                binding.StructureModelIndices.Count > 0 ||
                binding.GlareStructureModelIndices.Count > 0;

            if (binding.MissingStructureKeys.Count > 0)
                AddDiagnostic(diagnostics, Source(placement) +
                    " 信号現示 '" + matched.Key + "' の一部構造物が未解決です: " +
                    string.Join(", ", binding.MissingStructureKeys.ToArray()));
            if (!binding.HasRenderableStructure)
                AddDiagnostic(diagnostics, Source(placement) +
                    " 信号現示 '" + matched.Key +
                    "' に表示可能な Structure モデルがありません。");
        }
        return result;
    }

    private static void ResolveKeys(
        List<string> keys,
        BveStructureModelLoadResult models,
        List<int> resolved,
        List<string> missing)
    {
        if (keys == null) return;
        for (int i = 0; i < keys.Count; i++)
        {
            string key = keys[i] == null ? string.Empty : keys[i].Trim();
            if (key.Length == 0) continue;

            int index;
            bool hasModel = false;
            if (models != null && models.StructureKeyToIndex != null &&
                models.StructureKeyToIndex.TryGetValue(key, out index))
            {
                List<UnityEngine.GameObject> modelObjects;
                if (models.Templates != null &&
                    models.Templates.TryGetValue(index, out modelObjects) &&
                    modelObjects != null && modelObjects.Count > 0)
                    hasModel = true;
                if (!hasModel && models.Models != null &&
                    models.Models.TryGetValue(index, out modelObjects) &&
                    modelObjects != null && modelObjects.Count > 0)
                    hasModel = true;
            }
            else
            {
                index = -1;
            }
            if (!hasModel)
            {
                if (!missing.Contains(key)) missing.Add(key);
                continue;
            }
            if (!resolved.Contains(index)) resolved.Add(index);
        }
    }

    private static void AddDiagnostic(List<string> diagnostics, string message)
    {
        if (diagnostics != null) diagnostics.Add(message);
    }

    private static string Source(BveSignalPlacement placement)
    {
        return "[" + (placement.SourcePath ?? string.Empty) + ":" +
            placement.LineNumber + " @" + placement.TrackPosition + "m]";
    }
}
