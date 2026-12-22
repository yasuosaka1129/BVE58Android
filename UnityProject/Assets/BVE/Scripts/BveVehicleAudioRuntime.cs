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
    /// Initial BVE vehicle audio playback for [Horn], [Motor], and [Run].
    /// Full BVE sound timing, pitch curves, and sound-position commands are not implemented yet.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BveVehicleAudioRuntime : MonoBehaviour
    {
        private sealed class SoundSample
        {
            public string Key;
            public AudioClip Clip;
        }

        private AudioSource hornSource;
        private AudioSource motorSource;
        private AudioSource runSource;
        private AudioClip hornBeginClip;
        private AudioClip hornEndClip;
        private AudioClip hornSecondaryBeginClip;
        private AudioClip hornSecondaryEndClip;
        private readonly List<SoundSample> motorSamples = new List<SoundSample>();
        private AudioClip runClip;
        private bool hornHeld;
        private bool configured;
        private bool runLoadRequested;
        private string runKeyToLoad;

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
            hornSource = CreateSource("Horn Audio", false);
            // CreateSource starts muted; motor/run volumes are driven by
            // UpdateTrainState but the horn needs a fixed audible level.
            hornSource.volume = 0.9f;
            motorSource = CreateSource("Motor Audio", true);
            runSource = CreateSource("Running Audio", true);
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
            StopAllCoroutines();
            StopAndClearSources();
            ReleaseLoadedClips();
            hornHeld = false;
            runLoadRequested = false;
            configured = true;

            if (entries == null) return;
            runKeyToLoad = SelectRunKey(entries);
            for (int i = 0; i < entries.Count; i++)
            {
                BveVehicleSoundEntry entry = entries[i];
                if (entry == null || !entry.Exists || String.IsNullOrEmpty(entry.ResolvedPath))
                    continue;

                if (String.Equals(entry.Section, "Horn", StringComparison.OrdinalIgnoreCase))
                {
                    // BVE 5.8 vehicle sound uses Primary/Secondary (+Release);
                    // Begin/End is the older spelling kept for compatibility.
                    if (IsKey(entry, "Primary") || IsKey(entry, "Begin"))
                        StartCoroutine(LoadClip(entry.ResolvedPath, "HornBegin", null));
                    else if (IsKey(entry, "PrimaryRelease") || IsKey(entry, "End"))
                        StartCoroutine(LoadClip(entry.ResolvedPath, "HornEnd", null));
                    else if (IsKey(entry, "Secondary"))
                        StartCoroutine(LoadClip(entry.ResolvedPath, "HornSecondaryBegin", null));
                    else if (IsKey(entry, "SecondaryRelease"))
                        StartCoroutine(LoadClip(entry.ResolvedPath, "HornSecondaryEnd", null));
                }
                else if (String.Equals(entry.Section, "Motor", StringComparison.OrdinalIgnoreCase))
                {
                    StartCoroutine(LoadClip(entry.ResolvedPath, "Motor", entry.Key));
                }
                else if (String.Equals(entry.Section, "Run", StringComparison.OrdinalIgnoreCase))
                {
                    // Run keys are rolling-noise bands selected by the map;
                    // until band switching exists, load only the lowest band
                    // (each band can be tens of seconds of stereo audio).
                    if (entry.Key == runKeyToLoad && !runLoadRequested)
                    {
                        runLoadRequested = true;
                        StartCoroutine(LoadClip(entry.ResolvedPath, "Run", entry.Key));
                    }
                }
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

        /// <summary>Silences loops while the simulation is paused.</summary>
        public void SetPaused(bool paused)
        {
            if (!paused) return;
            StopLoop(motorSource);
            StopLoop(runSource);
            if (hornSource != null) hornSource.Stop();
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

            AudioClip selectedMotor = SelectMotorClip(powerNotch);
            if (powerNotch > 0 && selectedMotor != null)
                SetLoopClip(motorSource, selectedMotor);
            else
                StopLoop(motorSource);
            motorSource.volume = powerNotch > 0
                ? Mathf.Clamp01(0.12f + powerNotch * 0.12f) : 0f;
            motorSource.pitch = Mathf.Clamp(0.8f + speedMps * 0.012f, 0.8f, 1.45f);

            if (speedMps > 0.8f && runClip != null)
                SetLoopClip(runSource, runClip);
            else
                StopLoop(runSource);
            runSource.volume = Mathf.Clamp01(speedMps / 18f) * 0.55f;
            runSource.pitch = Mathf.Clamp(0.75f + speedMps * 0.018f, 0.75f, 1.5f);
        }

        private AudioClip SelectMotorClip(int notch)
        {
            if (motorSamples.Count == 0) return null;
            SoundSample best = null;
            int bestKey = Int32.MinValue;
            for (int i = 0; i < motorSamples.Count; i++)
            {
                int sampleNotch;
                if (!Int32.TryParse(motorSamples[i].Key, out sampleNotch)) continue;
                if (sampleNotch <= notch && sampleNotch >= bestKey)
                {
                    best = motorSamples[i];
                    bestKey = sampleNotch;
                }
            }
            if (best == null)
            {
                for (int i = 0; i < motorSamples.Count; i++)
                    if (motorSamples[i].Clip != null) return motorSamples[i].Clip;
                return null;
            }
            return best.Clip;
        }

        private void SetLoopClip(AudioSource source, AudioClip clip)
        {
            if (source == null || clip == null) return;
            if (source.clip != clip || !source.isPlaying)
            {
                source.Stop();
                source.clip = clip;
                source.Play();
            }
        }

        private void StopLoop(AudioSource source)
        {
            if (source != null && source.isPlaying) source.Stop();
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
                    Debug.LogWarning("[BVE Audio] 音声を読み込めません: " +
                        Path.GetFileName(path) + " / " + request.error, this);
                    yield break;
                }

                AudioClip clip = DownloadHandlerAudioClip.GetContent(request);
                if (clip == null) yield break;
                clip.name = Path.GetFileNameWithoutExtension(path);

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
                else if (target == "Run") runClip = clip;
                else if (target == "Motor")
                    motorSamples.Add(new SoundSample { Key = key ?? String.Empty, Clip = clip });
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
            if (runSource != null)
            {
                runSource.Stop();
                runSource.clip = null;
            }
        }

        private void ReleaseLoadedClips()
        {
            if (hornBeginClip != null) Destroy(hornBeginClip);
            if (hornEndClip != null) Destroy(hornEndClip);
            if (hornSecondaryBeginClip != null) Destroy(hornSecondaryBeginClip);
            if (hornSecondaryEndClip != null) Destroy(hornSecondaryEndClip);
            if (runClip != null) Destroy(runClip);
            for (int i = 0; i < motorSamples.Count; i++)
            {
                if (motorSamples[i] != null && motorSamples[i].Clip != null)
                    Destroy(motorSamples[i].Clip);
            }

            hornBeginClip = null;
            hornEndClip = null;
            hornSecondaryBeginClip = null;
            hornSecondaryEndClip = null;
            runClip = null;
            motorSamples.Clear();
        }

        private void OnDestroy()
        {
            StopAllCoroutines();
            StopAndClearSources();
            ReleaseLoadedClips();
        }
    }
}
