// Phoenix Ultra GI runtime shader bundle ownership. Contract 0.6.4-t3.
// Compiled offline against the installed game assemblies and linked into Probe060
// (not deployed). It is not wired into Astra's sources.
//
// Lifecycle (main thread only):
//   TryLoad   -> file checks (size, pinned SHA-256, UnityFS header, engine version)
//             -> AssetBundle.LoadFromFile -> exact addressable assets
//             -> shader isSupported, pass names/count, properties
//             -> kernels HasKernel, IsSupported(k), thread-group sizes
//             -> owned Material created last
//   Dispose   -> consumers must have stopped recording commands first
//             -> Destroy(owned material) -> bundle.Unload(true) -> clear refs
// Any failure disposes what was created and leaves State == Failed with a reason.
// One instance per process: Unity refuses to load the same bundle file twice.
using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace InferSSD.PhoenixUltraGI.Shaders
{
    public sealed class PhoenixShaderBundle : IDisposable
    {
        public enum LoadState { Unloaded, Ready, Failed, Disposed }

        private static PhoenixShaderBundle s_Active;

        private AssetBundle m_Bundle;
        public LoadState State { get; private set; } = LoadState.Unloaded;
        public string FailureReason { get; private set; }
        public Shader MarkerShader { get; private set; }        // owned by the bundle
        public ComputeShader Capability { get; private set; }   // owned by the bundle
        public Material MarkerMaterial { get; private set; }    // owned by this instance
        public int[] KernelIndices { get; private set; }
        public string BundlePath { get; private set; }

        private PhoenixShaderBundle() { }

        public static PhoenixShaderBundle TryLoad(string pluginAssemblyLocation, string expectedSha256)
        {
            var b = new PhoenixShaderBundle();
            if (s_Active != null && s_Active.State == LoadState.Ready)
                return b.Fail("another PhoenixShaderBundle is still loaded in this process");
            try
            {
                b.BundlePath = PhoenixBundleFile.ResolveBundlePath(pluginAssemblyLocation);
                string reason = PhoenixBundleFile.Verify(b.BundlePath, expectedSha256, Application.unityVersion);
                if (reason != null) return b.Fail(reason);
                if (Application.isBatchMode) return b.Fail("batch mode: graphics disabled");
                if (!SystemInfo.supportsComputeShaders) return b.Fail("compute shaders unsupported");

                b.m_Bundle = AssetBundle.LoadFromFile(b.BundlePath);
                if (b.m_Bundle == null) return b.Fail("AssetBundle.LoadFromFile returned null");
                var names = b.m_Bundle.GetAllAssetNames();
                if (names.Length != 2) return b.Fail("unexpected asset count " + names.Length);

                b.MarkerShader = b.m_Bundle.LoadAsset<Shader>(PhoenixShaderContract.MarkerAssetName);
                if (b.MarkerShader == null || b.MarkerShader.name != PhoenixShaderContract.MarkerShaderName)
                    return b.Fail("marker shader missing or renamed");
                if (!b.MarkerShader.isSupported) return b.Fail("marker shader not supported on " + SystemInfo.graphicsDeviceType);

                b.Capability = b.m_Bundle.LoadAsset<ComputeShader>(PhoenixShaderContract.CapabilityAssetName);
                if (b.Capability == null) return b.Fail("capability compute missing");
                b.KernelIndices = new int[PhoenixShaderContract.CapabilityKernels.Length];
                for (int i = 0; i < b.KernelIndices.Length; i++)
                {
                    string k = PhoenixShaderContract.CapabilityKernels[i];
                    if (!b.Capability.HasKernel(k)) return b.Fail("kernel missing " + k);
                    int index = b.Capability.FindKernel(k);
                    if (!b.Capability.IsSupported(index)) return b.Fail("kernel unsupported " + k);
                    b.Capability.GetKernelThreadGroupSizes(index, out uint x, out uint y, out uint z);
                    var e = PhoenixShaderContract.KernelThreadGroups[i];
                    if (x != e[0] || y != e[1] || z != e[2]) return b.Fail($"kernel {k} groups {x},{y},{z}");
                    b.KernelIndices[i] = index;
                }

                b.MarkerMaterial = new Material(b.MarkerShader) { name = "PhoenixUltraGI Marker (owned)", hideFlags = HideFlags.HideAndDontSave };
                if (b.MarkerMaterial.passCount != PhoenixShaderContract.MarkerPasses.Length)
                    return b.Fail("pass count " + b.MarkerMaterial.passCount);
                for (int i = 0; i < PhoenixShaderContract.MarkerPasses.Length; i++)
                    if (b.MarkerMaterial.GetPassName(i) != PhoenixShaderContract.MarkerPasses[i])
                        return b.Fail($"pass {i} is {b.MarkerMaterial.GetPassName(i)}");
                foreach (string p in PhoenixShaderContract.MarkerProperties)
                    if (!b.MarkerMaterial.HasProperty(p)) return b.Fail("missing property " + p);
                foreach (string p in PhoenixShaderContract.TextureProperties)
                    if (!b.MarkerMaterial.HasProperty(p)) return b.Fail("missing texture property " + p);

                b.State = LoadState.Ready;
                s_Active = b;
                return b;
            }
            catch (Exception e)
            {
                return b.Fail(e.GetType().Name + ": " + e.Message);
            }
        }

        // Centre marker rect of sizePx x sizePx pixels for a target of w x h pixels, in NDC.
        // Same formula as PhoenixShaderContract.MarkerRectNdc (which fixes sizePx = 192).
        public static Vector4 CentreRectNdc(int w, int h, int sizePx)
        {
            float hx = (float)sizePx / Math.Max(w, 1);
            float hy = (float)sizePx / Math.Max(h, 1);
            return new Vector4(-hx, -hy, hx, hy);
        }

        public void Dispose()
        {
            if (State == LoadState.Disposed) return;
            if (MarkerMaterial != null) Object.Destroy(MarkerMaterial);
            MarkerMaterial = null;
            MarkerShader = null;
            Capability = null;
            KernelIndices = null;
            if (m_Bundle != null) m_Bundle.Unload(true);
            m_Bundle = null;
            if (ReferenceEquals(s_Active, this)) s_Active = null;
            State = LoadState.Disposed;
        }

        private PhoenixShaderBundle Fail(string reason)
        {
            var keepReason = reason;
            Dispose();
            State = LoadState.Failed;
            FailureReason = keepReason;
            return this;
        }
    }
}
