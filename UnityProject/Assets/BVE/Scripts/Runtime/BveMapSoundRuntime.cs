using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using BVE.Unity.Import;
using UnityEngine;

/// <summary>
/// Plays non-positional map sounds (Sound['key'].Play(), e.g. in-cab
/// announcements) as the train passes each command distance. Only the
/// next event's clip is decoded ahead of time: a full announcement set
/// is tens of MB of WAV (普通1130: 38 files, ~27 MB), so preloading
/// everything would stall driving start and hold decoded audio for the
/// whole run. Clips are decoded from bytes read through the scenario
/// tree with the same WAV decoder as vehicle sounds, so the Android
/// SAF path behaves identically and failures surface in the HUD
/// diagnostic instead of failing silently.
/// </summary>
[DisallowMultipleComponent]
public sealed class BveMapSoundRuntime : MonoBehaviour
{
    // Start decoding the next announcement this far ahead of its
    // distance; at line speed that is well over a minute of margin,
    // so the one-frame decode never delays the announcement itself.
    private const double PreloadAheadMeters = 2000.0;
    private const long MaximumClipBytes = 64L * 1024L * 1024L;

    private AudioSource source;
    private BveMapSoundCatalog catalog;
    private IBveScenarioTree scenarioTree;
    private Func<double> trackPositionProvider;
    private Func<BveStationStopRuntime> stationStopProvider;
    private readonly BveMapSoundEventScheduler scheduler =
        new BveMapSoundEventScheduler();
    private readonly BveStationSoundTrigger stationSoundTrigger =
        new BveStationSoundTrigger();
    private int stationPlayedCount;
    private string lastStationKey = string.Empty;
    private readonly Dictionary<string, AudioClip> clips =
        new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> failedKeys =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private string loadingKey;
    private bool configured;
    private int playedCount;
    private int missedCount;
    private string lastPlayedKey = string.Empty;
    private string lastLoadError = string.Empty;

    public bool HasPlayableEvents
    {
        get { return configured && catalog != null &&
            catalog.PlayableEventCount > 0; }
    }

    private void Awake()
    {
        var child = new GameObject("Map Sound Audio");
        child.transform.SetParent(transform, false);
        source = child.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = false;
        source.spatialBlend = 0f;
        source.volume = 0.9f;
    }

    public void Configure(
        BveMapSoundCatalog mapSounds,
        IBveScenarioTree tree,
        Func<double> positionProvider,
        double startTrackPosition,
        Func<BveStationStopRuntime> stationProvider = null)
    {
        StopAllCoroutines();
        ReleaseClips();
        catalog = mapSounds;
        scenarioTree = tree;
        trackPositionProvider = positionProvider;
        stationStopProvider = stationProvider;
        stationSoundTrigger.Reset();
        stationPlayedCount = 0;
        lastStationKey = string.Empty;
        loadingKey = null;
        playedCount = 0;
        missedCount = 0;
        lastPlayedKey = string.Empty;
        lastLoadError = string.Empty;
        configured = catalog != null && scenarioTree != null &&
            trackPositionProvider != null;
        scheduler.Configure(
            catalog == null ? null : catalog.PlayEvents,
            startTrackPosition);
    }

    private void Update()
    {
        if (!configured || source == null) return;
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

        PreloadNextClip(position);
        List<BveMapSoundPlayEvent> due = scheduler.Advance(position);
        for (int i = 0; i < due.Count; i++)
            PlayEvent(due[i]);
        UpdateStationSounds();
    }

    // Station-list arrival/departure keys (door-closing announcements
    // in the Hankyu pack) resolve through the same Sound List and
    // clip cache as Sound['key'].Play() announcements.
    private void UpdateStationSounds()
    {
        if (stationStopProvider == null) return;
        BveStationStopRuntime stops;
        try
        {
            stops = stationStopProvider();
        }
        catch (Exception)
        {
            return;
        }
        if (stops == null) return;
        BveRouteTimetableStop next = stops.NextStop;
        List<string> due = stationSoundTrigger.Update(
            next, stops.IsStoppedAtStop, stops.CanDepart,
            next == null ? null : next.ArrivalSoundKey,
            next == null ? null : next.DepartureSoundKey);
        for (int i = 0; i < due.Count; i++)
            if (PlayKey(due[i]))
            {
                stationPlayedCount++;
                lastStationKey = due[i];
            }
    }

    private void PreloadNextClip(double position)
    {
        BveMapSoundPlayEvent next = scheduler.NextEvent;
        if (next == null || loadingKey != null) return;
        if (next.TrackPosition - position > PreloadAheadMeters) return;
        if (clips.ContainsKey(next.Key) || failedKeys.Contains(next.Key))
            return;
        BveMapSoundEntry entry;
        if (!catalog.ByKey.TryGetValue(next.Key, out entry) ||
            entry == null || !entry.Exists)
            return;
        loadingKey = next.Key;
        StartCoroutine(LoadClipNextFrame(entry));
    }

    private IEnumerator LoadClipNextFrame(BveMapSoundEntry entry)
    {
        // One frame of delay keeps the decode off the frame that first
        // noticed the event, matching the vehicle-audio loader.
        yield return null;
        loadingKey = null;
        if (!configured || entry == null) yield break;
        if (clips.ContainsKey(entry.Key) ||
            failedKeys.Contains(entry.Key))
            yield break;

        AudioClip clip = DecodeClip(entry);
        if (clip != null)
            clips[entry.Key] = clip;
        else
            failedKeys.Add(entry.Key);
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
            "MapSound_" + entry.Key,
            decoded.Frames, decoded.Channels, decoded.SampleRate, false);
        clip.SetData(decoded.Samples, 0);
        return clip;
    }

    private void PlayEvent(BveMapSoundPlayEvent playEvent)
    {
        if (playEvent == null) return;
        if (PlayKey(playEvent.Key))
        {
            playedCount++;
            lastPlayedKey = playEvent.Key;
        }
    }

    // Plays one Sound List key now, decoding on the spot when the
    // preload window was missed. Returns true only when a clip
    // actually started (not for intentionally silent keys).
    private bool PlayKey(string key)
    {
        BveMapSoundEntry entry;
        if (!catalog.ByKey.TryGetValue(key, out entry) || entry == null)
        {
            missedCount++;
            lastLoadError = key + ": Sound Listにキーがありません";
            return false;
        }
        if (string.IsNullOrWhiteSpace(entry.OriginalPath))
            return false; // Intentionally silent key declared by the pack.
        if (!entry.Exists)
        {
            missedCount++;
            lastLoadError = key + ": ファイルが見つかりません";
            return false;
        }

        AudioClip clip;
        if (!clips.TryGetValue(key, out clip) || clip == null)
        {
            if (failedKeys.Contains(key))
            {
                missedCount++;
                return false;
            }
            clip = DecodeClip(entry);
            if (clip == null)
            {
                failedKeys.Add(key);
                missedCount++;
                return false;
            }
            clips[key] = clip;
        }
        source.PlayOneShot(clip);
        return true;
    }

    public string BuildDiagnosticSummary()
    {
        if (!configured || catalog == null)
            return "車内放送: なし";
        string stationText = stationStopProvider == null
            ? string.Empty
            : ", 駅放送 再生" + stationPlayedCount + "件" +
                (lastStationKey.Length > 0
                    ? "（直近 " + lastStationKey + "）" : string.Empty);
        if (catalog.PlayEvents.Count == 0)
            return "車内放送: イベントなし" + stationText;
        string next = string.Empty;
        BveMapSoundPlayEvent nextEvent = scheduler.NextEvent;
        if (nextEvent != null)
            next = ", 次 " + nextEvent.Key + " @" +
                nextEvent.TrackPosition.ToString("0") + "m";
        return "車内放送: 再生 " + playedCount + "/" +
            catalog.PlayEvents.Count + "件" +
            (missedCount > 0 ? ", 失敗 " + missedCount + "件" : string.Empty) +
            (lastPlayedKey.Length > 0
                ? ", 直近 " + lastPlayedKey : string.Empty) +
            next + stationText +
            (lastLoadError.Length > 0
                ? ", 直近失敗: " + lastLoadError : string.Empty);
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
        StopAllCoroutines();
        ReleaseClips();
    }
}
