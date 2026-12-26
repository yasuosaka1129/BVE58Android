using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Converts the supported DirectX .x diffuse material values into Unity
/// materials. The structure/vehicle asset loaders resolve PNG/JPEG/BMP/DDS
/// textures and preserve decoded alpha metadata. Transparency is enabled for
/// diffuse alpha, texture alpha, and per-vertex RGBA alpha used by .x meshes.
/// </summary>
public static class BveXUnityMaterialBuilder
{
    public static bool TryBuild(
        BveXMesh source,
        out List<Material> materials,
        out List<string> diagnostics)
    {
        return TryBuild(source, null, out materials, out diagnostics);
    }

    public static bool TryBuild(
        BveXMesh source,
        IDictionary<BveXMaterial, Texture2D> resolvedTextures,
        out List<Material> materials,
        out List<string> diagnostics)
    {
        materials = new List<Material>();
        diagnostics = new List<string>();
        if (source == null)
        {
            diagnostics.Add("材質変換元の .x Mesh がありません。");
            return false;
        }

        string shaderDiagnostic;
        Shader shader = BveRuntimeMaterialUtility.FindCompatibleShader(
            out shaderDiagnostic);
        if (shader == null)
        {
            diagnostics.Add(shaderDiagnostic);
            return false;
        }

        int count = source.Materials == null || source.Materials.Count == 0
            ? 1 : source.Materials.Count;
        for (int i = 0; i < count; i++)
        {
            BveXMaterial sourceMaterial =
                source.Materials != null && source.Materials.Count > 0
                    ? source.Materials[i] : null;
            float red = sourceMaterial != null ? sourceMaterial.Red : 0.7f;
            float green = sourceMaterial != null ? sourceMaterial.Green : 0.7f;
            float blue = sourceMaterial != null ? sourceMaterial.Blue : 0.7f;
            float alpha = sourceMaterial != null ? sourceMaterial.Alpha : 1f;

            if (!IsFinite(red) || !IsFinite(green) ||
                !IsFinite(blue) || !IsFinite(alpha) ||
                sourceMaterial != null &&
                (!IsFinite(sourceMaterial.Power) ||
                 !IsFinite(sourceMaterial.SpecularRed) ||
                 !IsFinite(sourceMaterial.SpecularGreen) ||
                 !IsFinite(sourceMaterial.SpecularBlue) ||
                 !IsFinite(sourceMaterial.EmissiveRed) ||
                 !IsFinite(sourceMaterial.EmissiveGreen) ||
                 !IsFinite(sourceMaterial.EmissiveBlue)))
            {
                diagnostics.Add("材質 " + i +
                    " に有限でない色・光沢・反射・発光成分があります。");
                DisposeCreated(materials);
                materials.Clear();
                return false;
            }

            Material material = new Material(shader);
            material.name = sourceMaterial != null &&
                !string.IsNullOrEmpty(sourceMaterial.Name)
                    ? sourceMaterial.Name : "BVE .x Material " + i;
            Color diffuseColor = new Color(
                Mathf.Clamp01(red), Mathf.Clamp01(green),
                Mathf.Clamp01(blue), Mathf.Clamp01(alpha));
            material.color = diffuseColor;
            // Set _Color explicitly as well: the BVE shader reads the
            // named property, and relying on the Material.color alias
            // alone leaves the value at the shader default (white) on
            // paths where the alias does not resolve to _Color.
            if (material.HasProperty("_Color"))
                material.SetColor("_Color", diffuseColor);
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", diffuseColor);

            bool textureHasTransparency = sourceMaterial != null &&
                sourceMaterial.TextureHasTransparency;
            bool vertexColorHasTransparency =
                HasTransparentVertexColor(source, i);
            if (alpha < 1f || textureHasTransparency ||
                vertexColorHasTransparency)
                ConfigureTransparentMaterial(material, i, diagnostics);
            else
                ConfigureOpaqueMaterial(material);
            Texture2D resolvedTexture;
            if (sourceMaterial != null && resolvedTextures != null &&
                resolvedTextures.TryGetValue(sourceMaterial, out resolvedTexture) &&
                resolvedTexture != null)
            {
                ApplyResolvedTexture(material, resolvedTexture);
            }
            if (sourceMaterial != null)
            {
                // URP Lit defaults to its metallic workflow. BVE .x supplies
                // an explicit Blinn-Phong specular colour, so select URP's
                // specular variant or the supplied _SpecColor is ignored.
                if (material.HasProperty("_WorkflowMode") &&
                    material.HasProperty("_SpecColor"))
                {
                    material.SetFloat("_WorkflowMode", 0f); // LitGUI.WorkflowMode.Specular
                    material.EnableKeyword("_SPECULAR_SETUP");
                }

                // DirectX .x Material stores a Blinn-Phong specular exponent.
                // Unity Standard/URP use perceptual smoothness, so convert rather
                // than silently discarding the source highlight parameters.
                float smoothness = ConvertSpecularPowerToSmoothness(sourceMaterial.Power);
                if (material.HasProperty("_Glossiness"))
                    material.SetFloat("_Glossiness", smoothness);
                if (material.HasProperty("_Smoothness"))
                    material.SetFloat("_Smoothness", smoothness);
                if (material.HasProperty("_SpecColor"))
                    // DirectX specular values in BVE packs are often full
                    // white; at Unity strength that adds a broad white sheen
                    // over whole structures. Scale it down.
                    material.SetColor("_SpecColor", new Color(
                        Mathf.Clamp01(sourceMaterial.SpecularRed) * 0.25f,
                        Mathf.Clamp01(sourceMaterial.SpecularGreen) * 0.25f,
                        Mathf.Clamp01(sourceMaterial.SpecularBlue) * 0.25f, 1f));
                if (material.HasProperty("_EmissionColor"))
                    material.SetColor("_EmissionColor", new Color(
                        Mathf.Clamp01(sourceMaterial.EmissiveRed),
                        Mathf.Clamp01(sourceMaterial.EmissiveGreen),
                        Mathf.Clamp01(sourceMaterial.EmissiveBlue), 1f));
                if (sourceMaterial.EmissiveRed > 0f ||
                    sourceMaterial.EmissiveGreen > 0f ||
                    sourceMaterial.EmissiveBlue > 0f)
                    material.EnableKeyword("_EMISSION");
            }
            materials.Add(material);

            if (red < 0f || red > 1f || green < 0f || green > 1f ||
                blue < 0f || blue > 1f || alpha < 0f || alpha > 1f)
                diagnostics.Add("材質 " + i +
                    " の色成分をUnityの0～1範囲に収めました。");
        }

        return materials.Count == count;
    }

    /// <summary>
    /// Binds a decoded texture through both Unity's mainTexture abstraction
    /// and URP's explicit _BaseMap slot. Assigning only mainTexture is not
    /// sufficient for every custom/render-pipeline shader used by BVE assets.
    /// </summary>
    public static bool ApplyResolvedTexture(Material material, Texture2D texture)
    {
        if (material == null || texture == null) return false;
        material.mainTexture = texture;
        // BVE UVs are authored against the full texture; pin the
        // scale/offset so a stale _MainTex_ST can never collapse every
        // sample onto one (white) texel.
        material.mainTextureScale = new Vector2(1f, 1f);
        material.mainTextureOffset = new Vector2(0f, 0f);
        if (material.HasProperty("_MainTex"))
            material.SetTexture("_MainTex", texture);
        if (material.HasProperty("_BaseMap"))
            material.SetTexture("_BaseMap", texture);
        return true;
    }

    /// <summary>
    /// Pins an opaque material to depth-tested, depth-writing rendering.
    /// The opaque BVE shader already hard-wires blending off; setting the
    /// legacy mode floats explicitly also keeps the built-in Standard
    /// fallback (and any later shader swap) in its opaque mode.
    /// </summary>
    public static void ConfigureOpaqueMaterial(Material material)
    {
        if (material == null) return;
        if (material.HasProperty("_Mode"))
            material.SetFloat("_Mode", 0f); // Standard Opaque
        if (material.HasProperty("_Surface"))
            material.SetFloat("_Surface", 0f); // URP Opaque
        if (material.HasProperty("_SrcBlend"))
            material.SetFloat("_SrcBlend", 1f); // One
        if (material.HasProperty("_DstBlend"))
            material.SetFloat("_DstBlend", 0f); // Zero
        if (material.HasProperty("_ZWrite"))
            material.SetFloat("_ZWrite", 1f);
        material.DisableKeyword("_ALPHABLEND_ON");
        material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.SetOverrideTag("RenderType", "Opaque");
        if (material.renderQueue >= 3000)
            material.renderQueue = -1; // shader default (Geometry)
    }

    /// <summary>
    /// Enables alpha blending for a material when either the DirectX diffuse
    /// alpha or its resolved texture contains transparent pixels. On the
    /// Built-in pipeline the material is switched to the dedicated
    /// transparent BVE shader: blending/depth-write-off must not live on
    /// the shared opaque shader, where alpha:fade made every material
    /// blend and let draw order (not depth) decide visibility.
    /// </summary>
    public static bool ConfigureTransparentMaterial(
        Material material, int materialIndex, IList<string> diagnostics)
    {
        if (material == null) return false;
        bool transparentConfigured = false;
        string transparentDiagnostic;
        Shader transparentShader =
            BveRuntimeMaterialUtility.FindCompatibleTransparentShader(
                out transparentDiagnostic);
        if (transparentShader != null)
        {
            if (material.shader == null ||
                !string.Equals(material.shader.name,
                    transparentShader.name, StringComparison.Ordinal))
            {
                // Property names (_MainTex/_Color/_SpecColor/_Glossiness/
                // _EmissionColor) match the opaque shader, so Unity keeps
                // the already-assigned texture and colours across the swap.
                material.shader = transparentShader;
            }
            if (material.HasProperty("_Mode"))
                material.SetFloat("_Mode", 3f); // Standard Transparent
            if (material.HasProperty("_SrcBlend"))
                material.SetFloat("_SrcBlend", 5f); // SrcAlpha
            if (material.HasProperty("_DstBlend"))
                material.SetFloat("_DstBlend", 10f); // OneMinusSrcAlpha
            if (material.HasProperty("_ZWrite"))
                material.SetFloat("_ZWrite", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_ALPHABLEND_ON");
            material.renderQueue = 3000;
            return true;
        }
        if (material.HasProperty("_Surface") &&
            material.HasProperty("_SrcBlend") &&
            material.HasProperty("_DstBlend") &&
            material.HasProperty("_ZWrite"))
        {
            material.SetFloat("_Surface", 1f); // Transparent
            if (material.HasProperty("_Blend"))
                material.SetFloat("_Blend", 0f); // Alpha blend
            material.SetFloat("_SrcBlend", 5f); // SrcAlpha
            material.SetFloat("_DstBlend", 10f); // OneMinusSrcAlpha
            material.SetFloat("_ZWrite", 0f);
            // Keep Unity's replacement-shader/depth-texture classification in
            // sync with the transparent queue and blend state.
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = 3000;
            transparentConfigured = true;
        }
        else if (material.HasProperty("_Mode") &&
            material.HasProperty("_SrcBlend") &&
            material.HasProperty("_DstBlend") &&
            material.HasProperty("_ZWrite"))
        {
            material.SetFloat("_Mode", 3f); // Standard Transparent
            material.SetFloat("_SrcBlend", 5f);
            material.SetFloat("_DstBlend", 10f);
            material.SetFloat("_ZWrite", 0f);
            // The built-in Standard and BVE vertex-colour shaders use this tag
            // to classify transparent surfaces in replacement render passes.
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_ALPHABLEND_ON");
            material.renderQueue = 3000;
            transparentConfigured = true;
        }

        if (!transparentConfigured && diagnostics != null)
            diagnostics.Add("材質 " + materialIndex +
                " は透過アルファを持ちますが、選択シェーダーが透過設定に対応していません。");
        return transparentConfigured;
    }

    /// <summary>
    /// Detects alpha on vertices actually referenced by faces assigned to this
    /// material. This avoids making unrelated opaque submeshes transparent
    /// when a model contains multiple material groups.
    /// </summary>
    private static bool HasTransparentVertexColor(
        BveXMesh source, int materialIndex)
    {
        if (source == null || source.VertexColors == null ||
            source.VertexColors.Count == 0 || source.Faces == null)
            return false;

        for (int faceIndex = 0; faceIndex < source.Faces.Count; faceIndex++)
        {
            int faceMaterial = source.FaceMaterialIndices != null &&
                faceIndex < source.FaceMaterialIndices.Count
                    ? source.FaceMaterialIndices[faceIndex] : 0;
            if (faceMaterial != materialIndex) continue;

            int[] face = source.Faces[faceIndex];
            if (face == null) continue;
            for (int corner = 0; corner < face.Length; corner++)
            {
                int vertexIndex = face[corner];
                if (vertexIndex < 0 ||
                    vertexIndex >= source.VertexColors.Count)
                    continue;
                BveXColor vertexColor = source.VertexColors[vertexIndex];
                if (vertexColor != null && IsFinite(vertexColor.Alpha) &&
                    vertexColor.Alpha < 0.9999f)
                    return true;
            }
        }
        return false;
    }

    private static void DisposeCreated(List<Material> materials)
    {
        for (int i = 0; i < materials.Count; i++)
            if (materials[i] != null)
                UnityEngine.Object.Destroy(materials[i]);
    }

    public static float ConvertSpecularPowerToSmoothness(float power)
    {
        if (!IsFinite(power) || power <= 0f) return 0f;
        // A bounded approximation of the DirectX exponent-to-Unity
        // perceptual smoothness mapping. It preserves ordering and avoids
        // NaN/Infinity for unusually large exporter values.
        double converted = Math.Sqrt((double)power / ((double)power + 2.0));
        return (float)Math.Max(0.0, Math.Min(1.0, converted));
    }

    private static bool IsFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
