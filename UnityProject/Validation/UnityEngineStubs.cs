using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine.Networking;

namespace UnityEngine.Rendering
{
    public class RenderPipelineAsset : UnityEngine.ScriptableObject { }

    public static class GraphicsSettings
    {
        public static RenderPipelineAsset currentRenderPipeline;
    }
}

namespace UnityEngine
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class DisallowMultipleComponent : Attribute { }

    public enum RuntimeInitializeLoadType { BeforeSceneLoad, AfterSceneLoad }
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class RuntimeInitializeOnLoadMethodAttribute : Attribute
    {
        public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType loadType) { }
    }

    public class Object
    {
        public string name;
        public bool IsDestroyed { get; private set; }
        public static void Destroy(Object value)
        {
            if (value != null) value.IsDestroyed = true;
        }
        public static void DontDestroyOnLoad(Object target) { }
        public static T Instantiate<T>(T original) where T : Object
        {
            GameObject gameObject = original as GameObject;
            return gameObject == null ? original : (T)(Object)gameObject.CloneHierarchy();
        }
    }

    public class ScriptableObject : Object
    {
        public static T CreateInstance<T>() where T : ScriptableObject, new() { return new T(); }
    }

    public sealed class Coroutine { }

    public class MonoBehaviour : Object
    {
        private Transform attachedTransform = new Transform();
        public Transform transform { get { return attachedTransform; } }
        public GameObject gameObject { get; internal set; }
        internal void AttachTransform(Transform value)
        {
            attachedTransform = value ?? new Transform();
        }
        protected void StopAllCoroutines() { }
        protected void StopCoroutine(Coroutine routine) { }
        protected Coroutine StartCoroutine(IEnumerator routine) { return new Coroutine(); }
    }

    public static class Resources
    {
        private static readonly Dictionary<string, Object> ValidationResources =
            new Dictionary<string, Object>();

        public static T Load<T>(string path) where T : Object
        {
            Object resource;
            return !string.IsNullOrEmpty(path) &&
                ValidationResources.TryGetValue(path, out resource)
                    ? resource as T : null;
        }

        public static void SetForValidation(string path, Object resource)
        {
            if (string.IsNullOrEmpty(path)) return;
            if (resource == null)
                ValidationResources.Remove(path);
            else
                ValidationResources[path] = resource;
        }
    }

    public static class Application
    {
        public static string persistentDataPath = ".";
    }

    public static class JsonUtility
    {
        public static string ToJson(object value) { return string.Empty; }
        public static T FromJson<T>(string json) { return default(T); }
    }

    public static class PlayerPrefs
    {
        private static readonly Dictionary<string, int> IntValues =
            new Dictionary<string, int>();
        private static readonly Dictionary<string, string> StringValues =
            new Dictionary<string, string>();
        public static int GetInt(string key, int defaultValue)
        {
            int value;
            return IntValues.TryGetValue(key, out value) ? value : defaultValue;
        }
        public static void SetInt(string key, int value) { IntValues[key] = value; }
        public static string GetString(string key, string defaultValue)
        {
            string value;
            return StringValues.TryGetValue(key, out value) ? value : defaultValue;
        }
        public static void SetString(string key, string value) { StringValues[key] = value; }
        public static void Save() { }
    }
    public static class Time
    {
        public static float unscaledDeltaTime = 1f / 60f;
        public static float deltaTime = 1f / 60f;
    }

    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float x, float y, float width, float height)
        { this.x = x; this.y = y; this.width = width; this.height = height; }
    }
    public enum KeyCode { W, S, X, Z, R, V, A, H, D, UpArrow, DownArrow, LeftArrow, RightArrow }
    public enum TouchPhase { Began, Moved, Stationary, Ended, Canceled }
    public struct Touch
    {
        public int fingerId;
        public Vector2 position;
        public Vector2 deltaPosition;
        public TouchPhase phase;
    }
    public static class Input
    {
        public static int touchCount { get { return 0; } }
        public static Touch GetTouch(int index) { return new Touch(); }
        public static bool GetKeyDown(KeyCode key) { return false; }
        public static bool GetKeyUp(KeyCode key) { return false; }
    }

    public enum ScreenOrientation { Portrait, LandscapeLeft, LandscapeRight, AutoRotation }
    public static class Screen { public static int width = 800; public static int height = 480; public static ScreenOrientation orientation; }

    public sealed class GUIContent
    {
        public static readonly GUIContent none = new GUIContent();
    }
    public enum TextAnchor { UpperLeft, MiddleCenter, MiddleLeft }
    public enum FontStyle { Normal, Bold }
    public sealed class Font : Object
    {
        public static Font CreateDynamicFontFromOSFont(string fontName, int size)
        {
            return string.IsNullOrEmpty(fontName) ? null : new Font { name = fontName };
        }
    }
    public enum ScaleMode { StretchToFill, ScaleAndCrop, ScaleToFit }
    public sealed class GUIStyleState { public Color textColor; }
    public sealed class GUIStyle
    {
        public GUIStyleState normal = new GUIStyleState();
        public int fontSize;
        public FontStyle fontStyle;
        public TextAnchor alignment;
        public bool wordWrap;
        public GUIStyle() { }
        public GUIStyle(GUIStyle other) { }
    }
    public sealed class GUISkin : ScriptableObject
    {
        public Font font;
        public GUIStyle label = new GUIStyle();
        public GUIStyle box = new GUIStyle();
        public GUIStyle button = new GUIStyle();
        public GUIStyle textField = new GUIStyle();
        public GUIStyle textArea = new GUIStyle();
        public GUIStyle scrollView = new GUIStyle();
        public GUIStyle horizontalScrollbar = new GUIStyle();
        public GUIStyle verticalScrollbar = new GUIStyle();
        public GUIStyle horizontalScrollbarThumb = new GUIStyle();
        public GUIStyle verticalScrollbarThumb = new GUIStyle();
    }
    public static class GUI
    {
        public static Matrix4x4 matrix;
        public static Color color = new Color(1f, 1f, 1f, 1f);
        public static bool enabled = true;
        public static GUISkin skin = new GUISkin();
        public static bool Button(Rect position, string text) { return false; }
        public static bool Button(Rect position, GUIContent content) { return false; }
        public static void BeginGroup(Rect position) { }
        public static void EndGroup() { }
        public static void Box(Rect position, string text) { }
        public static void Box(Rect position, GUIContent content) { }
        public static void Label(Rect position, string text) { }
        public static void Label(Rect position, string text, GUIStyle style) { }
        public static string TextField(Rect position, string text) { return text; }
        public static Vector2 BeginScrollView(Rect position, Vector2 scrollPosition, Rect viewRect) { return scrollPosition; }
        public static void EndScrollView() { }
        public static void DrawTexture(Rect position, Texture texture) { }
        public static void DrawTexture(Rect position, Texture texture, ScaleMode mode) { }
        public static void DrawTextureWithTexCoords(Rect position, Texture texture, Rect texCoords) { }
        public static float HorizontalSlider(Rect position, float value, float leftValue, float rightValue) { return value; }
    }
    public static class GUIUtility
    {
        public static void RotateAroundPivot(float angle, Vector2 pivot) { }
    }
    public sealed class Transform
    {
        public string name;
        public Vector3 position;
        public Vector3 localPosition;
        public Vector3 localScale = new Vector3(1f, 1f, 1f);
        public Vector3 forward;
        public Quaternion rotation;
        public Quaternion localRotation;
        public Transform parent;
        public void SetParent(Transform parent, bool worldPositionStays) { this.parent = parent; }
        public void LookAt(Vector3 target) { }
    }

    public sealed class GameObject : Object
    {
        private readonly Dictionary<Type, object> components =
            new Dictionary<Type, object>();
        public Transform transform { get; } = new Transform();
        public static readonly List<GameObject> CreatedInstances =
            new List<GameObject>();
        public string tag;
        public bool activeSelf { get; private set; } = true;
        public bool activeInHierarchy { get { return activeSelf; } }
        public GameObject(string name)
        {
            this.name = name;
            transform.name = name;
            CreatedInstances.Add(this);
        }
        public void SetActive(bool active) { activeSelf = active; }
        public T AddComponent<T>() where T : new()
        {
            T component = new T();
            components[typeof(T)] = component;
            MonoBehaviour behaviour = component as MonoBehaviour;
            if (behaviour != null)
            {
                behaviour.AttachTransform(transform);
                behaviour.gameObject = this;
            }
            return component;
        }
        public T GetComponent<T>() where T : class
        {
            object component;
            return components.TryGetValue(typeof(T), out component)
                ? component as T : null;
        }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
        {
            var result = new List<T>();
            for (int objectIndex = 0; objectIndex < CreatedInstances.Count; objectIndex++)
            {
                GameObject candidate = CreatedInstances[objectIndex];
                if (candidate == null || candidate.IsDestroyed ||
                    (!includeInactive && !candidate.activeSelf))
                    continue;
                Transform current = candidate.transform;
                bool isChild = false;
                while (current != null)
                {
                    if (object.ReferenceEquals(current, transform))
                    {
                        isChild = true;
                        break;
                    }
                    current = current.parent;
                }
                if (!isChild) continue;
                if (typeof(T) == typeof(Transform))
                {
                    result.Add((T)(object)candidate.transform);
                    continue;
                }
                foreach (object component in candidate.components.Values)
                    if (component is T) result.Add((T)component);
            }
            return result.ToArray();
        }

        internal GameObject CloneHierarchy()
        {
            var originals = new List<GameObject>();
            for (int i = 0; i < CreatedInstances.Count; i++)
            {
                GameObject candidate = CreatedInstances[i];
                if (candidate == null || candidate.IsDestroyed) continue;
                Transform current = candidate.transform;
                while (current != null &&
                    !object.ReferenceEquals(current, transform))
                    current = current.parent;
                if (current != null) originals.Add(candidate);
            }

            var objectMap = new Dictionary<GameObject, GameObject>();
            var transformMap = new Dictionary<Transform, Transform>();
            for (int i = 0; i < originals.Count; i++)
            {
                GameObject original = originals[i];
                var clone = new GameObject(original.name);
                clone.activeSelf = original.activeSelf;
                clone.transform.position = original.transform.position;
                clone.transform.localPosition = original.transform.localPosition;
                clone.transform.localScale = original.transform.localScale;
                clone.transform.forward = original.transform.forward;
                clone.transform.rotation = original.transform.rotation;
                clone.transform.localRotation = original.transform.localRotation;
                clone.transform.name = original.transform.name;
                objectMap[original] = clone;
                transformMap[original.transform] = clone.transform;
            }

            for (int i = 0; i < originals.Count; i++)
            {
                GameObject original = originals[i];
                GameObject clone = objectMap[original];
                if (!object.ReferenceEquals(original, this) &&
                    original.transform.parent != null)
                {
                    Transform oldParent = original.transform.parent;
                    for (int parentIndex = 0; parentIndex < originals.Count; parentIndex++)
                    {
                        if (object.ReferenceEquals(
                            originals[parentIndex].transform, oldParent))
                        {
                            clone.transform.SetParent(
                                objectMap[originals[parentIndex]].transform, false);
                            break;
                        }
                    }
                }

                foreach (KeyValuePair<Type, object> pair in original.components)
                {
                    object componentClone;
                    try { componentClone = Activator.CreateInstance(pair.Key, true); }
                    catch { continue; }
                    MonoBehaviour behaviour = componentClone as MonoBehaviour;
                    if (behaviour != null) behaviour.AttachTransform(clone.transform);
                    for (Type currentType = pair.Key;
                        currentType != null &&
                        currentType != typeof(MonoBehaviour) &&
                        currentType != typeof(Object);
                        currentType = currentType.BaseType)
                    {
                        FieldInfo[] fields = currentType.GetFields(
                            BindingFlags.Instance | BindingFlags.Public |
                            BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                        for (int fieldIndex = 0; fieldIndex < fields.Length; fieldIndex++)
                        {
                            FieldInfo field = fields[fieldIndex];
                            if (field.IsStatic || field.IsInitOnly) continue;
                            object value = field.GetValue(pair.Value);
                            Transform sourceTransform = value as Transform;
                            if (sourceTransform != null)
                            {
                                Transform mappedTransform;
                                if (transformMap.TryGetValue(sourceTransform, out mappedTransform))
                                    value = mappedTransform;
                            }
                            else
                            {
                                IDictionary<string, Transform> sourceBindings =
                                    value as IDictionary<string, Transform>;
                                if (sourceBindings != null)
                                {
                                    var mappedBindings =
                                        new Dictionary<string, Transform>(
                                            StringComparer.OrdinalIgnoreCase);
                                    foreach (KeyValuePair<string, Transform> binding
                                        in sourceBindings)
                                    {
                                        Transform mappedTransform;
                                        mappedBindings[binding.Key] =
                                            binding.Value != null &&
                                            transformMap.TryGetValue(
                                                binding.Value, out mappedTransform)
                                                ? mappedTransform : binding.Value;
                                    }
                                    value = mappedBindings;
                                }
                                Transform[] sourceTransforms = value as Transform[];
                                if (sourceTransforms != null)
                                {
                                    var mappedTransforms = new Transform[sourceTransforms.Length];
                                    for (int transformIndex = 0;
                                        transformIndex < sourceTransforms.Length;
                                        transformIndex++)
                                    {
                                        Transform mappedTransform;
                                        mappedTransforms[transformIndex] =
                                            sourceTransforms[transformIndex] != null &&
                                            transformMap.TryGetValue(
                                                sourceTransforms[transformIndex],
                                                out mappedTransform)
                                                ? mappedTransform : sourceTransforms[transformIndex];
                                    }
                                    value = mappedTransforms;
                                }
                            }
                            try { field.SetValue(componentClone, value); }
                            catch { }
                        }
                    }
                    clone.components[pair.Key] = componentClone;
                }
            }
            GameObject result;
            return objectMap.TryGetValue(this, out result) ? result : null;
        }
    }

    // Real Unity API: UnityEngine.CameraClearFlags.
    public enum CameraClearFlags { Skybox = 1, Color = 2, Depth = 3, Nothing = 4 }

    public sealed class Camera : MonoBehaviour
    {
        public static Camera main { get; set; }
        public float fieldOfView;
        public float farClipPlane;
        public Rect rect;
        // Real Unity API: Camera.clearFlags / Camera.backgroundColor.
        public CameraClearFlags clearFlags;
        public Color backgroundColor;
    }

    public enum LightType { Directional, Point, Spot, Area }
    public enum LightShadows { None, Hard, Soft }
    public enum ShadowQuality { Disable, HardOnly, All }
    public enum ShadowResolution { Low, Medium, High, VeryHigh }
    // Real Unity API: UnityEngine.ShadowProjection.
    public enum ShadowProjection { CloseFit, StableFit }
    public enum AnisotropicFiltering { Disable, Enable, ForceEnable }
    // Real Unity API: UnityEngine.ColorSpace.
    public enum ColorSpace { Gamma, Linear }
    public static class QualitySettings
    {
        public static ShadowQuality shadows;
        public static ShadowResolution shadowResolution;
        public static int shadowCascades;
        public static float shadowDistance;
        // Real Unity API: QualitySettings.shadowCascade2Split (float),
        // shadowCascade4Split (Vector3) and shadowProjection
        // (ShadowProjection).
        public static float shadowCascade2Split;
        public static Vector3 shadowCascade4Split;
        public static ShadowProjection shadowProjection;
        public static float lodBias;
        public static int masterTextureLimit;
        public static int antiAliasing;
        public static AnisotropicFiltering anisotropicFiltering;
        // Real Unity API: QualitySettings.asyncUploadTimeSlice (int ms),
        // QualitySettings.asyncUploadBufferSize (int MB) and
        // QualitySettings.activeColorSpace (ColorSpace, read-only).
        public static int asyncUploadTimeSlice;
        public static int asyncUploadBufferSize;
        public static ColorSpace activeColorSpace { get; set; }
    }

    // Real Unity API: UnityEngine.SystemInfo.graphicsDeviceType.
    public static class SystemInfo
    {
        public static UnityEngine.Rendering.GraphicsDeviceType
            graphicsDeviceType { get; set; }
    }
    public sealed class Light : MonoBehaviour
    {
        public LightType type;
        public LightShadows shadows;
        public float shadowStrength;
        public float shadowBias;
        public float shadowNormalBias;
        public float shadowNearPlane;
        // Real Unity API: Light.shadowCustomResolution (int).
        public int shadowCustomResolution;
        public Color color;
        public float intensity;
        public bool enabled = true;
    }

    public static class RenderSettings
    {
        public static Color ambientLight;
        public static UnityEngine.Rendering.AmbientMode ambientMode;
        // Real Unity API: RenderSettings.fog (bool).
        public static bool fog;
    }
    public class Renderer : MonoBehaviour
    {
        public UnityEngine.Rendering.ShadowCastingMode shadowCastingMode;
        public bool receiveShadows;
        public bool enabled = true;
        public Bounds bounds;
    }

    public sealed class MeshFilter : MonoBehaviour
    {
        public Mesh sharedMesh;
    }

    public sealed class MeshRenderer : Renderer
    {
        public Material sharedMaterial;
        public Material[] sharedMaterials;
    }

    public sealed class SkinnedMeshRenderer : Renderer
    {
        public Mesh sharedMesh;
        public Material[] sharedMaterials;
        public Transform[] bones;
        public Transform rootBone;
        public bool updateWhenOffscreen;
    }

    public sealed class Shader : Object
    {
        public static Shader Find(string name)
        {
            return new Shader { name = name };
        }

        // Real Unity API: Shader.SetGlobalColor / Shader.GetGlobalColor
        // and Shader.SetGlobalFloat.
        public static void SetGlobalFloat(string name, float value) { }
        private static readonly Dictionary<string, Color> globalColors =
            new Dictionary<string, Color>();
        public static void SetGlobalColor(string name, Color value)
        {
            globalColors[name] = value;
        }
        public static Color GetGlobalColor(string name)
        {
            Color value;
            return globalColors.TryGetValue(name, out value)
                ? value : new Color(0f, 0f, 0f, 0f);
        }
    }

    public sealed class Material : Object
    {
        private readonly Dictionary<string, float> floats =
            new Dictionary<string, float>();
        private readonly Dictionary<string, Color> colors =
            new Dictionary<string, Color>();
        private readonly Dictionary<string, Texture> textures =
            new Dictionary<string, Texture>();
        private readonly HashSet<string> keywords = new HashSet<string>();
        private readonly Dictionary<string, string> overrideTags =
            new Dictionary<string, string>();
        private string shaderName;
        private Shader shaderValue;
        public Shader shader
        {
            get { return shaderValue; }
            set
            {
                shaderValue = value;
                shaderName = value == null ? string.Empty : value.name ?? string.Empty;
            }
        }
        public string name;
        public Color color;
        public Texture mainTexture;
        // Real Unity API: Material.mainTextureScale / mainTextureOffset.
        public Vector2 mainTextureScale = new Vector2(1f, 1f);
        public Vector2 mainTextureOffset = new Vector2(0f, 0f);
        public int renderQueue = -1;
        public Material(Shader shader)
        {
            this.shader = shader;
        }
        public Material(Material source)
        {
            if (source == null) return;
            shader = source.shaderValue;
            name = source.name;
            color = source.color;
            mainTexture = source.mainTexture;
            renderQueue = source.renderQueue;
            foreach (KeyValuePair<string, float> pair in source.floats)
                floats[pair.Key] = pair.Value;
            foreach (KeyValuePair<string, Color> pair in source.colors)
                colors[pair.Key] = pair.Value;
            foreach (KeyValuePair<string, Texture> pair in source.textures)
                textures[pair.Key] = pair.Value;
            foreach (string keyword in source.keywords)
                keywords.Add(keyword);
            foreach (KeyValuePair<string, string> pair in source.overrideTags)
                overrideTags[pair.Key] = pair.Value;
        }
        public bool HasProperty(string propertyName)
        {
            bool urp = shaderName.StartsWith(
                "Universal Render Pipeline/", StringComparison.Ordinal);
            if (urp)
            {
                return propertyName == "_BaseMap" ||
                    propertyName == "_BaseColor" ||
                    propertyName == "_WorkflowMode" ||
                    propertyName == "_SpecColor" ||
                    propertyName == "_Smoothness" ||
                    propertyName == "_EmissionColor" ||
                    propertyName == "_Surface" ||
                    propertyName == "_Blend" ||
                    propertyName == "_SrcBlend" ||
                    propertyName == "_DstBlend" ||
                    propertyName == "_ZWrite";
            }
            return propertyName == "_MainTex" ||
                propertyName == "_Color" ||
                propertyName == "_Glossiness" ||
                propertyName == "_SpecColor" ||
                propertyName == "_EmissionColor" ||
                propertyName == "_Mode" ||
                propertyName == "_SrcBlend" ||
                propertyName == "_DstBlend" ||
                propertyName == "_ZWrite";
        }
        public void SetFloat(string propertyName, float value)
        {
            floats[propertyName] = value;
        }
        public float GetFloat(string propertyName)
        {
            float value;
            return floats.TryGetValue(propertyName, out value) ? value : 0f;
        }
        public void SetColor(string propertyName, Color value)
        {
            colors[propertyName] = value;
        }
        public Color GetColor(string propertyName)
        {
            Color value;
            return colors.TryGetValue(propertyName, out value) ? value : new Color();
        }
        public void SetTexture(string propertyName, Texture texture)
        {
            textures[propertyName] = texture;
            if (propertyName == "_BaseMap") mainTexture = texture;
        }
        public Texture GetTexture(string propertyName)
        {
            Texture value;
            return textures.TryGetValue(propertyName, out value) ? value : null;
        }
        public void EnableKeyword(string keyword) { keywords.Add(keyword); }
        public void DisableKeyword(string keyword) { keywords.Remove(keyword); }
        public bool IsKeywordEnabled(string keyword) { return keywords.Contains(keyword); }
        public void SetOverrideTag(string tag, string value)
        {
            if (string.IsNullOrEmpty(tag)) return;
            overrideTags[tag] = value ?? string.Empty;
        }
        public string GetTag(string tag, bool searchFallbacks, string defaultValue)
        {
            string value;
            return overrideTags.TryGetValue(tag, out value)
                ? value : defaultValue;
        }
    }


    public enum TextureFormat { RGBA32 }
    public enum TextureWrapMode { Repeat, Clamp }
    public enum FilterMode { Point, Bilinear, Trilinear }

    public class Texture : Object
    {
        public string name;
        public TextureWrapMode wrapMode;
        public FilterMode filterMode;
        // Real Unity API: Texture.width / Texture.height.
        public int width;
        public int height;
    }

    public sealed class Texture2D : Texture
    {
        public static Texture2D whiteTexture { get { return new Texture2D(1, 1, TextureFormat.RGBA32, false); } }
        public bool mipChain;
        public bool mipmapsGenerated;
        public bool isReadable = true;
        private Color[] pixels;
        private byte[] rawPixels;
        public Texture2D(int width, int height, TextureFormat format, bool mipChain)
        {
            this.width = width;
            this.height = height;
            this.mipChain = mipChain;
        }
        public Color[] GetPixels()
        {
            if (pixels != null) return (Color[])pixels.Clone();
            if (rawPixels != null && rawPixels.Length == width * height * 4)
            {
                var decoded = new Color[width * height];
                for (int i = 0; i < decoded.Length; i++)
                    decoded[i] = new Color(
                        rawPixels[i * 4] / 255f,
                        rawPixels[i * 4 + 1] / 255f,
                        rawPixels[i * 4 + 2] / 255f,
                        rawPixels[i * 4 + 3] / 255f);
                return decoded;
            }
            return new Color[Math.Max(0, width * height)];
        }
        public void SetPixels32(Color32[] colors)
        {
            if (colors == null || colors.Length != width * height)
                throw new ArgumentException("Color32 count does not match dimensions.");
            rawPixels = new byte[colors.Length * 4];
            for (int i = 0; i < colors.Length; i++)
            {
                rawPixels[i * 4] = colors[i].r;
                rawPixels[i * 4 + 1] = colors[i].g;
                rawPixels[i * 4 + 2] = colors[i].b;
                rawPixels[i * 4 + 3] = colors[i].a;
            }
            pixels = null;
        }
        public void SetPixels(Color[] colors)
        {
            pixels = colors == null ? null : (Color[])colors.Clone();
            rawPixels = null;
        }
        public void LoadRawTextureData(byte[] data)
        {
            // Real Unity requires bytes for the whole texture including
            // every mip level when the texture was created with a mip
            // chain; passing only the base level throws. Mirror that here
            // so scenery textures cannot regress to white silhouettes.
            long required = 0;
            int w = width, h = height;
            while (true)
            {
                required += (long)w * h * 4;
                if (!mipChain || (w == 1 && h == 1)) break;
                w = Math.Max(1, w / 2);
                h = Math.Max(1, h / 2);
            }
            if (data == null || data.Length != required)
                throw new ArgumentException(
                    "Raw texture byte count does not match RGBA32 dimensions and mip chain.");
            rawPixels = new byte[width * height * 4];
            Array.Copy(data, rawPixels, rawPixels.Length);
            pixels = null;
        }
        public void SetPixelData(byte[] data, int mipLevel)
        {
            if (mipLevel != 0)
                throw new ArgumentOutOfRangeException("mipLevel");
            if (data == null || data.Length != width * height * 4)
                throw new ArgumentException("Pixel data byte count does not match RGBA32 dimensions.");
            rawPixels = (byte[])data.Clone();
            pixels = null;
        }
        public void Apply(bool updateMipmaps, bool makeNoLongerReadable)
        {
            mipmapsGenerated = updateMipmaps && mipChain;
            if (makeNoLongerReadable) isReadable = false;
        }
    }

    public static class ImageConversion
    {
        public static bool LoadImage(Texture2D texture, byte[] data, bool markNonReadable)
        {
            return texture != null && data != null && data.Length > 0;
        }
    }

    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a = 1f)
        {
            this.r = r; this.g = g; this.b = b; this.a = a;
        }
        public static Color white { get { return new Color(1f, 1f, 1f, 1f); } }
    }

    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a)
        {
            this.r = r; this.g = g; this.b = b; this.a = a;
        }
    }

    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(0f, 0f); } }
    }

    public struct Vector2Int
    {
        public int x, y;
        public Vector2Int(int x, int y) { this.x = x; this.y = y; }
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero { get { return new Vector3(0f, 0f, 0f); } }
        public static bool operator ==(Vector3 a, Vector3 b) { return a.x == b.x && a.y == b.y && a.z == b.z; }
        public static bool operator !=(Vector3 a, Vector3 b) { return !(a == b); }
        public override bool Equals(object obj) { return obj is Vector3 && this == (Vector3)obj; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode() ^ z.GetHashCode(); }
        public static Vector3 operator *(Vector3 value, float scale) { return new Vector3(value.x * scale, value.y * scale, value.z * scale); }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x + b.x, a.y + b.y, a.z + b.z); }
    }

    public struct Bounds
    {
        public Vector3 center;
        public Vector3 size;

        public Bounds(Vector3 center, Vector3 size)
        {
            this.center = center;
            this.size = size;
        }
    }

    public struct BoneWeight
    {
        public int boneIndex0, boneIndex1, boneIndex2, boneIndex3;
        public float weight0, weight1, weight2, weight3;
    }

    public struct Matrix4x4
    {
        public float m00, m01, m02, m03;
        public float m10, m11, m12, m13;
        public float m20, m21, m22, m23;
        public float m30, m31, m32, m33;
        public static Matrix4x4 identity
        {
            get
            {
                return new Matrix4x4
                {
                    m00 = 1f, m11 = 1f, m22 = 1f, m33 = 1f
                };
            }
        }
    }

    public struct Quaternion
    {
        public float x, y, z, w;
        public Quaternion(float x, float y, float z, float w)
        {
            this.x = x; this.y = y; this.z = z; this.w = w;
        }
        public static Quaternion identity
        {
            get { return new Quaternion(0f, 0f, 0f, 1f); }
        }
        public static Quaternion Euler(float x, float y, float z)
        {
            return identity;
        }
        public static Quaternion operator *(Quaternion a, Quaternion b)
        {
            return identity;
        }
        public static Quaternion LookRotation(Vector3 forward, Vector3 upwards)
        {
            return identity;
        }
    }

    public sealed class Mesh : Object
    {
        public static readonly List<Mesh> CreatedInstances = new List<Mesh>();
        public Mesh() { CreatedInstances.Add(this); }
        public string name;
        public int subMeshCount;
        public UnityEngine.Rendering.IndexFormat indexFormat;
        public BoneWeight[] boneWeights = new BoneWeight[0];
        public Matrix4x4[] bindposes = new Matrix4x4[0];
        public List<Vector3> Vertices = new List<Vector3>();
        public List<Vector2> Uvs = new List<Vector2>();
        public List<Vector3> Normals = new List<Vector3>();
        public List<Color> Colors = new List<Color>();
        public List<List<int>> SubmeshTriangles = new List<List<int>>();
        public Vector3[] vertices
        {
            get { return Vertices.ToArray(); }
            set { Vertices = value == null ? new List<Vector3>() : new List<Vector3>(value); }
        }
        public Vector2[] uv
        {
            get { return Uvs.ToArray(); }
            set { Uvs = value == null ? new List<Vector2>() : new List<Vector2>(value); }
        }
        public Color[] colors
        {
            get { return Colors.ToArray(); }
            set { Colors = value == null ? new List<Color>() : new List<Color>(value); }
        }
        public void SetVertices(List<Vector3> values) { Vertices = new List<Vector3>(values); }
        public void SetUVs(int channel, List<Vector2> values) { Uvs = new List<Vector2>(values); }
        public void SetNormals(List<Vector3> values) { Normals = new List<Vector3>(values); }
        public void SetColors(List<Color> values) { Colors = new List<Color>(values); }
        public void SetTriangles(List<int> values, int submesh, bool calculateBounds)
        {
            while (SubmeshTriangles.Count <= submesh) SubmeshTriangles.Add(new List<int>());
            SubmeshTriangles[submesh] = new List<int>(values);
        }
        public void SetTriangles(int[] values, int submesh, bool calculateBounds)
        {
            SetTriangles(values == null ? new List<int>() : new List<int>(values), submesh, calculateBounds);
        }
        public int[] GetTriangles(int submesh)
        {
            return submesh >= 0 && submesh < SubmeshTriangles.Count
                ? SubmeshTriangles[submesh].ToArray() : new int[0];
        }
        public void RecalculateNormals() { Normals = new List<Vector3>(Vertices); }
        public void RecalculateBounds() { }
    }

    public sealed class AudioListener : Object
    {
    }

    public sealed class AudioClip : Object
    {
        public string name { get; set; }
        public int channels { get; private set; }
        public int frequency { get; private set; }
        public int samples { get; private set; }
        public float length { get { return frequency > 0 ? (float)samples / frequency : 0f; } }
        public static AudioClip Create(string name, int lengthSamples,
            int channels, int frequency, bool stream)
        {
            return new AudioClip
            {
                name = name, samples = lengthSamples,
                channels = channels, frequency = frequency
            };
        }
        public bool SetData(float[] data, int offsetSamples) { return data != null; }
    }

    public sealed class AudioSource : Object
    {
        public bool playOnAwake;
        public bool loop;
        public float spatialBlend;
        public float volume;
        public float panStereo;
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
        public static float Min(float a, float b) { return Math.Min(a, b); }
        public static int Max(int a, int b) { return Math.Max(a, b); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static float Clamp01(float value) { return Math.Max(0f, Math.Min(1f, value)); }
        public static float Clamp(float value, float min, float max)
        {
            return Math.Max(min, Math.Min(max, value));
        }
        // UnityEngine.Mathf.Lerp(float, float, float): linear
        // interpolation with t clamped to [0, 1] (official API).
        public static float Lerp(float a, float b, float t)
        {
            return a + (b - a) * Clamp01(t);
        }
    }

    public static class Debug
    {
        public static void Log(object message) { }
        public static void LogError(object message) { }
        public static void LogWarning(string message) { }
        public static void LogWarning(string message, Object context) { }
        public static void LogException(Exception exception) { }
    }
}

namespace UnityEngine.Rendering
{
    public enum AmbientMode { Skybox, Trilight, Flat, Custom }
    public enum IndexFormat { UInt16, UInt32 }
    public enum ShadowCastingMode { Off, On, TwoSided, ShadowsOnly }
    // Real Unity API: UnityEngine.Rendering.GraphicsDeviceType.
    public enum GraphicsDeviceType
    {
        OpenGL2, Direct3D9, Direct3D11, PlayStation3, Xbox360,
        OpenGLES2, OpenGLES3, PlayStationVita, PlayStation4, XboxOne,
        PlayStationMobile, Metal, OpenGLCore, Direct3D12, Vulkan,
        Switch, XboxOneD3D12, GameCoreXboxOne, GameCoreXboxSeries,
        PlayStation5, PlayStation5NGGC, WebGPU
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


namespace UnityEngine.UIElements
{
    using System;
    using UnityEngine;

    public enum PanelScaleMode { ConstantPixelSize, ConstantPhysicalSize, ScaleWithScreenSize }
    public enum PanelScreenMatchMode { MatchWidthOrHeight, Expand, Shrink }
    public enum Position { Relative, Absolute }
    public enum DisplayStyle { Flex, None }
    public enum FlexDirection { Column, ColumnReverse, Row, RowReverse }
    public enum Align { Auto, FlexStart, Center, FlexEnd, Stretch }
    public enum Justify { FlexStart, Center, FlexEnd, SpaceBetween, SpaceAround, SpaceEvenly }
    public enum PickingMode { Position, Ignore }
    public enum LengthUnit { Pixel, Percent }
    public enum Overflow { Visible, Hidden }
    public enum AngleUnit { Degree, Gradian, Radian, Turn }

    public struct Angle
    {
        public float value;
        public AngleUnit unit;
        public Angle(float value, AngleUnit unit = AngleUnit.Degree)
        {
            this.value = value;
            this.unit = unit;
        }
    }

    public struct Rotate
    {
        public Angle angle;
        public Rotate(Angle angle) { this.angle = angle; }
    }

    public struct StyleRotate
    {
        public Rotate value;
        public StyleRotate(Rotate value) { this.value = value; }
        public static implicit operator StyleRotate(Rotate value)
        {
            return new StyleRotate(value);
        }
    }

    public struct TransformOrigin
    {
        public Length x;
        public Length y;
        public float z;
        public TransformOrigin(Length x, Length y, float z = 0f)
        {
            this.x = x;
            this.y = y;
            this.z = z;
        }
    }

    public struct StyleTransformOrigin
    {
        public TransformOrigin value;
        public StyleTransformOrigin(TransformOrigin value)
        {
            this.value = value;
        }
        public static implicit operator StyleTransformOrigin(
            TransformOrigin value)
        {
            return new StyleTransformOrigin(value);
        }
    }

    public struct Length
    {
        public float value;
        public LengthUnit unit;
        public Length(float value, LengthUnit unit)
        {
            this.value = value;
            this.unit = unit;
        }
        public static implicit operator Length(float value)
        {
            return new Length(value, LengthUnit.Pixel);
        }
    }

    public sealed class ThemeStyleSheet : ScriptableObject { }

    public struct FontDefinition
    {
        public Font font;
        public static FontDefinition FromFont(Font font)
        {
            return new FontDefinition { font = font };
        }
    }

    public sealed class PanelSettings : ScriptableObject
    {
        public ThemeStyleSheet themeStyleSheet;
        public PanelScaleMode scaleMode;
        public Vector2Int referenceResolution;
        public PanelScreenMatchMode screenMatchMode;
        public float sortingOrder;
        public bool clearColor;
    }

    public sealed class ElementStyle
    {
        public object position, left, right, top, bottom, width, height;
        public object minHeight, minWidth, maxWidth, display, flexDirection, flexGrow;
        public object backgroundColor, color, paddingLeft, paddingRight;
        public object paddingTop, paddingBottom, marginLeft, marginRight;
        public object marginTop, marginBottom, alignItems, justifyContent;
        public object fontSize, unityFontStyleAndWeight, unityTextAlign, unityFontDefinition;
        public object flexShrink;
        public object borderTopLeftRadius, borderTopRightRadius;
        public object borderBottomLeftRadius, borderBottomRightRadius;
        public object rotate, transformOrigin, overflow;
    }

    public class VisualElement
    {
        public ElementStyle style { get; } = new ElementStyle();
        public PickingMode pickingMode;
        public string name;
        public virtual void Add(VisualElement child) { }
        public virtual void Clear() { }
        public virtual void BringToFront() { }
        public T Q<T>(string queryName = null) where T : VisualElement { return null; }
        public void RegisterCallback<TEvent>(System.Action<TEvent> callback) { }
    }

    public sealed class UIDocument : MonoBehaviour
    {
        public PanelSettings panelSettings;
        public float sortingOrder;
        public VisualElement rootVisualElement { get; } = new VisualElement();
    }

    public sealed class Label : VisualElement
    {
        public string text;
        public Label(string text = "") { this.text = text; }
    }

    public sealed class Button : VisualElement
    {
        public string text;
        public Button(Action clicked = null) { }
        public void SetEnabled(bool enabled) { }
    }

    public sealed class ScrollView : VisualElement { }

    public sealed class PointerDownEvent { }
    public sealed class PointerUpEvent { }
    public sealed class PointerCancelEvent { }

    public struct ChangeEvent<T>
    {
        public T newValue;
    }

    public sealed class TextField : VisualElement
    {
        public string value;
        public TextField(string label = "") { }
        public void RegisterValueChangedCallback(Action<ChangeEvent<string>> callback) { }
    }

    public sealed class Slider : VisualElement
    {
        public float value;
        public Slider(float lowValue, float highValue) { }
        public Slider(string label, float lowValue, float highValue) { }
        public void SetValueWithoutNotify(float newValue) { value = newValue; }
        public void RegisterValueChangedCallback(Action<ChangeEvent<float>> callback) { }
    }

    public sealed class Image : VisualElement
    {
        public Texture image;
        public ScaleMode scaleMode;
        public Rect uv;
        public Color tintColor;
    }
}
