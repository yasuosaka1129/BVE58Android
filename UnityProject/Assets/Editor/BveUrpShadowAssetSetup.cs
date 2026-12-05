using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BVE.Unity.Editor
{
    /// <summary>Creates a reproducible URP asset with mobile-oriented real-time main-light shadows.</summary>
    [InitializeOnLoad]
    public static class BveUrpShadowAssetSetup
    {
        private const string PipelinePath = "Assets/Settings/BVE_UniversalRenderPipeline.asset";
        private const string RendererPath = "Assets/Settings/BVE_UniversalRenderer.asset";

        static BveUrpShadowAssetSetup()
        {
            EditorApplication.delayCall += EnsureConfigured;
        }

        [MenuItem("BVE/Rendering/Create or Repair URP Shadow Assets")]
        public static void EnsureConfigured()
        {
            try
            {
                RenderPipelineAsset active = GraphicsSettings.defaultRenderPipeline;
                UniversalRenderPipelineAsset pipeline = active as UniversalRenderPipelineAsset;
                if (active != null && pipeline == null)
                {
                    Debug.LogWarning("[BVE URP] Existing non-URP pipeline was left unchanged.");
                    return;
                }

                if (!AssetDatabase.IsValidFolder("Assets/Settings"))
                    AssetDatabase.CreateFolder("Assets", "Settings");

                if (pipeline == null)
                    pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);

                if (pipeline == null)
                {
                    ScriptableObject renderer = AssetDatabase.LoadAssetAtPath<ScriptableObject>(RendererPath);
                    if (renderer == null) renderer = CreateRendererAsset();
                    pipeline = CreatePipelineAsset(renderer);
                    AssetDatabase.CreateAsset(pipeline, PipelinePath);
                }

                ConfigureShadows(pipeline);
                GraphicsSettings.defaultRenderPipeline = pipeline;
                AssignQualityOverrides(pipeline);
                EditorUtility.SetDirty(pipeline);
                AssetDatabase.SaveAssets();
                Debug.Log("[BVE URP] Shadow-ready pipeline configured: " + AssetDatabase.GetAssetPath(pipeline));
            }
            catch (Exception exception)
            {
                Debug.LogError("[BVE URP] Setup failed. Use BVE > Rendering > Create or Repair URP Shadow Assets after resolving the error.\n" + exception);
            }
        }

        private static ScriptableObject CreateRendererAsset()
        {
            MethodInfo factory = typeof(UniversalRenderPipelineAsset)
                .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                .FirstOrDefault(method =>
                {
                    ParameterInfo[] p = method.GetParameters();
                    return method.Name == "CreateRendererAsset" && p.Length == 4 && p[0].ParameterType == typeof(string);
                });
            if (factory != null)
            {
                try
                {
                    ParameterInfo[] p = factory.GetParameters();
                    object kind = Enum.Parse(p[1].ParameterType, "UniversalRenderer");
                    ScriptableObject result = factory.Invoke(null,
                        new object[] { PipelinePath, kind, true, "BVE Universal Renderer" }) as ScriptableObject;
                    if (result != null) return result;
                }
                catch (Exception exception)
                {
                    Debug.LogWarning("[BVE URP] Renderer factory fallback: " + exception.Message);
                }
            }

            Type rendererType = Type.GetType(
                "UnityEngine.Rendering.Universal.UniversalRendererData, Unity.RenderPipelines.Universal.Runtime");
            if (rendererType == null)
                throw new InvalidOperationException("URP 17 UniversalRendererData type was not found.");
            ScriptableObject renderer = ScriptableObject.CreateInstance(rendererType);
            renderer.name = "BVE Universal Renderer";
            AssetDatabase.CreateAsset(renderer, RendererPath);
            return renderer;
        }

        private static UniversalRenderPipelineAsset CreatePipelineAsset(ScriptableObject renderer)
        {
            MethodInfo factory = typeof(UniversalRenderPipelineAsset)
                .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                .FirstOrDefault(method =>
                {
                    ParameterInfo[] p = method.GetParameters();
                    return method.Name == "Create" && p.Length == 1 && p[0].ParameterType.IsInstanceOfType(renderer);
                });
            UniversalRenderPipelineAsset result = factory != null
                ? factory.Invoke(null, new object[] { renderer }) as UniversalRenderPipelineAsset : null;
            if (result != null) return result;

            result = ScriptableObject.CreateInstance<UniversalRenderPipelineAsset>();
            SerializedObject serialized = new SerializedObject(result);
            SerializedProperty list = serialized.FindProperty("m_RendererDataList");
            if (list == null)
            {
                UnityEngine.Object.DestroyImmediate(result);
                throw new InvalidOperationException("URP renderer data list property was not found.");
            }
            list.arraySize = 1;
            list.GetArrayElementAtIndex(0).objectReferenceValue = renderer;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return result;
        }

        private static void ConfigureShadows(UniversalRenderPipelineAsset pipeline)
        {
            SerializedObject serialized = new SerializedObject(pipeline);
            RequireBool(serialized, true, "m_MainLightShadowsSupported", "m_SupportsMainLightShadows");
            RequireBool(serialized, true, "m_SoftShadowsSupported", "m_SupportsSoftShadows");
            RequireInt(serialized, 1, "m_MainLightRenderingMode");
            RequireInt(serialized, 2048, "m_MainLightShadowmapResolution");
            RequireInt(serialized, 1, "m_ShadowCascades");
            pipeline.shadowDistance = 140f;
            pipeline.shadowCascadeCount = 2;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            if (!pipeline.supportsMainLightShadows)
                throw new InvalidOperationException("URP main-light shadow support is still disabled after configuration.");
            if (!pipeline.supportsSoftShadows)
                Debug.LogWarning("[BVE URP] Soft shadows are unavailable; hard shadows will be used.");
        }

        private static SerializedProperty Find(SerializedObject obj, params string[] names)
        {
            foreach (string name in names)
            {
                SerializedProperty property = obj.FindProperty(name);
                if (property != null) return property;
            }
            return null;
        }

        private static void RequireBool(SerializedObject obj, bool value, params string[] names)
        {
            SerializedProperty p = Find(obj, names);
            if (p == null || p.propertyType != SerializedPropertyType.Boolean)
                throw new InvalidOperationException("URP shadow setting was not found: " + String.Join("/", names));
            p.boolValue = value;
        }

        private static void RequireInt(SerializedObject obj, int value, params string[] names)
        {
            SerializedProperty p = Find(obj, names);
            if (p == null)
                throw new InvalidOperationException("URP rendering setting was not found: " + String.Join("/", names));
            if (p.propertyType == SerializedPropertyType.Enum)
                p.enumValueIndex = Mathf.Clamp(value, 0, p.enumNames.Length - 1);
            else if (p.propertyType == SerializedPropertyType.Integer)
                p.intValue = value;
            else
                throw new InvalidOperationException("URP rendering setting has an unexpected type: " + names[0]);
        }

        private static void AssignQualityOverrides(UniversalRenderPipelineAsset pipeline)
        {
            int original = QualitySettings.GetQualityLevel();
            try
            {
                for (int i = 0; i < QualitySettings.names.Length; i++)
                {
                    QualitySettings.SetQualityLevel(i, false);
                    QualitySettings.renderPipeline = pipeline;
                }
            }
            finally
            {
                if (QualitySettings.names.Length > 0)
                    QualitySettings.SetQualityLevel(Mathf.Clamp(original, 0, QualitySettings.names.Length - 1), false);
            }
        }
    }
}
