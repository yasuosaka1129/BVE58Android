using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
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
        private AudioSource brakeSource;
        private AudioClip hornBeginClip;
        private AudioClip hornEndClip;
        private readonly List<SoundSample> motorSamples = new List<SoundSample>();
        private readonly List<SoundSample> runSamples = new List<SoundSample>();
        private AudioClip brakeClip;
        private bool hornHeld;
        private bool configured;

        public bool HasHornAudio
        {
            get { return hornBeginClip != null || hornEndClip != null; }
        }

        private void Awake()
        {
            hornSource = CreateSource("Horn Audio", false);
            motorSource = CreateSource("Motor Audio", true);
            runSource = CreateSource("Running Audio", true);
            brakeSource = CreateSource("Brake Audio", true);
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
            // Reconfiguration can happen when the user loads another vehicle.
            // Release the previous vehicle's clips before starting new requests.
            StopAllCoroutines();
            StopAndClearSources();
            ReleaseLoadedClips();
            hornBeginClip = null;
            hornEndClip = null;
            brakeClip = null;
            motorSamples.Clear();
            runSamples.Clear();
            hornHeld = false;
            configured = true;
            hornSource.Stop();
            motorSource.Stop();
            runSource.Stop();
            brakeSource.Stop();

            if (entries == null) return;
            for (int i = 0; i < entries.Count; i++)
            {
                BveVehicleSoundEntry entry = entries[i];
                if (entry == null || !entry.Exists || String.IsNullOrEmpty(entry.ResolvedPath))
                    continue;

                if (String.Equals(entry.Section, "Horn", StringComparison.OrdinalIgnoreCase))
                {
                    if (String.Equals(entry.Key, "Begin", StringComparison.OrdinalIgnoreCase))
                        StartCoroutine(LoadClip(entry.ResolvedPath, "HornBegin", null));
                    else if (String.Equals(entry.Key, "End", StringComparison.OrdinalIgnoreCase))
                        StartCoroutine(LoadClip(entry.ResolvedPath, "HornEnd", null));
                }
                else if (String.Equals(entry.Section, "Motor", StringComparison.OrdinalIgnoreCase))
                {
                    StartCoroutine(LoadClip(entry.ResolvedPath, "Motor", entry.Key));
                }
                else if (String.Equals(entry.Section, "Run", StringComparison.OrdinalIgnoreCase))
                {
                    StartCoroutine(LoadClip(entry.ResolvedPath, "Run", entry.Key));
                }
                else if (String.Equals(entry.Section, "Brake", StringComparison.OrdinalIgnoreCase))
                {
                    if (brakeClip == null)
                        StartCoroutine(LoadClip(entry.ResolvedPath, "Brake", entry.Key));
                }
            }
        }

        public void SetHornHeld(bool held)
        {
            if (hornHeld == held) return;
            hornHeld = held;
            if (!configured || hornSource == null) return;
            AudioClip clip = held ? hornBeginClip : hornEndClip;
            if (clip != null) hornSource.PlayOneShot(clip);
        }

        /// <summary>Updates the prototype motor and rolling loops from current train state.</summary>
        public void UpdateTrainState(float speedMps, int powerNotch, int brakeNotch, int brakeNotchCount)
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

            AudioClip selectedRun = SelectRunClip(speedMps * 3.6f);
            if (speedMps > 0.8f && selectedRun != null)
                SetLoopClip(runSource, selectedRun);
            else
                StopLoop(runSource);
            runSource.volume = Mathf.Clamp01(speedMps / 18f) * 0.55f;
            runSource.pitch = Mathf.Clamp(0.75f + speedMps * 0.018f, 0.75f, 1.5f);

            bool brakingWhileMoving = brakeNotch > 0 && speedMps > 0.8f && brakeClip != null;
            if (brakingWhileMoving)
                SetLoopClip(brakeSource, brakeClip);
            else
                StopLoop(brakeSource);
            brakeSource.volume = brakingWhileMoving
                ? Mathf.Clamp01((float)brakeNotch / Mathf.Max(1, brakeNotchCount)) * 0.65f : 0f;
            brakeSource.pitch = Mathf.Clamp(0.9f + speedMps * 0.006f, 0.9f, 1.25f);
        }

        // BVE [Run] entries are speed-indexed; select the highest threshold not
        // exceeding the current speed. Invalid/non-numeric keys safely fall back.
        private AudioClip SelectRunClip(float speedKmh)
        {
            if (runSamples.Count == 0) return null;
            SoundSample best = null;
            float bestThreshold = Single.NegativeInfinity;
            for (int i = 0; i < runSamples.Count; i++)
            {
                float threshold;
                if (!Single.TryParse(runSamples[i].Key, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out threshold)) continue;
                if (threshold <= speedKmh && threshold >= bestThreshold)
                {
                    best = runSamples[i];
                    bestThreshold = threshold;
                }
            }
            if (best != null) return best.Clip;

            // Before the first speed threshold, use the lowest numeric band rather
            // than whichever asynchronous audio request happened to finish first.
            SoundSample lowest = null;
            float lowestThreshold = Single.PositiveInfinity;
            for (int i = 0; i < runSamples.Count; i++)
            {
                float threshold;
                if (!Single.TryParse(runSamples[i].Key, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out threshold)) continue;
                if (threshold < lowestThreshold)
                {
                    lowest = runSamples[i];
                    lowestThreshold = threshold;
                }
            }
            if (lowest != null) return lowest.Clip;
            for (int i = 0; i < runSamples.Count; i++)
                if (runSamples[i].Clip != null) return runSamples[i].Clip;
            return null;
        }

        private AudioClip SelectMotorClip(int notch)
        {
            if (motorSamples.Count == 0) return null;
            SoundSample best = null;
            int bestKey = Int32.MinValue;
            for (int i = 0; i < motorSamples.Count; i++)
            {
                int sampleNotch;
                if (!Int32.TryParse(motorSamples[i].Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out sampleNotch)) continue;
                if (sampleNotch <= notch && sampleNotch >= bestKey)
                {
                    best = motorSamples[i];
                    bestKey = sampleNotch;
                }
            }
            if (best != null) return best.Clip;

            // If the current notch is below every declared sample, choose the
            // lowest numeric notch deterministically (loads complete asynchronously).
            SoundSample lowest = null;
            int lowestKey = Int32.MaxValue;
            for (int i = 0; i < motorSamples.Count; i++)
            {
                int sampleNotch;
                if (!Int32.TryParse(motorSamples[i].Key, NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out sampleNotch)) continue;
                if (sampleNotch < lowestKey)
                {
                    lowest = motorSamples[i];
                    lowestKey = sampleNotch;
                }
            }
            if (lowest != null) return lowest.Clip;
            for (int i = 0; i < motorSamples.Count; i++)
                if (motorSamples[i].Clip != null) return motorSamples[i].Clip;
            return null;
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
                else if (target == "Run")
                    runSamples.Add(new SoundSample { Key = key ?? String.Empty, Clip = clip });
                else if (target == "Brake") brakeClip = clip;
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
            if (brakeSource != null)
            {
                brakeSource.Stop();
                brakeSource.clip = null;
            }
        }

        private void ReleaseLoadedClips()
        {
            if (hornBeginClip != null) Destroy(hornBeginClip);
            if (hornEndClip != null) Destroy(hornEndClip);
            if (brakeClip != null) Destroy(brakeClip);
            for (int i = 0; i < motorSamples.Count; i++)
                if (motorSamples[i].Clip != null) Destroy(motorSamples[i].Clip);
            for (int i = 0; i < runSamples.Count; i++)
                if (runSamples[i].Clip != null) Destroy(runSamples[i].Clip);
        }

        private void OnDestroy()
        {
            StopAndClearSources();
            ReleaseLoadedClips();
        }
    }
}
