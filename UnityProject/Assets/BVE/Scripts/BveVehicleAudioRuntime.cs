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
    /// Loads the basic [Horn] Begin/End samples from a parsed BVE Sound.cfg.
    /// This is an initial audio runtime; it does not yet implement all BVE sound sections.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BveVehicleAudioRuntime : MonoBehaviour
    {
        private AudioSource audioSource;
        private AudioClip hornBeginClip;
        private AudioClip hornEndClip;
        private bool hornHeld;
        private bool configured;

        public bool HasHornAudio
        {
            get { return hornBeginClip != null || hornEndClip != null; }
        }

        private void Awake()
        {
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.loop = false;
            audioSource.spatialBlend = 0f;
            audioSource.volume = 1f;
        }

        public void Configure(IList<BveVehicleSoundEntry> entries)
        {
            StopAllCoroutines();
            hornBeginClip = null;
            hornEndClip = null;
            hornHeld = false;
            configured = true;

            if (entries == null) return;
            for (int i = 0; i < entries.Count; i++)
            {
                BveVehicleSoundEntry entry = entries[i];
                if (entry == null || !entry.Exists || String.IsNullOrEmpty(entry.ResolvedPath) ||
                    !String.Equals(entry.Section, "Horn", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (String.Equals(entry.Key, "Begin", StringComparison.OrdinalIgnoreCase))
                    StartCoroutine(LoadClip(entry.ResolvedPath, true));
                else if (String.Equals(entry.Key, "End", StringComparison.OrdinalIgnoreCase))
                    StartCoroutine(LoadClip(entry.ResolvedPath, false));
            }
        }

        public void SetHornHeld(bool held)
        {
            if (hornHeld == held) return;
            hornHeld = held;
            if (!configured || audioSource == null) return;

            if (held)
            {
                if (hornBeginClip != null) audioSource.PlayOneShot(hornBeginClip);
            }
            else
            {
                if (hornEndClip != null) audioSource.PlayOneShot(hornEndClip);
            }
        }

        private IEnumerator LoadClip(string path, bool isBegin)
        {
            if (!File.Exists(path)) yield break;

            AudioType audioType = GetAudioType(Path.GetExtension(path));
            if (audioType == AudioType.UNKNOWN) yield break;

            string uri;
            try { uri = new Uri(Path.GetFullPath(path)).AbsoluteUri; }
            catch (Exception ex)
            {
                Debug.LogWarning("[BVE Audio] 音声ファイルのパスが不正です: " + ex.Message, this);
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
                if (clip == null)
                {
                    Debug.LogWarning("[BVE Audio] 音声データが空です: " +
                        Path.GetFileName(path), this);
                    yield break;
                }

                clip.name = Path.GetFileNameWithoutExtension(path);
                if (isBegin)
                {
                    hornBeginClip = clip;
                    if (hornHeld && audioSource != null)
                        audioSource.PlayOneShot(hornBeginClip);
                }
                else
                {
                    hornEndClip = clip;
                }
            }
        }

        private static AudioType GetAudioType(string extension)
        {
            if (String.Equals(extension, ".wav", StringComparison.OrdinalIgnoreCase))
                return AudioType.WAV;
            if (String.Equals(extension, ".ogg", StringComparison.OrdinalIgnoreCase))
                return AudioType.OGGVORBIS;
            if (String.Equals(extension, ".mp3", StringComparison.OrdinalIgnoreCase))
                return AudioType.MPEG;
            if (String.Equals(extension, ".aif", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(extension, ".aiff", StringComparison.OrdinalIgnoreCase))
                return AudioType.AIFF;
            return AudioType.UNKNOWN;
        }

        private void OnDestroy()
        {
            if (audioSource != null) audioSource.Stop();
            if (hornBeginClip != null) Destroy(hornBeginClip);
            if (hornEndClip != null) Destroy(hornEndClip);
        }
    }
}
