// Phoenix Ultra GI stripping guard. Contract 0.6.0-t0.
// Runs after every other shader preprocessor (callbackOrder = int.MaxValue) and
// records which of our passes and kernels still have variants per compiler
// platform. It never removes anything. PhoenixBundleBuilder fails the build if a
// required pass or kernel has no surviving D3D variant, or if the guard never ran.
using System.Collections.Generic;
using System.Linq;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEngine;

namespace InferSSD.PhoenixUltraGI.Shaders.Editor
{
    public sealed class PhoenixStripGuard : IPreprocessShaders, IPreprocessComputeShaders
    {
        private static readonly SortedDictionary<string, int> s_Survivors = new SortedDictionary<string, int>(System.StringComparer.Ordinal);
        private static bool s_Recording;

        public int callbackOrder => int.MaxValue;

        public static void Begin()
        {
            s_Survivors.Clear();
            s_Recording = true;
        }

        public static IReadOnlyDictionary<string, int> End()
        {
            s_Recording = false;
            return new SortedDictionary<string, int>(s_Survivors, System.StringComparer.Ordinal);
        }

        public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
        {
            if (!s_Recording || shader == null || shader.name != PhoenixShaderContract.MarkerShaderName) return;
            foreach (var group in data.GroupBy(d => d.shaderCompilerPlatform))
                Add($"pass|{snippet.passName}|{snippet.shaderType}|{group.Key}", group.Count());
            if (data.Count == 0)
                Add($"pass|{snippet.passName}|{snippet.shaderType}|NONE", 0);
        }

        public void OnProcessComputeShader(ComputeShader shader, string kernelName, IList<ShaderCompilerData> data)
        {
            if (!s_Recording || shader == null || shader.name != PhoenixShaderContract.CapabilityAssetName) return;
            foreach (var group in data.GroupBy(d => d.shaderCompilerPlatform))
                Add($"kernel|{kernelName}|{group.Key}", group.Count());
            if (data.Count == 0)
                Add($"kernel|{kernelName}|NONE", 0);
        }

        private static void Add(string key, int count)
        {
            s_Survivors.TryGetValue(key, out int existing);
            s_Survivors[key] = existing + count;
        }
    }
}
