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

    private void Update()
    {
        if (!configured) return;
        double position;
        try
        {
            position = trackPositionProvider();
        }
        catch (Exception)
        {
            return;
        }
        if (double.IsNaN(position) || double.IsInfinity(position))
            return;

        // Collect placements that should be audible now, loudest
        // first, and decode clips for placements about to become
        // audible (at most one decode per frame).
        var audible = new List<KeyValuePair<BveSound3DPlacement, double>>();
        bool decodedThisFrame = false;
        for (int i = 0; i < catalog.Sound3DPlacements.Count; i++)
        {
            BveSound3DPlacement placement = catalog.Sound3DPlacements[i];
            if (placement == null) continue;
            BveMapSoundEntry entry;
            if (!catalog.Sound3DByKey.TryGetValue(placement.Key, out entry) ||
                entry == null || !entry.Exists ||
                string.IsNullOrWhiteSpace(entry.OriginalPath) ||
                failedKeys.Contains(placement.Key))
                continue;
            double dz = placement.TrackPosition - position;
            double audibleRange = BveSound3DGain.AudibleRange(entry.Radius);
            if (Math.Abs(dz) > audibleRange + PreloadMarginMeters)
                continue;
            if (!clips.ContainsKey(placement.Key))
            {
                if (decodedThisFrame) continue;
                decodedThisFrame = true;
                AudioClip clip = DecodeClip(entry);
                if (clip == null)
                {
                    failedKeys.Add(placement.Key);
                    continue;
                }
                clips[placement.Key] = clip;
            }
            double distance = Math.Sqrt(dz * dz + placement.X * placement.X +
                placement.Y * placement.Y);
            double gain = BveSound3DGain.Compute(entry.Radius, distance);
            if (gain >= BveSound3DGain.AudibleGainThreshold)
                audible.Add(new KeyValuePair<BveSound3DPlacement, double>(
                    placement, gain));
        }
        audible.Sort(delegate(
            KeyValuePair<BveSound3DPlacement, double> a,
            KeyValuePair<BveSound3DPlacement, double> b)
        {
            return b.Value.CompareTo(a.Value);
        });
        if (audible.Count > MaximumActiveSources)
            audible.RemoveRange(MaximumActiveSources,
                audible.Count - MaximumActiveSources);

        SyncActiveSources(audible, position);
    }

    private void SyncActiveSources(
        List<KeyValuePair<BveSound3DPlacement, double>> audible,
        double position)
    {
        // Release sources whose placement left audible range.
        for (int i = active.Count - 1; i >= 0; i--)
        {
            bool stillAudible = false;
            for (int j = 0; j < audible.Count; j++)
                if (audible[j].Key == active[i].Placement)
                {
                    stillAudible = true;
                    break;
                }
            if (!stillAudible)
            {
                active[i].Source.Stop();
                active[i].Source.clip = null;
                pool.Add(active[i].Source);
                active.RemoveAt(i);
            }
        }

        loudestKey = string.Empty;
        loudestGain = 0f;
        for (int i = 0; i < audible.Count; i++)
        {
            BveSound3DPlacement placement = audible[i].Key;
            double gain = audible[i].Value;
            ActiveSource slot = null;
            for (int j = 0; j < active.Count; j++)
                if (active[j].Placement == placement)
                {
                    slot = active[j];
                    break;
                }
            if (slot == null)
            {
                AudioClip clip;
                if (!clips.TryGetValue(placement.Key, out clip) ||
                    clip == null)
                    continue;
                slot = new ActiveSource
                {
                    Source = RentSource(),
                    Placement = placement
                };
                slot.Source.clip = clip;
                slot.Source.loop = true;
                slot.Source.Play();
                active.Add(slot);
            }
            double dz = placement.TrackPosition - position;
            double lateral = Math.Sqrt(
                placement.X * placement.X + dz * dz);
            slot.Source.volume = (float)(gain * MasterVolume);
            slot.Source.panStereo = lateral > 0.001
                ? Mathf.Clamp((float)(placement.X / lateral), -0.8f, 0.8f)
                : 0f;
            if (gain > loudestGain)
            {
                loudestGain = (float)gain;
                loudestKey = placement.Key;
            }
        }
    }

    private AudioSource RentSource()
    {
        if (pool.Count > 0)
        {
            AudioSource pooled = pool[pool.Count - 1];
            pool.RemoveAt(pool.Count - 1);
            return pooled;
        }
        var child = new GameObject("Sound3D Audio");
        child.transform.SetParent(transform, false);
        AudioSource source = child.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = true;
        source.spatialBlend = 0f;
        return source;
    }

    private AudioClip DecodeClip(BveMapSoundEntry entry)
    {
        if (!string.Equals(Path.GetExtension(entry.ResolvedPath), ".wav",
                StringComparison.OrdinalIgnoreCase))
        {
            lastLoadError = entry.Key + ": WAV以外は未対応 (" +
                Path.GetFileName(entry.ResolvedPath) + ")";
            return null;
        }
        byte[] bytes;
        try
        {
            bytes = scenarioTree.ReadAllBytes(entry.ResolvedPath);
        }
        catch (Exception ex)
        {
            lastLoadError = entry.Key + ": " + ex.Message;
            return null;
        }
        if (bytes == null || bytes.Length == 0 ||
            bytes.Length > MaximumClipBytes)
        {
            lastLoadError = entry.Key + ": 音声ファイルのサイズが対応範囲外";
            return null;
        }
        BveWavDecoder.Result decoded;
        string diagnostic;
        if (!BveWavDecoder.TryDecode(bytes, out decoded, out diagnostic) ||
            decoded == null || decoded.Frames <= 0)
        {
            lastLoadError = entry.Key + ": " + diagnostic;
            return null;
        }
        AudioClip clip = AudioClip.Create(
            "Sound3D_" + entry.Key,
            decoded.Frames, decoded.Channels, decoded.SampleRate, false);
        clip.SetData(decoded.Samples, 0);
        return clip;
    }

    public string BuildDiagnosticSummary()
    {
        if (catalog == null || catalog.Sound3DPlacements.Count == 0)
            return "地上音: 配置なし";
        string text = "地上音: 配置 " + catalog.Sound3DPlacements.Count +
            "件（再生可能 " + catalog.PlayableSound3DPlacementCount +
            "件）, 再生中 " + active.Count + "件";
        if (loudestKey.Length > 0)
            text += ", 直近 " + loudestKey + " 音量" +
                loudestGain.ToString("0.00");
        if (lastLoadError.Length > 0)
            text += ", 直近失敗: " + lastLoadError;
        return text;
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
