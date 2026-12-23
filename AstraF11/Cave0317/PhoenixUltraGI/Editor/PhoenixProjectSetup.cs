// Phoenix Ultra GI builder-project setup. Contract 0.6.0-t0.
// Run once, explicitly, after the first package resolve:
//   Unity.exe -batchmode -nographics -projectPath <BuilderProject> -logFile <log>
//             -executeMethod InferSSD.PhoenixUltraGI.Shaders.Editor.PhoenixProjectSetup.ConfigureFromCommandLine
// It changes only this isolated builder project: text serialization, Windows graphics
// APIs (D3D12 first, Vulkan second) and a builder-local HDRP asset that mirrors the
// game's relevant measured settings. It never touches the game, other projects or
// global Unity preferences. Commit-equivalent: record the resulting ProjectSettings
// hashes in the T0-B evidence.
using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace InferSSD.PhoenixUltraGI.Shaders.Editor
{
    public static class PhoenixProjectSetup
    {
        private const string HdrpAssetPath = "Assets/PhoenixUltraGI/Settings/PhoenixBuilderHDRP.asset";

        public static void ConfigureFromCommandLine()
        {
            int code = 0;
            try { Configure(); }
            catch (Exception e) { Debug.LogError("[PhoenixShaderBuilder] setup FAILED: " + e); code = 1; }
            EditorApplication.Exit(code);
        }

        [MenuItem("Phoenix Ultra GI/Configure Builder Project")]
        public static void Configure()
        {
            if (Application.unityVersion != PhoenixShaderContract.UnityVersion)
                throw new InvalidOperationException($"Editor {Application.unityVersion} != {PhoenixShaderContract.UnityVersion}");

            EditorSettings.serializationMode = SerializationMode.ForceText;

            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64,
                new[] { GraphicsDeviceType.Direct3D12, GraphicsDeviceType.Vulkan });

            // Builder-local HDRP asset. Our shaders do not depend on it. It exists so
            // HDRP's own build preprocessors run as in an HDRP project, and so future
            // GI shaders that include Core/HDRP HLSL resolve against the exact package.
            var asset = AssetDatabase.LoadAssetAtPath<HDRenderPipelineAsset>(HdrpAssetPath);
            if (asset == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(HdrpAssetPath));
                asset = ScriptableObject.CreateInstance<HDRenderPipelineAsset>();
                AssetDatabase.CreateAsset(asset, HdrpAssetPath);
            }
            var s = asset.currentPlatformRenderPipelineSettings;
            s.supportCustomPass = true;                                     // LIVE 0.4: true
            s.supportMotionVectors = true;                                  // unknown in game. Harmless here
            s.msaaSampleCount = MSAASamples.None;                           // LIVE 0.5.3: None
            s.colorBufferFormat = RenderPipelineSettings.ColorBufferFormat.R16G16B16A16; // LIVE 0.5.3: RGBA16F
            asset.currentPlatformRenderPipelineSettings = s;
            EditorUtility.SetDirty(asset);

            GraphicsSettings.defaultRenderPipeline = asset;
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = asset;
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[PhoenixShaderBuilder] setup OK: ForceText, D3D12+Vulkan, HDRP asset " + HdrpAssetPath);
        }
    }
}
