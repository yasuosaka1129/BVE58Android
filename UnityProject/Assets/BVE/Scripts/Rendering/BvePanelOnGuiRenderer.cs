using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using BVE.Unity.Import;
using BVE.Unity.Simulation;
using UnityEngine;

namespace BVE.Unity.Rendering
{
    /// <summary>
    /// First-pass 2D cab panel renderer. Supports BMP (uncompressed 24/32-bit),
    /// PNG and JPEG images, pilot lamps, needles and vertical digital-number strips.
    /// Perspective/Tilt, night switching and physical needle damping are future work.
    /// </summary>
    public sealed class BvePanelOnGuiRenderer : MonoBehaviour
    {
        [Range(0.1f, 1f)] public float MaximumScreenHeightFraction = 0.46f;
        public bool Visible = true;

        private BvePanelDocument document;
        private BvePanelRuntimeState state;
        private BveTrainDynamics trainDynamics;
        private Texture2D baseTexture;
        private Texture2D gaugeLineTexture;
        private readonly Dictionary<string, Texture2D> textures =
            new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        private readonly List<BvePanelElement> orderedElements = new List<BvePanelElement>();
        private readonly List<string> diagnostics = new List<string>();

        public IList<string> Diagnostics { get { return diagnostics.AsReadOnly(); } }

        public void Configure(BvePanelDocument panel, BvePanelRuntimeState runtimeState)
        {
            ReleaseTextures();
            document = panel;
            state = runtimeState ?? new BvePanelRuntimeState();
            orderedElements.Clear();
            diagnostics.Clear();
            if (document == null) return;

            baseTexture = LoadTexture(document.DaytimeImagePath, GetBaseTransparentColor());
            if (baseTexture == null)
                diagnostics.Add("運転台ベース画像を読み込めません。");

            for (int i = 0; i < document.Elements.Count; i++)
                orderedElements.Add(document.Elements[i]);
            orderedElements.Sort(CompareLayer);
        }

        public void SetRuntimeState(BvePanelRuntimeState runtimeState)
        {
            if (runtimeState != null)
            {
                state = runtimeState;
                trainDynamics = null;
            }
        }

        public void BindDynamics(BveTrainDynamics dynamics)
        {
            trainDynamics = dynamics;
            if (trainDynamics != null)
                state = BvePanelRuntimeState.FromDynamics(trainDynamics,
                    state != null ? state.ElapsedSeconds : 0.0);
        }

        private void Update()
        {
            if (trainDynamics == null) return;
            double elapsed = (state != null ? state.ElapsedSeconds : 0.0) + Time.deltaTime;
            state = BvePanelRuntimeState.FromDynamics(trainDynamics, elapsed);
        }

        private void OnGUI()
        {
            if (!Visible || document == null || baseTexture == null ||
                baseTexture.width <= 0 || baseTexture.height <= 0)
                return;

            float maxWidth = Mathf.Max(1f, Screen.width - 24f);
            float maxHeight = Mathf.Max(1f, Screen.height * Mathf.Clamp(
                MaximumScreenHeightFraction, 0.1f, 1f));
            float scale = Mathf.Min(maxWidth / baseTexture.width, maxHeight / baseTexture.height);
            float width = baseTexture.width * scale;
            float height = baseTexture.height * scale;
            float left = (Screen.width - width) * 0.5f;
            float top = Screen.height - height - 8f;
            Rect baseRect = new Rect(left, top, width, height);
            GUI.DrawTexture(baseRect, baseTexture, ScaleMode.StretchToFill, true);

            for (int i = 0; i < orderedElements.Count; i++)
                DrawElement(orderedElements[i], left, top, scale);
        }

        private void DrawElement(BvePanelElement element, float left, float top, float scale)
        {
            if (element == null) return;
            Vector2 location;
            if (!TryGetVector(element, "Location", out location)) return;

            if (element.Type.Equals("PilotLamp", StringComparison.OrdinalIgnoreCase))
            {
                if (!BvePanelRuntime.IsPilotLampOn(element, state)) return;
                DrawElementImage(element, "DaytimeImage", location, left, top, scale);
            }
            else if (element.Type.Equals("Needle", StringComparison.OrdinalIgnoreCase))
            {
                double angle;
                if (!BvePanelRuntime.TryGetNeedleAngle(element, state, out angle)) return;
                Texture2D texture = GetElementTexture(element, "DaytimeImage");
                if (texture == null) return;
                Vector2 origin;
                if (!TryGetVector(element, "Origin", out origin))
                    origin = new Vector2(texture.width * 0.5f, texture.height * 0.5f);
                Rect rect = new Rect(left + (location.x - origin.x) * scale,
                    top + (location.y - origin.y) * scale,
                    texture.width * scale, texture.height * scale);
                Vector2 pivot = new Vector2(left + location.x * scale, top + location.y * scale);
                Matrix4x4 oldMatrix = GUI.matrix;
                GUIUtility.RotateAroundPivot((float)angle, pivot);
                GUI.DrawTexture(rect, texture, ScaleMode.StretchToFill, true);
                GUI.matrix = oldMatrix;
            }
            else if (element.Type.Equals("DigitalNumber", StringComparison.OrdinalIgnoreCase))
            {
                int frame;
                if (!BvePanelRuntime.TryGetDigitalNumberIndex(element, state, out frame)) return;
                Texture2D texture = GetElementTexture(element, "DaytimeImage");
                if (texture == null) return;
                double intervalValue;
                if (!TryGetNumber(element, "Interval", out intervalValue) || intervalValue <= 0.0)
                    return;
                int interval = Mathf.Max(1, Mathf.RoundToInt((float)intervalValue));
                int frameCount = texture.height / interval;
                if (frameCount <= 0) return;
                if (frame < 0 || frame >= frameCount) return;
                float uvHeight = (float)interval / texture.height;
                float uvBottom = 1f - ((frame + 1) * uvHeight);
                Rect rect = new Rect(left + location.x * scale, top + location.y * scale,
                    texture.width * scale, interval * scale);
                GUI.DrawTextureWithTexCoords(rect, texture,
                    new Rect(0f, uvBottom, 1f, uvHeight), true);
            }
            else if (element.Type.Equals("DigitalGauge", StringComparison.OrdinalIgnoreCase))
            {
                double value, angle;
                if (!BvePanelRuntime.TryGetDigitalGaugeValue(element, state, out value, out angle))
                    return;
                DrawDigitalGauge(element, location, left, top, scale, angle);
            }
        }

        private void DrawDigitalGauge(BvePanelElement element, Vector2 location,
            float left, float top, float scale, double angle)
        {
            if (gaugeLineTexture == null)
            {
                gaugeLineTexture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                gaugeLineTexture.SetPixel(0, 0, Color.white);
                gaugeLineTexture.Apply(false, true);
                gaugeLineTexture.name = "BVE DigitalGauge Line";
            }

            double radiusValue;
            if (!TryGetNumber(element, "Radius", out radiusValue) || radiusValue <= 0.0)
                radiusValue = 24.0;
            float radius = (float)radiusValue * scale;
            float thickness = Mathf.Max(1.5f, 2.0f * scale);
            Vector2 pivot = new Vector2(left + location.x * scale, top + location.y * scale);
            Rect needleRect = new Rect(pivot.x - thickness * 0.5f,
                pivot.y - radius, thickness, radius);

            string colorText;
            Color gaugeColor = Color.white;
            if (element.Values.TryGetValue("Color", out colorText) &&
                !String.IsNullOrWhiteSpace(colorText))
            {
                string html = colorText.Trim();
                if (!html.StartsWith("#", StringComparison.Ordinal)) html = "#" + html;
                Color parsed;
                if (ColorUtility.TryParseHtmlString(html, out parsed)) gaugeColor = parsed;
            }

            Color oldColor = GUI.color;
            Matrix4x4 oldMatrix = GUI.matrix;
            GUI.color = gaugeColor;
            GUIUtility.RotateAroundPivot((float)angle, pivot);
            GUI.DrawTexture(needleRect, gaugeLineTexture, ScaleMode.StretchToFill, true);
            GUI.matrix = oldMatrix;
            GUI.color = oldColor;
        }

        private void DrawElementImage(BvePanelElement element, string key,
            Vector2 location, float left, float top, float scale)
        {
            Texture2D texture = GetElementTexture(element, key);
            if (texture == null) return;
            GUI.DrawTexture(new Rect(left + location.x * scale, top + location.y * scale,
                texture.width * scale, texture.height * scale), texture, ScaleMode.StretchToFill, true);
        }

        private Texture2D GetElementTexture(BvePanelElement element, string key)
        {
            string path;
            if (element == null || !element.ImagePaths.TryGetValue(key, out path))
                return null;
            string transparentColor;
            element.Values.TryGetValue("TransparentColor", out transparentColor);
            return LoadTexture(path, transparentColor);
        }

        private Texture2D LoadTexture(string path, string transparentColor)
        {
            if (String.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
            string cacheKey = path + "|" + (transparentColor ?? String.Empty);
            Texture2D cached;
            if (textures.TryGetValue(cacheKey, out cached)) return cached;
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                Texture2D texture = DecodeImage(bytes, path);
                ApplyTransparentColor(texture, transparentColor);
                if (texture == null)
                {
                    diagnostics.Add("画像形式を読み込めません: " + Path.GetFileName(path));
                    return null;
                }
                texture.name = Path.GetFileName(path);
                texture.filterMode = FilterMode.Bilinear;
                texture.wrapMode = TextureWrapMode.Clamp;
                textures[cacheKey] = texture;
                return texture;
            }
            catch (Exception ex)
            {
                diagnostics.Add("画像読み込み失敗: " + Path.GetFileName(path) + " / " + ex.Message);
                return null;
            }
        }

        private static Texture2D DecodeImage(byte[] bytes, string path)
        {
            if (bytes == null || bytes.Length < 2) return null;
            if (bytes[0] == (byte)'B' && bytes[1] == (byte)'M')
                return DecodeBmp(bytes);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (texture.LoadImage(bytes, false)) return texture;
            DestroyTexture(texture);
            return null;
        }

        private static Texture2D DecodeBmp(byte[] bytes)
        {
            if (bytes.Length < 54) return null;
            int pixelOffset = BitConverter.ToInt32(bytes, 10);
            int headerSize = BitConverter.ToInt32(bytes, 14);
            int width = BitConverter.ToInt32(bytes, 18);
            int signedHeight = BitConverter.ToInt32(bytes, 22);
            int planes = BitConverter.ToInt16(bytes, 26);
            int bits = BitConverter.ToInt16(bytes, 28);
            int compression = BitConverter.ToInt32(bytes, 30);
            if (headerSize < 40 || width <= 0 || signedHeight == 0 ||
                planes != 1 || (bits != 24 && bits != 32) || compression != 0)
                return null;

            int height = Math.Abs(signedHeight);
            long rowStrideLong = ((long)width * bits + 31L) / 32L * 4L;
            long required = (long)pixelOffset + rowStrideLong * height;
            if (required > bytes.Length || width > 8192 || height > 8192)
                return null;

            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var pixels = new Color32[width * height];
            int bytesPerPixel = bits / 8;
            int rowStride = (int)rowStrideLong;
            bool topDown = signedHeight < 0;
            bool hasAlpha = false;
            if (bits == 32)
            {
                for (int i = pixelOffset + 3; i < required; i += 4)
                    if (bytes[i] != 0) { hasAlpha = true; break; }
            }
            for (int y = 0; y < height; y++)
            {
                int sourceY = topDown ? height - 1 - y : y;
                int row = pixelOffset + sourceY * rowStride;
                for (int x = 0; x < width; x++)
                {
                    int p = row + x * bytesPerPixel;
                    byte alpha = bits == 32 && hasAlpha ? bytes[p + 3] : (byte)255;
                    pixels[y * width + x] = new Color32(bytes[p + 2], bytes[p + 1], bytes[p], alpha);
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            return texture;
        }

        private string GetBaseTransparentColor()
        {
            string value;
            return document != null && document.BaseSettings.TryGetValue("TransparentColor", out value)
                ? value : null;
        }

        private static void ApplyTransparentColor(Texture2D texture, string colorText)
        {
            if (texture == null || String.IsNullOrWhiteSpace(colorText)) return;
            string value = colorText.Trim().TrimStart('#');
            if (value.Length != 6) return;
            uint rgb;
            if (!UInt32.TryParse(value, NumberStyles.HexNumber,
                CultureInfo.InvariantCulture, out rgb)) return;
            byte r = (byte)((rgb >> 16) & 255);
            byte g = (byte)((rgb >> 8) & 255);
            byte b = (byte)(rgb & 255);
            Color32[] pixels = texture.GetPixels32();
            bool changed = false;
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].r == r && pixels[i].g == g && pixels[i].b == b)
                {
                    pixels[i].a = 0;
                    changed = true;
                }
            }
            if (changed)
            {
                texture.SetPixels32(pixels);
                texture.Apply(false, false);
            }
        }

        private static bool TryGetVector(BvePanelElement element, string key, out Vector2 value)
        {
            value = Vector2.zero;
            string raw;
            if (!element.Values.TryGetValue(key, out raw)) return false;
            string[] parts = raw.Split(',');
            float x, y;
            if (parts.Length != 2 ||
                !Single.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out x) ||
                !Single.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out y))
                return false;
            value = new Vector2(x, y);
            return true;
        }

        private static bool TryGetNumber(BvePanelElement element, string key, out double value)
        {
            value = 0.0;
            string raw;
            return element.Values.TryGetValue(key, out raw) &&
                Double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
                !Double.IsNaN(value) && !Double.IsInfinity(value);
        }

        private static int CompareLayer(BvePanelElement a, BvePanelElement b)
        {
            return a.Layer.CompareTo(b.Layer);
        }

        private void ReleaseTextures()
        {
            bool baseWasCached = baseTexture != null && textures.ContainsValue(baseTexture);
            foreach (Texture2D texture in textures.Values)
                if (texture != null) DestroyTexture(texture);
            textures.Clear();
            if (baseTexture != null && !baseWasCached) DestroyTexture(baseTexture);
            baseTexture = null;
        }

        private static void DestroyTexture(Texture2D texture)
        {
            if (texture == null) return;
            if (Application.isPlaying) Destroy(texture);
            else DestroyImmediate(texture);
        }

        private void OnDestroy()
        {
            ReleaseTextures();
            if (gaugeLineTexture != null) DestroyTexture(gaugeLineTexture);
            gaugeLineTexture = null;
        }
    }
}
