using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using BVE.Unity.Import;
using UnityEngine;
using UnityEngine.Networking;

namespace BVE.Unity
{
    /// <summary>
    /// BVE vehicle audio playback for [Horn], [Motor], [Run] rolling
    /// bands, [Joint]/[Switch] one-shots and the [Flange] curve
    /// squeal loop. The map drives the last three:
    /// RollingNoise.Change(index) selects the [Run] band loop,
    /// JointNoise.Play(index) fires the [Joint] clip at its distance
    /// and FlangeNoise.Change(index) selects the [Flange] loop,
    /// whose volume/pitch follow curve curvature and speed
    /// (BveFlangeNoiseGain; silent on straight track). Hankyu
    /// 普通1130: 75 Rolling Change / 108 Joint Play / 69 Flange
    /// Change commands; every vehicle defines bands 1/2/3/5/7 and
    /// joint keys 0/10/11/20-25/30-33 (only the 6000系 also defines
    /// band 0) and [Flange] 0, 12 of 29 sound files also [Flange] 1.
    /// Run bands and flange loops are decoded lazily when first
    /// selected (one band is several MB of WAV; the full set is
    /// tens of MB), joint clips are small and load with the initial
    /// queue. Full BVE sound timing, exact pitch curves and
    /// sound-position commands are not implemented.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BveVehicleAudioRuntime : MonoBehaviour
    {
        private sealed class SoundSample
        {
            public string Key;
            public AudioClip Clip;
            // Measured at decode (WAV path): original RMS/peak for
            // the per-vehicle makeup computation, and the
            // peak-normalizing pre-amplification baked into the
            // clip, which the source volume divides back out.
            public double RmsDb = -120.0;
            public double PeakDb = -120.0;
            public double ClipGain = 1.0;
            public bool Measured;
        }

        private AudioSource hornSource;
        private AudioSource motorSource;
        private AudioSource runSource;
        private AudioSource brakeSource;
        private AudioSource jointSource;
        private AudioSource flangeSource;
        private readonly Dictionary<string, AudioClip> brakeClips =
            new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
        // [Door] OpenLeft/OpenRight/CloseLeft/CloseRight one-shots.
        private AudioSource doorSource;
        private readonly Dictionary<string, AudioClip> doorClips =
            new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
        private IBveScenarioTree scenarioTree;
        private int previousBrakeNotch = -1;
        private int requestedClipCount;
        private int loadedClipCount;
        private int failedClipCount;
        private string lastLoadError = string.Empty;
        private AudioClip hornBeginClip;
        private AudioClip hornEndClip;
        private AudioClip hornSecondaryBeginClip;
        private AudioClip hornSecondaryEndClip;
        private readonly List<SoundSample> motorSamples = new List<SoundSample>();
        // [Run] bands and [Joint]/[Switch] clips by numeric key.
        // Entries are registered synchronously in Configure so band
        // selection never depends on the one-clip-per-frame queue.
        private readonly Dictionary<string, BveVehicleSoundEntry> runEntries =
            new Dictionary<string, BveVehicleSoundEntry>(
                StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, AudioClip> runClips =
            new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> runLoadingKeys =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, BveVehicleSoundEntry> jointEntries =
            new Dictionary<string, BveVehicleSoundEntry>(
                StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, AudioClip> jointClips =
            new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
        // [Flange] loops by numeric key, registered like [Run] bands
        // and decoded lazily on first selection.
        private readonly Dictionary<string, BveVehicleSoundEntry> flangeEntries =
            new Dictionary<string, BveVehicleSoundEntry>(
                StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, AudioClip> flangeClips =
            new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> flangeLoadingKeys =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Identical files referenced by several keys (Hankyu Run0=Run4,
        // Run2=Run6) decode once and share the clip.
        private readonly Dictionary<string, AudioClip> clipsByPath =
            new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<AudioClip> ownedClips =
            new HashSet<AudioClip>();
        private bool hornHeld;
        private bool configured;
        private string lowestRunKey;
        private int currentRunIndex = -1;
        private float currentSpeedMps;
        private readonly BveTrackNoiseScheduler trackNoiseScheduler =
            new BveTrackNoiseScheduler();
        private Func<double> trackPositionProvider;
        private bool trackNoiseConfigured;
        private int jointPlayedCount;
        private int jointMissedCount;
        private string lastJointKey = string.Empty;
        private string lowestFlangeKey;
        private int currentFlangeIndex = -1;
        // Signed curve curvature [1/m] at the train, fed by the
        // vehicle controller from the sampled rail tangents.
        private double currentCurvature;
        private float flangeVolume;
        // MotorMaster speed->volume/pitch tables. [Motor] indices are
        // sound bands mixed by speed, not mascon notches; treating them
        // as notches left low speed nearly silent.
        private BveMotorNoiseTables motorTables;
        private readonly Dictionary<int, AudioSource> motorBandSources =
            new Dictionary<int, AudioSource>();
        // Per-band smoothed volume / log-pitch so notch changes,
        // power/brake/coast switching and the tables' near-step
        // crossfades (1000系 switches bands within 0.1 km/h) do
        // not click or zipper.
        private readonly Dictionary<int, float> motorBandVolumes =
            new Dictionary<int, float>();
        private readonly Dictionary<int, float> motorBandLogPitches =
            new Dictionary<int, float>();
        // Per-vehicle makeup gain (BveMotorAudioGain), smoothed
        // toward its measured target as bands finish decoding.
        private double motorMakeupDb =
            BveMotorAudioGain.ProvisionalMakeupDb;
        private double motorMakeupTargetDb =
            BveMotorAudioGain.ProvisionalMakeupDb;
        private string motorDiagnostic = "モーター音: 未設定";

        public bool HasHornAudio
        {
            get
            {
                return hornBeginClip != null || hornEndClip != null ||
                    hornSecondaryBeginClip != null;
            }
        }

        private void Awake()
        {
            EnsureSources();
        }

        private void EnsureSources()
        {
            if (hornSource != null) return;
            hornSource = CreateSource("Horn Audio", false);
            // CreateSource starts muted; motor/run volumes are driven by
            // UpdateTrainState but the horn needs a fixed audible level.
            hornSource.volume = 0.9f;
            motorSource = CreateSource("Motor Audio", true);
            runSource = CreateSource("Running Audio", true);
            brakeSource = CreateSource("Brake Audio", false);
            brakeSource.volume = 0.85f;
            jointSource = CreateSource("Joint Audio", false);
            jointSource.volume = 0.8f;
            doorSource = CreateSource("Door Audio", false);
            doorSource.volume = 0.9f;
            flangeSource = CreateSource("Flange Audio", true);
        }

        private AudioSource CreateSource(string sourceName, bool loop)
        {
            GameObject child = new GameObject(sourceName);
            child.transform.SetParent(transform, false);
            AudioSource source = child.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0f;
            source.volume = 0f;
            return source;
        }

        public void Configure(IList<BveVehicleSoundEntry> entries)
        {
            Configure(entries, null);
        }

        public void Configure(IList<BveVehicleSoundEntry> entries,
            IBveScenarioTree tree)
        {
            Configure(entries, tree, null);
        }

        public void Configure(IList<BveVehicleSoundEntry> entries,
            IBveScenarioTree tree, BveMotorNoiseTables tables)
        {
            motorTables = tables;
            EnsureSources();
            StopAllCoroutines();
            StopAndClearSources();
            ReleaseLoadedClips();
            hornHeld = false;
            configured = true;
            scenarioTree = tree;
            previousBrakeNotch = -1;
            requestedClipCount = 0;
            loadedClipCount = 0;
            failedClipCount = 0;
            lastLoadError = string.Empty;
            currentRunIndex = -1;
            currentSpeedMps = 0f;
            trackNoiseConfigured = false;
            trackPositionProvider = null;
            jointPlayedCount = 0;
            jointMissedCount = 0;
            lastJointKey = string.Empty;
            currentFlangeIndex = -1;
            currentCurvature = 0.0;
            flangeVolume = 0f;
            motorBandVolumes.Clear();
            motorBandLogPitches.Clear();
            motorMakeupDb = BveMotorAudioGain.ProvisionalMakeupDb;
            motorMakeupTargetDb =
                BveMotorAudioGain.ProvisionalMakeupDb;
            runEntries.Clear();
            jointEntries.Clear();
            flangeEntries.Clear();
            lowestRunKey = SelectRunKey(entries);
            lowestFlangeKey = SelectSectionKey(entries, "Flange");

            if (entries == null) return;
            // Register [Run] bands and [Joint]/[Switch] entries now;
            // band clips decode lazily on first selection, joint
            // clips join the load queue below. [Joint] wins over the
            // older [Switch] spelling when a pack defines both.
            for (int i = 0; i < entries.Count; i++)
            {
                BveVehicleSoundEntry entry = entries[i];
                if (entry == null || !entry.Exists ||
                    String.IsNullOrEmpty(entry.ResolvedPath))
                    continue;
                if (IsSection(entry, "Run"))
                {
                    if (!runEntries.ContainsKey(entry.Key))
                        runEntries[entry.Key] = entry;
                }
                else if (IsSection(entry, "Joint"))
                    jointEntries[entry.Key] = entry;
                else if (IsSection(entry, "Switch") &&
                    !jointEntries.ContainsKey(entry.Key))
                    jointEntries[entry.Key] = entry;
                else if (IsSection(entry, "Flange"))
                {
                    if (!flangeEntries.ContainsKey(entry.Key))
                        flangeEntries[entry.Key] = entry;
                }
            }
            // Load in priority order (horn, brake, joint, motor) one
            // clip per frame so decoding never stalls driving start.
            // [Run] bands and [Flange] loops are excluded: they load
            // on selection.
            var jobs = new List<KeyValuePair<int, BveVehicleSoundEntry>>();
            for (int i = 0; i < entries.Count; i++)
            {
                BveVehicleSoundEntry entry = entries[i];
                if (entry == null || !entry.Exists || String.IsNullOrEmpty(entry.ResolvedPath))
                    continue;
                if (IsSection(entry, "Run") ||
                    IsSection(entry, "Flange")) continue;
                if ((IsSection(entry, "Joint") ||
                        IsSection(entry, "Switch")) &&
                    jointEntries[entry.Key] != entry)
                    continue;
                // Motor bands load before joint one-shots so the
                // departure sound is ready when driving starts; within
                // the motor section the sort below orders by band index
                // so low-speed bands decode first.
                int priority = IsSection(entry, "Horn") ? 0
                    : IsBrakeSection(entry) ||
                        IsSection(entry, "Door") ? 1
                    : IsSection(entry, "Motor") ? 2
                    : IsJointSection(entry) ? 3 : 4;
                jobs.Add(new KeyValuePair<int, BveVehicleSoundEntry>(priority, entry));
            }
            jobs.Sort(delegate(KeyValuePair<int, BveVehicleSoundEntry> a,
                KeyValuePair<int, BveVehicleSoundEntry> b)
            {
                int byPriority = a.Key.CompareTo(b.Key);
                if (byPriority != 0) return byPriority;
                int aIndex, bIndex;
                if (!Int32.TryParse(a.Value.Key, out aIndex))
                    aIndex = Int32.MaxValue;
                if (!Int32.TryParse(b.Value.Key, out bIndex))
                    bIndex = Int32.MaxValue;
                return aIndex.CompareTo(bIndex);
            });
            StartCoroutine(LoadQueuedClips(jobs));
        }

        private IEnumerator LoadQueuedClips(
            List<KeyValuePair<int, BveVehicleSoundEntry>> jobs)
        {
            for (int i = 0; i < jobs.Count; i++)
            {
                QueueEntry(jobs[i].Value);
                yield return null;
            }
        }

        private void QueueEntry(BveVehicleSoundEntry entry)
        {
            {

                if (String.Equals(entry.Section, "Horn", StringComparison.OrdinalIgnoreCase))
                {
                    // BVE 5.8 vehicle sound uses Primary/Secondary (+Release);
                    // Begin/End is the older spelling kept for compatibility.
                    if (IsKey(entry, "Primary") || IsKey(entry, "Begin"))
                        RequestClip(entry, "HornBegin", null);
                    else if (IsKey(entry, "PrimaryRelease") || IsKey(entry, "End"))
                        RequestClip(entry, "HornEnd", null);
                    else if (IsKey(entry, "Secondary"))
                        RequestClip(entry, "HornSecondaryBegin", null);
                    else if (IsKey(entry, "SecondaryRelease"))
                        RequestClip(entry, "HornSecondaryEnd", null);
                }
                else if (String.Equals(entry.Section, "Motor", StringComparison.OrdinalIgnoreCase))
                {
                    RequestClip(entry, "Motor", entry.Key);
                }
                else if (IsBrakeSection(entry))
                {
                    RequestClip(entry, "Brake", entry.Section + "/" + entry.Key);
                }
                else if (IsJointSection(entry))
                {
                    RequestClip(entry, "Joint", entry.Key);
                }
                else if (IsSection(entry, "Door"))
                {
                    RequestClip(entry, "Door", entry.Key);
                }
                // [Run] bands are registered in Configure and decoded
                // lazily by EnsureRunBandLoaded on first selection.
            }
        }

        /// <summary>
        /// Loads Sound.cfg through the selected Scenarios tree, caches its audio
        /// documents under an app-private directory, then configures playback.
        /// Pass Application.persistentDataPath as cacheDirectory on Android.
        /// </summary>
        public bool ConfigureFromScenarioTree(
            IBveScenarioTree scenarioTree,
            string soundConfigPath,
            string cacheDirectory,
            IList<string> diagnostics)
        {
            BveVehicleSoundConfigLoader.Result loaded =
                BveVehicleSoundConfigLoader.Load(scenarioTree, soundConfigPath);
            if (diagnostics != null)
                for (int i = 0; i < loaded.Diagnostics.Count; i++)
                    diagnostics.Add(loaded.Diagnostics[i]);

            BveVehicleSoundAssetCache.CacheEntries(
                scenarioTree, loaded.Entries, cacheDirectory, diagnostics);
            Configure(loaded.Entries);

            for (int i = 0; i < loaded.Entries.Count; i++)
                if (loaded.Entries[i] != null && loaded.Entries[i].Exists)
                    return true;
            return false;
        }

        private static bool IsKey(BveVehicleSoundEntry entry, string key)
        {
            return String.Equals(entry.Key, key,
                StringComparison.OrdinalIgnoreCase);
        }

        internal static string SelectRunKey(IList<BveVehicleSoundEntry> entries)
        {
            string best = null;
            int bestValue = Int32.MaxValue;
            if (entries != null)
                for (int i = 0; i < entries.Count; i++)
                {
                    BveVehicleSoundEntry entry = entries[i];
                    if (entry == null || !entry.Exists ||
                        !String.Equals(entry.Section, "Run",
                            StringComparison.OrdinalIgnoreCase))
                        continue;
                    int value;
                    if (!Int32.TryParse(entry.Key, out value))
                        value = Int32.MaxValue - 1;
                    if (value < bestValue)
                    {
                        bestValue = value;
                        best = entry.Key;
                    }
                }
            return best;
        }

        // Lowest numeric key defined in a section (the fallback when
        // the map selects an index this vehicle does not define).
        internal static string SelectSectionKey(
            IList<BveVehicleSoundEntry> entries, string section)
        {
            string best = null;
            int bestValue = Int32.MaxValue;
            if (entries != null)
                for (int i = 0; i < entries.Count; i++)
                {
                    BveVehicleSoundEntry entry = entries[i];
                    if (entry == null || !entry.Exists ||
                        !String.Equals(entry.Section, section,
                            StringComparison.OrdinalIgnoreCase))
                        continue;
                    int value;
                    if (!Int32.TryParse(entry.Key, out value))
                        value = Int32.MaxValue - 1;
                    if (value < bestValue)
                    {
                        bestValue = value;
                        best = entry.Key;
                    }
                }
            return best;
        }

        /// <summary>
        /// Connects the map's RollingNoise.Change / JointNoise.Play /
        /// FlangeNoise.Change commands. The indices in effect at the
        /// start position apply immediately; Update() then follows
        /// the train position.
        /// </summary>
        public void ConfigureTrackNoise(
            IList<BveTrackNoiseEvent> trackNoiseEvents,
            Func<double> positionProvider,
            double startTrackPosition)
        {
            EnsureSources();
            trackNoiseScheduler.Configure(
                trackNoiseEvents, startTrackPosition);
            trackPositionProvider = positionProvider;
            trackNoiseConfigured = positionProvider != null &&
                trackNoiseScheduler.EventCount > 0;
            if (trackNoiseScheduler.CurrentRollingIndex >= 0)
                SetRollingBand(trackNoiseScheduler.CurrentRollingIndex);
            if (trackNoiseScheduler.CurrentFlangeIndex >= 0)
                SetFlangeBand(trackNoiseScheduler.CurrentFlangeIndex);
        }

        private void Update()
        {
            if (!configured || !trackNoiseConfigured) return;
            double position;
            try
            {
                position = trackPositionProvider();
            }
            catch (Exception)
            {
                return;
            }
            // Decode the next band ahead of its switch point; a band
            // is several MB of WAV and decoding it on the switch
            // frame would hitch. Hankyu switches as close as 10 m
            // apart, so this only helps the first visit to each band.
            BveTrackNoiseEvent nextRolling =
                trackNoiseScheduler.NextRollingEvent;
            if (nextRolling != null &&
                nextRolling.TrackPosition - position <= 800.0)
            {
                string nextKey = nextRolling.Index.ToString(
                    System.Globalization.CultureInfo.InvariantCulture);
                EnsureRunBandLoaded(runEntries.ContainsKey(nextKey)
                    ? nextKey : lowestRunKey);
            }
            BveTrackNoiseEvent nextFlange =
                trackNoiseScheduler.NextFlangeEvent;
            if (nextFlange != null &&
                nextFlange.TrackPosition - position <= 800.0)
            {
                string nextKey = nextFlange.Index.ToString(
                    System.Globalization.CultureInfo.InvariantCulture);
                EnsureFlangeLoaded(flangeEntries.ContainsKey(nextKey)
                    ? nextKey : lowestFlangeKey);
            }
            List<BveTrackNoiseEvent> due =
                trackNoiseScheduler.Advance(position);
            if (trackNoiseScheduler.CurrentRollingIndex >= 0 &&
                trackNoiseScheduler.CurrentRollingIndex != currentRunIndex)
                SetRollingBand(trackNoiseScheduler.CurrentRollingIndex);
            if (trackNoiseScheduler.CurrentFlangeIndex >= 0 &&
                trackNoiseScheduler.CurrentFlangeIndex != currentFlangeIndex)
                SetFlangeBand(trackNoiseScheduler.CurrentFlangeIndex);
            for (int i = 0; i < due.Count; i++)
                PlayJoint(due[i].Index);
        }

        /// <summary>
        /// Selects the [Run] band the map asked for. A band the
        /// vehicle does not define (Hankyu band 0 outside the 6000系)
        /// falls back to the lowest defined band instead of silence;
        /// the HUD diagnostic shows when that substitution is active.
        /// </summary>
        public void SetRollingBand(int index)
        {
            if (index < 0) return;
            currentRunIndex = index;
            string key = index.ToString(
                System.Globalization.CultureInfo.InvariantCulture);
            if (runEntries.ContainsKey(key))
                EnsureRunBandLoaded(key);
            else if (lowestRunKey != null)
                EnsureRunBandLoaded(lowestRunKey);
        }

        /// <summary>
        /// Selects the [Flange] loop the map asked for. An index the
        /// vehicle does not define (Hankyu index 1 outside the 12
        /// sound files that define it) falls back to the lowest
        /// defined loop instead of silence; the HUD diagnostic shows
        /// when that substitution is active.
        /// </summary>
        public void SetFlangeBand(int index)
        {
            if (index < 0) return;
            currentFlangeIndex = index;
            string key = index.ToString(
                System.Globalization.CultureInfo.InvariantCulture);
            if (flangeEntries.ContainsKey(key))
                EnsureFlangeLoaded(key);
            else if (lowestFlangeKey != null)
                EnsureFlangeLoaded(lowestFlangeKey);
        }

        /// <summary>
        /// Feeds the signed curve curvature [1/m] at the train
        /// (0 = straight). The vehicle controller derives it from
        /// the sampled rail tangents; flange volume follows it in
        /// UpdateTrainState.
        /// </summary>
        public void SetCurveCurvature(double curvaturePerMeter)
        {
            if (double.IsNaN(curvaturePerMeter) ||
                double.IsInfinity(curvaturePerMeter))
                currentCurvature = 0.0;
            else
                currentCurvature = curvaturePerMeter;
        }

        /// <summary>Plays one [Joint]/[Switch] clip now.</summary>
        public void PlayJoint(int index)
        {
            EnsureSources();
            string key = index.ToString(
                System.Globalization.CultureInfo.InvariantCulture);
            lastJointKey = key;
            AudioClip clip;
            if (!jointClips.TryGetValue(key, out clip) || clip == null)
            {
                EnsureJointClipLoaded(key);
                jointClips.TryGetValue(key, out clip);
            }
            if (clip == null)
            {
                jointMissedCount++;
                return;
            }
            // A joint passed at a crawl is barely audible in BVE;
            // volume and pitch rise with speed (approximation, the
            // exact curve can only be judged on a real device).
            if (currentSpeedMps < 0.3f) return;
            jointSource.volume = Mathf.Clamp(
                0.35f + currentSpeedMps / 25f, 0.35f, 0.95f);
            jointSource.pitch = Mathf.Clamp(
                0.9f + currentSpeedMps * 0.008f, 0.9f, 1.25f);
            jointSource.PlayOneShot(clip);
            jointPlayedCount++;
        }

        private void EnsureRunBandLoaded(string key)
        {
            if (key == null || runClips.ContainsKey(key) ||
                runLoadingKeys.Contains(key))
                return;
            BveVehicleSoundEntry entry;
            if (!runEntries.TryGetValue(key, out entry)) return;
            runLoadingKeys.Add(key);
            RequestClip(entry, "Run", key);
        }

        private void EnsureFlangeLoaded(string key)
        {
            if (key == null || flangeClips.ContainsKey(key) ||
                flangeLoadingKeys.Contains(key))
                return;
            BveVehicleSoundEntry entry;
            if (!flangeEntries.TryGetValue(key, out entry)) return;
            flangeLoadingKeys.Add(key);
            RequestClip(entry, "Flange", key);
        }

        // The clip for the flange index the map selected, or the
        // lowest loaded loop while the selected one is still
        // decoding or undefined for this vehicle.
        private AudioClip ResolveFlangeClip()
        {
            AudioClip clip;
            if (currentFlangeIndex >= 0 &&
                flangeClips.TryGetValue(
                    currentFlangeIndex.ToString(
                        System.Globalization.CultureInfo
                            .InvariantCulture),
                    out clip) &&
                clip != null)
                return clip;
            if (lowestFlangeKey != null &&
                flangeClips.TryGetValue(lowestFlangeKey, out clip))
                return clip;
            foreach (AudioClip candidate in flangeClips.Values)
                if (candidate != null) return candidate;
            return null;
        }

        private string PlayingFlangeKey()
        {
            AudioClip clip = ResolveFlangeClip();
            if (clip == null) return null;
            foreach (KeyValuePair<string, AudioClip> pair in flangeClips)
                if (pair.Value == clip) return pair.Key;
            return null;
        }

        private void EnsureJointClipLoaded(string key)
        {
            if (key == null || jointClips.ContainsKey(key)) return;
            BveVehicleSoundEntry entry;
            if (!jointEntries.TryGetValue(key, out entry)) return;
            RequestClip(entry, "Joint", key);
        }

        // The clip for the band the map selected, or the lowest
        // loaded band while the selected one is still decoding or
        // undefined for this vehicle.
        private AudioClip ResolveRunClip()
        {
            AudioClip clip;
            if (currentRunIndex >= 0 &&
                runClips.TryGetValue(
                    currentRunIndex.ToString(
                        System.Globalization.CultureInfo
                            .InvariantCulture),
                    out clip) &&
                clip != null)
                return clip;
            if (lowestRunKey != null &&
                runClips.TryGetValue(lowestRunKey, out clip))
                return clip;
            foreach (AudioClip candidate in runClips.Values)
                if (candidate != null) return candidate;
            return null;
        }

        private string PlayingRunKey()
        {
            AudioClip clip = ResolveRunClip();
            if (clip == null) return null;
            foreach (KeyValuePair<string, AudioClip> pair in runClips)
                if (pair.Value == clip) return pair.Key;
            return null;
        }

        /// <summary>Silences loops while the simulation is paused.</summary>
        public void SetPaused(bool paused)
        {
            if (!paused) return;
            StopLoop(motorSource);
            foreach (AudioSource band in motorBandSources.Values)
                StopLoop(band);
            // Resume fades the bands back in instead of jumping
            // straight to the pre-pause volume.
            motorBandVolumes.Clear();
            StopLoop(runSource);
            StopLoop(flangeSource);
            flangeVolume = 0f;
            if (hornSource != null) hornSource.Stop();
            if (brakeSource != null) brakeSource.Stop();
            if (jointSource != null) jointSource.Stop();
            hornHeld = false;
        }

        public void SetHornHeld(bool held)
        {
            if (hornHeld == held) return;
            hornHeld = held;
            if (!configured || hornSource == null) return;
            if (held)
            {
                AudioClip clip = hornBeginClip ?? hornSecondaryBeginClip;
                if (clip != null) hornSource.PlayOneShot(clip);
            }
            else
            {
                // The primary horn sample is several seconds long; stop it
                // before playing the short release sample.
                hornSource.Stop();
                AudioClip clip = hornEndClip ?? hornSecondaryEndClip;
                if (clip != null) hornSource.PlayOneShot(clip);
            }
        }

        /// <summary>Updates the prototype motor and rolling loops from current train state.</summary>
        public void UpdateTrainState(float speedMps, int powerNotch, int brakeNotch)
        {
            if (!configured) return;
            speedMps = Mathf.Max(0f, speedMps);
            powerNotch = Mathf.Max(0, powerNotch);
            brakeNotch = Mathf.Max(0, brakeNotch);

            if (motorTables != null && motorTables.HasPowerTable)
            {
                StopLoop(motorSource);
                UpdateMotorBands(speedMps * 3.6f, powerNotch, brakeNotch);
            }
            else
            {
                // No MotorMaster table: fall back to a single loop. The
                // [Motor] keys are still band indices, so pick by speed
                // (lowest bands at departure) rather than by notch.
                // The clip is peak-normalized at decode, so divide
                // the clip gain back out and apply the provisional
                // makeup, like the table path.
                SoundSample selectedMotor = SelectMotorSampleForSpeed(
                    speedMps * 3.6f);
                if (powerNotch > 0 && selectedMotor != null)
                    SetLoopClip(motorSource, selectedMotor.Clip);
                else
                    StopLoop(motorSource);
                motorSource.volume = powerNotch > 0 &&
                    selectedMotor != null
                    ? Mathf.Clamp01((float)(
                        BveMotorAudioGain.PowerNotchFactor(powerNotch) *
                        BveMotorAudioGain.DbToLinear(
                            BveMotorAudioGain.ProvisionalMakeupDb) /
                        Math.Max(0.05, selectedMotor.ClipGain)))
                    : 0f;
                motorSource.pitch = Mathf.Clamp(
                    0.55f + speedMps * 0.03f, 0.55f, 1.6f);
                motorDiagnostic = "モーター音: テーブルなし" +
                    (powerNotch > 0 && selectedMotor != null
                        ? " 帯域代替再生中 音量" +
                          motorSource.volume.ToString("0.00") +
                          " pitch" + motorSource.pitch.ToString("0.00")
                        : " 停止中");
            }

            currentSpeedMps = speedMps;
            // Without map RollingNoise commands (or before the first
            // Change), fall back to the lowest defined band.
            if (currentRunIndex < 0 && lowestRunKey != null)
                EnsureRunBandLoaded(lowestRunKey);
            AudioClip selectedRun = ResolveRunClip();
            if (speedMps > 0.8f && selectedRun != null)
                SetLoopClip(runSource, selectedRun);
            else
                StopLoop(runSource);
            if (previousBrakeNotch >= 0 && brakeNotch != previousBrakeNotch)
                PlayBrakeSound(brakeNotch < previousBrakeNotch, brakeNotch == 0);
            previousBrakeNotch = brakeNotch;

            // Rolling noise grows with speed; at departure it must not
            // mask the motor bands.
            runSource.volume = Mathf.Clamp01(speedMps / 14f) * 0.65f;
            runSource.pitch = Mathf.Clamp(0.75f + speedMps * 0.018f, 0.75f, 1.5f);

            // Flange squeal: without map FlangeNoise commands (or
            // before the first Change) fall back to the lowest
            // defined loop, like rolling bands. Volume is smoothed
            // per call so sample-to-sample curvature steps do not
            // click; the loop keeps running at zero volume on
            // straight track instead of restarting at every curve.
            if (currentFlangeIndex < 0 && lowestFlangeKey != null)
                EnsureFlangeLoaded(lowestFlangeKey);
            float flangeTarget = (float)BveFlangeNoiseGain.ComputeVolume(
                currentCurvature, speedMps);
            flangeVolume = Mathf.Lerp(flangeVolume, flangeTarget, 0.12f);
            if (flangeTarget <= 0f && flangeVolume < 0.005f)
                flangeVolume = 0f;
            AudioClip selectedFlange = ResolveFlangeClip();
            if (speedMps > 0.3f && selectedFlange != null &&
                flangeVolume > 0f)
                SetLoopClip(flangeSource, selectedFlange);
            else if (speedMps <= 0.3f)
                StopLoop(flangeSource);
            flangeSource.volume = flangeVolume;
            flangeSource.pitch =
                (float)BveFlangeNoiseGain.ComputePitch(speedMps);
        }

        /// <summary>
        /// Plays the [Door] open/close clip for the given side
        /// (-1 left, 1 right), falling back to the other side's clip
        /// when a pack defines only one.
        /// </summary>
        public void PlayDoorSound(bool opening, int side)
        {
            EnsureSources();
            if (doorSource == null) return;
            string primary = (opening ? "Open" : "Close") +
                (side > 0 ? "Right" : "Left");
            string fallback = (opening ? "Open" : "Close") +
                (side > 0 ? "Left" : "Right");
            AudioClip clip;
            if ((doorClips.TryGetValue(primary, out clip) && clip != null) ||
                (doorClips.TryGetValue(fallback, out clip) && clip != null))
                doorSource.PlayOneShot(clip);
        }

        private void PlayBrakeSound(bool releasing, bool fullyReleased)
        {
            if (brakeSource == null) return;
            string[] candidates = releasing
                ? (fullyReleased
                    ? new[] { "Brake/BcReleaseFull", "Brake/BcRelease",
                        "AirSpring/LeftRelease", "Brake Handle/Min",
                        "Brake Handle/Release" }
                    : new[] { "Brake/BcRelease", "Brake/BcReleaseHigh",
                        "AirSpring/LeftRelease", "Brake Handle/Release" })
                : new[] { "Brake/BcApply", "AirSpring/LeftApply",
                    "Brake Handle/Apply" };
            for (int i = 0; i < candidates.Length; i++)
            {
                AudioClip clip;
                if (brakeClips.TryGetValue(candidates[i], out clip) && clip != null)
                {
                    brakeSource.PlayOneShot(clip);
                    return;
                }
            }
        }

        // Fallback band choice without a MotorMaster table: spread the
        // defined band indices over 0-100 km/h so departure uses the
        // lowest band instead of a high-speed one.
        private SoundSample SelectMotorSampleForSpeed(float speedKmh)
        {
            var indexed = new List<KeyValuePair<int, SoundSample>>();
            for (int i = 0; i < motorSamples.Count; i++)
            {
                int index;
                if (motorSamples[i].Clip != null &&
                    Int32.TryParse(motorSamples[i].Key, out index))
                    indexed.Add(new KeyValuePair<int, SoundSample>(
                        index, motorSamples[i]));
            }
            if (indexed.Count == 0)
            {
                for (int i = 0; i < motorSamples.Count; i++)
                    if (motorSamples[i].Clip != null)
                        return motorSamples[i];
                return null;
            }
            indexed.Sort(delegate(KeyValuePair<int, SoundSample> a,
                KeyValuePair<int, SoundSample> b)
            { return a.Key.CompareTo(b.Key); });
            float ratio = Mathf.Clamp01(speedKmh / 100f);
            int pick = (int)Mathf.Min(indexed.Count - 1,
                (int)(ratio * indexed.Count));
            return indexed[pick].Value;
        }

        private SoundSample MotorSampleForIndex(int index)
        {
            for (int i = 0; i < motorSamples.Count; i++)
            {
                int sampleIndex;
                if (motorSamples[i].Clip != null &&
                    Int32.TryParse(motorSamples[i].Key, out sampleIndex) &&
                    sampleIndex == index)
                    return motorSamples[i];
            }
            return null;
        }

        // MotorMaster mixing: every [Motor] band loops with the volume
        // and pitch its table column gives at the current speed. Power
        // tables apply under power, brake tables under electric brake;
        // while coasting only the gear/fan bands (GearIndex/FanIndex)
        // keep turning. Volumes and pitches are smoothed per band so
        // notch changes and power/brake/coast switching crossfade
        // instead of clicking, and a band whose target volume reaches
        // zero fades out before its loop stops, so re-entering a band
        // does not restart it from frame 0 mid-crossfade.
        private void UpdateMotorBands(float speedKmh, int powerNotch,
            int brakeNotch)
        {
            float dt = Mathf.Clamp(Time.deltaTime, 0f, 0.1f);
            // Makeup follows its measured target slowly: bands decode
            // lowest-index first, so early estimates rest on the
            // low-speed bands alone.
            double makeupBlend = dt > 0f
                ? 1.0 - Math.Exp(-dt / 0.7) : 1.0;
            motorMakeupDb += (motorMakeupTargetDb - motorMakeupDb) *
                makeupBlend;

            BveMotorNoiseTable volumeTable = null;
            BveMotorNoiseTable frequencyTable = null;
            double notchFactor = 0.0;
            string mode = "惰行";
            bool coasting = false;
            if (powerNotch > 0)
            {
                volumeTable = motorTables.PowerVolume;
                frequencyTable = motorTables.PowerFrequency;
                notchFactor =
                    BveMotorAudioGain.PowerNotchFactor(powerNotch);
                mode = "力行";
            }
            else if (brakeNotch > 0)
            {
                volumeTable = motorTables.BrakeVolume ??
                    motorTables.PowerVolume;
                frequencyTable = motorTables.BrakeFrequency ??
                    motorTables.PowerFrequency;
                notchFactor = BveMotorAudioGain.BrakeNotchFactor(
                    brakeNotch, speedKmh);
                mode = "ブレーキ";
            }
            else
            {
                // Coasting: excitation bands fall silent, gear mesh
                // and cooling fans keep turning with the wheels.
                volumeTable = motorTables.PowerVolume;
                frequencyTable = motorTables.PowerFrequency;
                notchFactor = 1.0;
                coasting = true;
            }
            // MasterVolume applies in full (including positive
            // values); the measured makeup compensates per vehicle
            // instead of the previous half-and-clamp approximation.
            double masterDb = motorTables.HasMasterVolume
                ? Math.Max(-30.0,
                    Math.Min(12.0, motorTables.MasterVolumeDb))
                : 0.0;
            double masterGain = BveMotorAudioGain.DbToLinear(
                masterDb + motorMakeupDb);

            // Target gain per band before smoothing.
            var targets = new Dictionary<int, double>();
            var pitches = new Dictionary<int, double>();
            double maximumTableVolume = 0.0;
            if (volumeTable != null && notchFactor > 0.0)
            {
                foreach (int index in volumeTable.Indices)
                {
                    double coastFactor = 1.0;
                    if (coasting)
                    {
                        if (motorTables.GearIndices.Contains(index))
                            coastFactor = 0.85;
                        else if (motorTables.FanIndices.Contains(index))
                            coastFactor = 0.75;
                        else
                            continue;
                    }
                    double tableVolume;
                    if (!volumeTable.TryEvaluate(index, speedKmh,
                            false, out tableVolume))
                        continue;
                    if (!coasting && tableVolume >
                            maximumTableVolume)
                        maximumTableVolume = tableVolume;
                    double pitch = 1.0;
                    if (frequencyTable != null)
                        frequencyTable.TryEvaluate(index, speedKmh,
                            true, out pitch);
                    pitches[index] = pitch;
                    SoundSample sample = MotorSampleForIndex(index);
                    if (sample == null)
                        continue;
                    targets[index] = tableVolume * notchFactor *
                        coastFactor * masterGain /
                        Math.Max(0.05, sample.ClipGain);
                }
            }

            // Departure floor: some tables leave low speed
            // essentially silent under power (5000系 band 1 is 0
            // until 5 km/h, 6000系 peaks at 0.11 near 12 km/h,
            // 3300系 0.08 at 5 km/h, 7000系 bands are authored
            // full-volume but recorded near -50 dBFS), and the
            // VVVF standstill excitation bands are recorded very
            // quietly (9000系 -57 dBFS, 9300系 -61 dBFS summed at
            // 0 km/h after makeup). That reads as a broken motor
            // sound rather than a quiet one. When the predicted
            // summed level below 15 km/h falls under an absolute
            // floor, raise the band that is about to take over so
            // its contribution reaches the floor; bands already
            // above it (7300系 departure, 1000系 above 5 km/h) are
            // untouched.
            if (!coasting && notchFactor > 0.0 &&
                speedKmh <= 15.0 && volumeTable != null)
            {
                double floorTargetDb = -42.0 +
                    Math.Min(speedKmh, 15.0) * 0.4;
                double predictedPower = 0.0;
                bool anyMeasured = false;
                foreach (KeyValuePair<int, double> pair in targets)
                {
                    SoundSample sample =
                        MotorSampleForIndex(pair.Key);
                    if (sample == null || !sample.Measured)
                        continue;
                    anyMeasured = true;
                    double effectiveGain = Math.Min(1.0, pair.Value) *
                        Math.Max(0.05, sample.ClipGain);
                    predictedPower += Math.Pow(effectiveGain *
                        BveMotorAudioGain.DbToLinear(sample.RmsDb),
                        2.0);
                }
                double predictedDb = predictedPower > 0.0
                    ? 10.0 * Math.Log10(predictedPower) : -120.0;
                if ((anyMeasured || maximumTableVolume < 0.30) &&
                    predictedDb < floorTargetDb - 1.0)
                {
                    int floorIndex = -1;
                    double floorPeakSpeed = double.PositiveInfinity;
                    foreach (int index in volumeTable.Indices)
                    {
                        double peakSpeed, peakValue;
                        // Peak speed must be ahead of the train;
                        // the 1.5 km/h lower bound excludes
                        // notch-on shock one-shots authored as a
                        // band peaking at a standstill (9000系
                        // band 0, peak 0.3 km/h).
                        if (!volumeTable.TryGetPeak(index,
                                out peakSpeed, out peakValue) ||
                            peakValue < 0.3 ||
                            peakSpeed <= Math.Max(speedKmh, 1.5) ||
                            peakSpeed > speedKmh + 30.0 ||
                            peakSpeed >= floorPeakSpeed ||
                            MotorSampleForIndex(index) == null)
                            continue;
                        floorIndex = index;
                        floorPeakSpeed = peakSpeed;
                    }
                    if (floorIndex >= 0)
                    {
                        SoundSample sample =
                            MotorSampleForIndex(floorIndex);
                        double floorVolume = sample.Measured
                            ? BveMotorAudioGain.DbToLinear(
                                    floorTargetDb - sample.RmsDb) *
                                notchFactor /
                                Math.Max(0.05, sample.ClipGain)
                            : 0.30 * notchFactor * masterGain /
                                Math.Max(0.05, sample.ClipGain);
                        double existing;
                        if (!targets.TryGetValue(floorIndex,
                                out existing) ||
                            existing < floorVolume)
                            targets[floorIndex] = floorVolume;
                        double pitch;
                        if (!pitches.TryGetValue(floorIndex,
                                out pitch) || pitch < 0.35)
                            pitches[floorIndex] = 0.35;
                    }
                }
            }

            var active = new List<string>();
            var seen = new HashSet<int>();
            double volumeBlend = dt > 0f
                ? 1.0 - Math.Exp(-dt / 0.08) : 1.0;
            foreach (KeyValuePair<int, double> pair in targets)
            {
                int index = pair.Key;
                seen.Add(index);
                float targetVolume = Mathf.Clamp01((float)pair.Value);
                float volume;
                if (!motorBandVolumes.TryGetValue(index, out volume))
                    volume = 0f;
                volume += (targetVolume - volume) *
                    (float)volumeBlend;
                if (targetVolume <= 0f && volume < 0.001f)
                    volume = 0f;
                motorBandVolumes[index] = volume;

                double pitch;
                if (!pitches.TryGetValue(index, out pitch))
                    pitch = 1.0;
                // Unity AudioSource.pitch is limited to [-3, 3];
                // the 7300系 chopper band extrapolates past that at
                // speed, so clamp at the API limit rather than the
                // previous 2.5. Smoothing in the log domain keeps
                // pitch glides even.
                float targetLogPitch = (float)Math.Log(
                    Math.Max(0.05, Math.Min(3.0, pitch)));
                float logPitch;
                if (!motorBandLogPitches.TryGetValue(index,
                        out logPitch))
                    logPitch = targetLogPitch;
                logPitch += (targetLogPitch - logPitch) *
                    (float)volumeBlend;
                motorBandLogPitches[index] = logPitch;

                AudioSource source;
                if (volume <= 0f)
                {
                    if (motorBandSources.TryGetValue(index,
                            out source))
                        StopLoop(source);
                    continue;
                }
                SoundSample sample = MotorSampleForIndex(index);
                if (sample == null)
                    continue;
                if (!motorBandSources.TryGetValue(index, out source))
                {
                    source = CreateSource("Motor Band " + index, true);
                    motorBandSources[index] = source;
                }
                SetLoopClip(source, sample.Clip);
                source.volume = volume;
                source.pitch = (float)Math.Exp(logPitch);
                if (targetVolume > 0.003f)
                    active.Add("帯域" + index + " 音量" +
                        volume.ToString("0.00") + " pitch" +
                        source.pitch.ToString("0.00"));
            }
            // Bands outside the current table/mode fade out through
            // the same smoothing instead of stopping abruptly.
            var fading = new List<int>();
            foreach (KeyValuePair<int, AudioSource> pair in
                motorBandSources)
                if (!seen.Contains(pair.Key))
                    fading.Add(pair.Key);
            for (int i = 0; i < fading.Count; i++)
            {
                int index = fading[i];
                float volume;
                if (!motorBandVolumes.TryGetValue(index, out volume))
                    volume = 0f;
                volume += (0f - volume) * (float)volumeBlend;
                if (volume < 0.001f)
                    volume = 0f;
                motorBandVolumes[index] = volume;
                AudioSource source = motorBandSources[index];
                if (volume <= 0f)
                    StopLoop(source);
                else
                    source.volume = volume;
            }
            motorDiagnostic = "モーター音: " + mode +
                " メイクアップ+" +
                motorMakeupDb.ToString("0.0") + "dB " +
                (active.Count > 0
                    ? string.Join(", ", active.ToArray())
                    : (coasting
                        ? "ギア/ファン帯域なし"
                        : (notchFactor <= 0.0
                            ? "停止中(電気ブレーキ失効)"
                            : "テーブル帯域なし/読込中")));
        }

        private void SetLoopClip(AudioSource source, AudioClip clip)
        {
            if (source == null || clip == null) return;
            // Only (re)start when the clip changes; restarting whenever
            // isPlaying has not yet latched can pin playback at frame 0.
            if (source.clip != clip)
            {
                source.Stop();
                source.clip = clip;
                source.Play();
            }
            else if (!source.isPlaying)
                source.Play();
        }

        private void StopLoop(AudioSource source)
        {
            if (source != null && source.isPlaying) source.Stop();
        }

        private static bool IsSection(BveVehicleSoundEntry entry, string section)
        {
            return entry != null && String.Equals(entry.Section, section,
                StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsJointSection(BveVehicleSoundEntry entry)
        {
            return IsSection(entry, "Joint") ||
                IsSection(entry, "Switch");
        }

        private static bool IsBrakeSection(BveVehicleSoundEntry entry)
        {
            return IsSection(entry, "Brake") ||
                IsSection(entry, "Brake Handle") ||
                IsSection(entry, "BrakeHandle") ||
                IsSection(entry, "AirSpring");
        }

        public string BuildDiagnosticSummary()
        {
            string playing = string.Empty;
            bool motorPlaying = motorSource != null && motorSource.isPlaying;
            if (!motorPlaying)
                foreach (AudioSource band in motorBandSources.Values)
                    if (band != null && band.isPlaying && band.volume > 0.003f)
                    {
                        motorPlaying = true;
                        break;
                    }
            if (motorPlaying) playing += "モーター ";
            if (runSource != null && runSource.isPlaying) playing += "走行音 ";
            if (brakeSource != null && brakeSource.isPlaying) playing += "ブレーキ ";
            if (hornSource != null && hornSource.isPlaying) playing += "警笛 ";
            if (flangeSource != null && flangeSource.isPlaying &&
                flangeVolume > 0.01f) playing += "フランジ ";
            return "音声: 読込 " + loadedClipCount + "/" + requestedClipCount +
                "件, 失敗 " + failedClipCount + "件" +
                (playing.Length > 0 ? ", 再生中 " + playing.Trim() : ", 再生なし") +
                (lastLoadError.Length > 0 ? ", 直近失敗: " + lastLoadError : string.Empty) +
                "\n" + motorDiagnostic +
                "\n" + BuildTrackNoiseDiagnostic() +
                "\n" + BuildFlangeDiagnostic();
        }

        // One screenshot must tell apart: which band the map selected,
        // which band is actually looping (fallback while decoding or
        // when the vehicle lacks the band), and whether joint sounds
        // are firing.
        private string BuildTrackNoiseDiagnostic()
        {
            if (runEntries.Count == 0 && jointEntries.Count == 0)
                return "走行・継目音: 車両に[Run]/[Joint]定義なし";
            string bandText;
            if (currentRunIndex < 0)
                bandText = "帯域 未指定(最低帯域" +
                    (lowestRunKey ?? "なし") + ")";
            else
            {
                string key = currentRunIndex.ToString(
                    System.Globalization.CultureInfo.InvariantCulture);
                string playingKey = PlayingRunKey();
                bandText = "帯域" + key;
                if (!runEntries.ContainsKey(key))
                    bandText += "は車両に未定義→帯域" +
                        (playingKey ?? "なし") + "で代替";
                else if (playingKey == key)
                    bandText += runSource != null && runSource.isPlaying
                        ? " 再生中" : " 読込済み(停止中)";
                else if (runLoadingKeys.Contains(key))
                    bandText += " 読込中(現在は帯域" +
                        (playingKey ?? "なし") + ")";
                else
                    bandText += " 未読込";
            }
            string nextJoint = string.Empty;
            BveTrackNoiseEvent next = trackNoiseConfigured
                ? trackNoiseScheduler.NextJointEvent : null;
            if (next != null)
                nextJoint = ", 次の継目 @" +
                    next.TrackPosition.ToString("0") + "m";
            return "走行・継目音: " + bandText +
                " (読込 " + runClips.Count + "/" + runEntries.Count +
                "帯域), 継目 再生" + jointPlayedCount + "件" +
                (jointMissedCount > 0
                    ? "・未定義" + jointMissedCount + "件" : string.Empty) +
                (lastJointKey.Length > 0
                    ? " 直近" + lastJointKey : string.Empty) +
                nextJoint;
        }

        // One screenshot must tell apart: which flange index the map
        // selected, whether this vehicle defines it, the curve
        // radius the runtime thinks it is on, and the resulting
        // volume (straight track is silent by design).
        private string BuildFlangeDiagnostic()
        {
            if (flangeEntries.Count == 0)
                return "フランジ音: 車両に[Flange]定義なし";
            string bandText;
            if (currentFlangeIndex < 0)
                bandText = "帯域 未指定(最低帯域" +
                    (lowestFlangeKey ?? "なし") + ")";
            else
            {
                string key = currentFlangeIndex.ToString(
                    System.Globalization.CultureInfo.InvariantCulture);
                string playingKey = PlayingFlangeKey();
                bandText = "帯域" + key;
                if (!flangeEntries.ContainsKey(key))
                    bandText += "は車両に未定義→帯域" +
                        (playingKey ?? "なし") + "で代替";
                else if (flangeLoadingKeys.Contains(key))
                    bandText += " 読込中";
                else if (playingKey == key)
                    bandText += " 読込済み";
                else
                    bandText += " 未読込";
            }
            double curvature = Math.Abs(currentCurvature);
            string curveText = curvature <=
                    BveFlangeNoiseGain.SilentCurvature
                ? "直線(無音)"
                : "R約" + Math.Round(1.0 / curvature).ToString(
                    System.Globalization.CultureInfo.InvariantCulture) +
                    "m";
            return "フランジ音: " + bandText +
                " (読込 " + flangeClips.Count + "/" +
                flangeEntries.Count + "帯域), " + curveText +
                ", 音量" + Math.Round(flangeVolume * 100f).ToString(
                    System.Globalization.CultureInfo.InvariantCulture) +
                "%";
        }

        private void RequestClip(BveVehicleSoundEntry entry, string target, string key)
        {
            string path = entry.ResolvedPath;
            // Motor clips are peak-normalized at decode, so they must
            // not share a clip with another section referencing the
            // same file (1000系 motor band 12 is also a [Run] file):
            // the pre-amplification would leak into the run loop.
            bool isMotor = target == "Motor";
            AudioClip cached;
            if (!isMotor && path != null &&
                clipsByPath.TryGetValue(path, out cached) &&
                cached != null)
            {
                AssignClip(cached, target, key);
                return;
            }
            requestedClipCount++;
            if (String.Equals(Path.GetExtension(path), ".wav",
                    StringComparison.OrdinalIgnoreCase))
            {
                byte[] bytes = null;
                try
                {
                    bytes = scenarioTree != null
                        ? scenarioTree.ReadAllBytes(path)
                        : File.ReadAllBytes(path);
                }
                catch (Exception ex)
                {
                    NoteLoadFailure(target, key,
                        Path.GetFileName(path) + ": " + ex.Message);
                    return;
                }
                BveWavDecoder.Result decoded;
                string diagnostic;
                if (!BveWavDecoder.TryDecode(bytes, out decoded, out diagnostic))
                {
                    NoteLoadFailure(target, key,
                        Path.GetFileName(path) + ": " + diagnostic);
                    return;
                }
                SoundSample measured = null;
                if (isMotor)
                {
                    double rmsDb, peakDb;
                    double clipGain =
                        BveMotorAudioGain.PrepareMotorSamples(
                            decoded.Samples, decoded.Channels,
                            decoded.SampleRate, out rmsDb, out peakDb);
                    measured = new SoundSample
                    {
                        RmsDb = rmsDb,
                        PeakDb = peakDb,
                        ClipGain = clipGain,
                        Measured = true
                    };
                }
                AudioClip clip = AudioClip.Create(
                    Path.GetFileNameWithoutExtension(path),
                    decoded.Frames, decoded.Channels, decoded.SampleRate, false);
                clip.SetData(decoded.Samples, 0);
                loadedClipCount++;
                AssignClip(clip, target, key,
                    isMotor ? null : path, measured);
                return;
            }
            StartCoroutine(LoadClip(path, target, key));
        }

        private void NoteLoadFailure(string target, string key, string message)
        {
            failedClipCount++;
            lastLoadError = message;
            if (target == "Run" && key != null)
                runLoadingKeys.Remove(key);
            if (target == "Flange" && key != null)
                flangeLoadingKeys.Remove(key);
        }

        private void AssignClip(AudioClip clip, string target, string key,
            string path = null, SoundSample measured = null)
        {
            if (clip != null)
            {
                ownedClips.Add(clip);
                if (!String.IsNullOrEmpty(path))
                    clipsByPath[path] = clip;
            }
            if (target == "HornBegin")
            {
                hornBeginClip = clip;
                if (hornHeld) hornSource.PlayOneShot(clip);
            }
            else if (target == "HornEnd") hornEndClip = clip;
            else if (target == "HornSecondaryBegin")
            {
                hornSecondaryBeginClip = clip;
                if (hornHeld && hornBeginClip == null)
                    hornSource.PlayOneShot(clip);
            }
            else if (target == "HornSecondaryEnd")
                hornSecondaryEndClip = clip;
            else if (target == "Run" && key != null)
            {
                runClips[key] = clip;
                runLoadingKeys.Remove(key);
            }
            else if (target == "Joint" && key != null)
                jointClips[key] = clip;
            else if (target == "Flange" && key != null)
            {
                flangeClips[key] = clip;
                flangeLoadingKeys.Remove(key);
            }
            else if (target == "Motor")
            {
                SoundSample sample = measured ?? new SoundSample();
                sample.Key = key ?? String.Empty;
                sample.Clip = clip;
                motorSamples.Add(sample);
                RefreshMotorMakeupTarget();
            }
            else if (target == "Brake" && key != null)
                brakeClips[key] = clip;
            else if (target == "Door" && key != null)
                doorClips[key] = clip;
        }

        // Recomputes the makeup target from every band measured so
        // far. Non-WAV motor clips are not measured (no sample
        // access on that path) and keep clip gain 1, so their
        // source volume simply caps at 1.
        private void RefreshMotorMakeupTarget()
        {
            if (motorTables == null || !motorTables.HasPowerTable)
                return;
            var rms = new Dictionary<int, double>();
            var peak = new Dictionary<int, double>();
            for (int i = 0; i < motorSamples.Count; i++)
            {
                int index;
                if (!motorSamples[i].Measured ||
                    !Int32.TryParse(motorSamples[i].Key, out index))
                    continue;
                rms[index] = motorSamples[i].RmsDb;
                peak[index] = motorSamples[i].PeakDb;
            }
            if (rms.Count > 0)
                motorMakeupTargetDb =
                    BveMotorAudioGain.ComputeMakeupDb(
                        motorTables, rms, peak);
        }

        private IEnumerator LoadClip(string path, string target, string key)
        {
            if (!File.Exists(path)) yield break;
            AudioType audioType = GetAudioType(Path.GetExtension(path));
            if (audioType == AudioType.UNKNOWN) yield break;

            string uri;
            try { uri = new Uri(Path.GetFullPath(path)).AbsoluteUri; }
            catch (Exception ex)
            {
                Debug.LogWarning("[BVE Audio] 音声パスが不正です: " + ex.Message, this);
                yield break;
            }

            using (UnityWebRequest request =
                UnityWebRequestMultimedia.GetAudioClip(uri, audioType))
            {
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    NoteLoadFailure(target, key,
                        Path.GetFileName(path) + ": " + request.error);
                    yield break;
                }

                AudioClip clip = DownloadHandlerAudioClip.GetContent(request);
                if (clip == null)
                {
                    NoteLoadFailure(target, key,
                        Path.GetFileName(path) + ": デコード失敗");
                    yield break;
                }
                clip.name = Path.GetFileNameWithoutExtension(path);
                loadedClipCount++;
                AssignClip(clip, target, key, path);
            }
        }

        private static AudioType GetAudioType(string extension)
        {
            if (String.Equals(extension, ".wav", StringComparison.OrdinalIgnoreCase)) return AudioType.WAV;
            if (String.Equals(extension, ".ogg", StringComparison.OrdinalIgnoreCase)) return AudioType.OGGVORBIS;
            if (String.Equals(extension, ".mp3", StringComparison.OrdinalIgnoreCase)) return AudioType.MPEG;
            if (String.Equals(extension, ".aif", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(extension, ".aiff", StringComparison.OrdinalIgnoreCase)) return AudioType.AIFF;
            return AudioType.UNKNOWN;
        }

        private void StopAndClearSources()
        {
            if (hornSource != null)
            {
                hornSource.Stop();
                hornSource.clip = null;
            }
            if (motorSource != null)
            {
                motorSource.Stop();
                motorSource.clip = null;
            }
            foreach (AudioSource band in motorBandSources.Values)
            {
                if (band == null) continue;
                band.Stop();
                band.clip = null;
            }
            if (runSource != null)
            {
                runSource.Stop();
                runSource.clip = null;
            }
            if (brakeSource != null)
            {
                brakeSource.Stop();
                brakeSource.clip = null;
            }
            if (jointSource != null)
            {
                jointSource.Stop();
                jointSource.clip = null;
            }
            if (flangeSource != null)
            {
                flangeSource.Stop();
                flangeSource.clip = null;
            }
            if (doorSource != null)
            {
                doorSource.Stop();
                doorSource.clip = null;
            }
        }

        private void ReleaseLoadedClips()
        {
            // Clips can be shared between keys (same file), so destroy
            // each owned clip exactly once via the ownership set.
            foreach (AudioClip clip in ownedClips)
                if (clip != null) Destroy(clip);
            ownedClips.Clear();
            clipsByPath.Clear();

            hornBeginClip = null;
            hornEndClip = null;
            hornSecondaryBeginClip = null;
            hornSecondaryEndClip = null;
            motorSamples.Clear();
            brakeClips.Clear();
            doorClips.Clear();
            runClips.Clear();
            runLoadingKeys.Clear();
            jointClips.Clear();
            flangeClips.Clear();
            flangeLoadingKeys.Clear();
        }

        private void OnDestroy()
        {
            StopAllCoroutines();
            StopAndClearSources();
            ReleaseLoadedClips();
        }
    }
}
