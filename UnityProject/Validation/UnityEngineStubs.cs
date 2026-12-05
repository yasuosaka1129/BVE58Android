using System;
using System.Collections;
using UnityEngine.Networking;

namespace UnityEngine
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class DisallowMultipleComponent : Attribute { }

    public class Object
    {
        public static void Destroy(Object value) { }
    }

    public sealed class Coroutine { }

    public class MonoBehaviour : Object
    {
        public Transform transform { get; } = new Transform();
        protected void StopAllCoroutines() { }
        protected Coroutine StartCoroutine(IEnumerator routine) { return new Coroutine(); }
    }

    public sealed class Transform
    {
        public void SetParent(Transform parent, bool worldPositionStays) { }
    }

    public sealed class GameObject : Object
    {
        public Transform transform { get; } = new Transform();
        public GameObject(string name) { }
        public T AddComponent<T>() where T : new() { return new T(); }
    }

    public sealed class AudioClip : Object
    {
        public string name { get; set; }
    }

    public sealed class AudioSource : Object
    {
        public bool playOnAwake;
        public bool loop;
        public float spatialBlend;
        public float volume;
        public float pitch;
        public AudioClip clip;
        public bool isPlaying { get; private set; }
        public void Stop() { isPlaying = false; }
        public void Play() { isPlaying = true; }
        public void PlayOneShot(AudioClip value) { }
    }

    public enum AudioType { UNKNOWN, AIFF, MPEG, OGGVORBIS, WAV }

    public static class Mathf
    {
        public static float Max(float a, float b) { return Math.Max(a, b); }
        public static int Max(int a, int b) { return Math.Max(a, b); }
        public static float Clamp01(float value) { return Math.Max(0f, Math.Min(1f, value)); }
        public static float Clamp(float value, float min, float max)
        {
            return Math.Max(min, Math.Min(max, value));
        }
    }

    public static class Debug
    {
        public static void LogWarning(string message, Object context) { }
    }
}

namespace UnityEngine.Networking
{
    public sealed class UnityWebRequest : IDisposable
    {
        public enum Result { InProgress, Success, ConnectionError, ProtocolError, DataProcessingError }
        public Result result { get; set; }
        public string error { get; set; }
        public IEnumerator SendWebRequest() { yield break; }
        public void Dispose() { }
    }

    public static class UnityWebRequestMultimedia
    {
        public static UnityWebRequest GetAudioClip(string uri, UnityEngine.AudioType type)
        {
            return new UnityWebRequest();
        }
    }

    public static class DownloadHandlerAudioClip
    {
        public static UnityEngine.AudioClip GetContent(UnityWebRequest request)
        {
            return new UnityEngine.AudioClip();
        }
    }
}
