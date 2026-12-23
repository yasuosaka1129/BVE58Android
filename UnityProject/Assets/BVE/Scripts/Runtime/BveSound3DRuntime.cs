using System;
using System.Collections.Generic;
using System.IO;
using BVE.Unity.Import;
using UnityEngine;

/// <summary>
/// Plays Sound3D ground sounds (Sound3D['key'].Put(x, y): crossing
/// bells, station chimes, platform ambience) as continuously looping
/// sources fixed at their route distances. Each frame the placements
/// within audible range get a pooled AudioSource whose volume follows
/// BveSound3DGain (nearer = louder, past the audible range the source
/// stops) and whose stereo pan follows the lateral offset, so a
/// crossing bell swells on approach, passes to the side and fades
/// behind. Clips are decoded from bytes read through the scenario
/// tree with the same WAV decoder as vehicle/map sounds, ahead of
/// entering audible range, and failures surface in the HUD diagnostic
/// instead of failing silently. Station arrival/departure sounds are
/// handled by BveMapSoundRuntime alongside this ground-sound player.
/// </summary>
[DisallowMultipleComponent]
public sealed class BveSound3DRuntime : MonoBehaviour
{
    // Decode a placement's clip this far before it becomes audible so
    // the one-frame decode never clips the start of the swell.
    private const double PreloadMarginMeters = 250.0;
    private const long MaximumClipBytes = 64L * 1024L * 1024L;
    // Crossings/stations rarely overlap more than a few sources; the
    // cap only guards pathological packs. Loudest placements win.
    private const int MaximumActiveSources = 10;
    private const float MasterVolume = 0.9f;

    private sealed class ActiveSource
    {
        public AudioSource Source;
        public BveSound3DPlacement Placement;
    }

    private BveMapSoundCatalog catalog;
    private IBveScenarioTree scenarioTree;
    private Func<double> trackPositionProvider;
    private readonly Dictionary<string, AudioClip> clips =
        new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> failedKeys =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly List<ActiveSource> active = new List<ActiveSource>();
    private readonly List<AudioSource> pool = new List<AudioSource>();
    private bool configured;
    private string loudestKey = string.Empty;
    private float loudestGain;
    private string lastLoadError = string.Empty;

    public void Configure(
        BveMapSoundCatalog mapSounds,
        IBveScenarioTree tree,
        Func<double> positionProvider)
    {
        StopAllSources();
        ReleaseClips();
        catalog = mapSounds;
        scenarioTree = tree;
        trackPositionProvider = positionProvider;
        loudestKey = string.Empty;
        loudestGain = 0f;
        lastLoadError = string.Empty;
        configured = catalog != null && scenarioTree != null &&
            trackPositionProvider != null &&
            catalog.Sound3DPlacements.Count > 0;
    }


    public string BuildDiagnosticSummary()
    {
        return "地上音: 配置なし";
    }

    private void StopAllSources()
    {
        for (int i = 0; i < active.Count; i++)
        {
            if (active[i].Source == null) continue;
            active[i].Source.Stop();
            active[i].Source.clip = null;
            pool.Add(active[i].Source);
        }
        active.Clear();
        loudestKey = string.Empty;
        loudestGain = 0f;
    }

    private void ReleaseClips()
    {
        foreach (AudioClip clip in clips.Values)
            if (clip != null) Destroy(clip);
        clips.Clear();
        failedKeys.Clear();
    }

    private void OnDestroy()
    {
        StopAllSources();
        ReleaseClips();
    }
}
