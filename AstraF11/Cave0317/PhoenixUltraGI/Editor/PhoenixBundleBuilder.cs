// Phoenix Ultra GI deterministic shader AssetBundle builder. Contract 0.6.4-t3.
//
// Batch usage (only after the separately authorized Editor install, see
// docs/research/CLAUDE_SHADER_TOOLCHAIN_T0.md):
//   Unity.exe -batchmode -nographics -projectPath <BuilderProject> -logFile <log>
//             -executeMethod InferSSD.PhoenixUltraGI.Shaders.Editor.PhoenixBundleBuilder.BuildFromCommandLine
//             [-phxVerifyDeterminism] [-phxRequireDeterminism] [-phxAllowCacheSuffixMismatch]
//
// Fail-closed: any preflight, stripping, build or post-build check failure exits
// with code 1 and writes no build manifest. The output stays inside <project>/Build.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Rendering;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace InferSSD.PhoenixUltraGI.Shaders.Editor
{
    public static class PhoenixBundleBuilder
    {
        private const BuildTarget Target = BuildTarget.StandaloneWindows64;

        // Stable options only. DeterministicAssetBundle is always on since 5.0 (obsolete flag).
        // Unity version is kept in the header so the runtime can verify it.
        private const BuildAssetBundleOptions Options =
            BuildAssetBundleOptions.ChunkBasedCompression |
            BuildAssetBundleOptions.StrictMode |
            BuildAssetBundleOptions.ForceRebuildAssetBundle |
            BuildAssetBundleOptions.DisableLoadAssetByFileName |
            BuildAssetBundleOptions.DisableLoadAssetByFileNameWithExtension;

        [MenuItem("Phoenix Ultra GI/Build Shader Bundle (verify determinism)")]
        private static void BuildMenu() => Build(verifyDeterminism: true, requireDeterminism: false, allowCacheSuffixMismatch: false);

        public static void BuildFromCommandLine()
        {
            int code = 0;
            try
            {
                Build(HasArg("-phxVerifyDeterminism") || HasArg("-phxRequireDeterminism"),
                      HasArg("-phxRequireDeterminism"), HasArg("-phxAllowCacheSuffixMismatch"));
            }
            catch (Exception e)
            {
                Debug.LogError("[PhoenixShaderBuilder] FAILED: " + e);
                code = 1;
            }
            EditorApplication.Exit(code);
        }

        public static void Build(bool verifyDeterminism, bool requireDeterminism, bool allowCacheSuffixMismatch)
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string buildRoot = Path.Combine(projectRoot, "Build", Target.ToString());
            var facts = new SortedDictionary<string, string>(StringComparer.Ordinal);

            Preflight(projectRoot, facts, allowCacheSuffixMismatch);

            string bundleA = BuildOnce(projectRoot, buildRoot, "run-a", out var survivors, out var manifest);
            VerifySurvivors(survivors);
            VerifyBundle(bundleA, facts);

            string shaA = Sha256File(bundleA);
            facts["bundle.sha256"] = shaA;
            facts["bundle.bytes"] = new FileInfo(bundleA).Length.ToString(CultureInfo.InvariantCulture);
            facts["bundle.hash128"] = manifest.GetAssetBundleHash(PhoenixShaderContract.BundleFileName).ToString();
            facts["bundle.crc"] = BuildPipeline.GetCRCForAssetBundle(bundleA, out uint crc)
                ? crc.ToString(CultureInfo.InvariantCulture) : throw new InvalidOperationException("CRC unavailable");

            if (verifyDeterminism)
            {
                string bundleB = BuildOnce(projectRoot, buildRoot, "run-b", out var survivorsB, out _);
                VerifySurvivors(survivorsB);
                bool same = shaA == Sha256File(bundleB);
                facts["determinism.secondBuildIdentical"] = same ? "true" : "false";
                if (!same && requireDeterminism)
                    throw new InvalidOperationException("Second build differs from the first: bundle is not byte-deterministic");
            }
            else
            {
                facts["determinism.secondBuildIdentical"] = "not-checked";
            }

            foreach (var kv in survivors) facts["strip.survivors." + kv.Key] = kv.Value.ToString(CultureInfo.InvariantCulture);
            facts["build.options"] = Options.ToString();
            facts["build.target"] = Target.ToString();

            // Publish: copy the verified bundle to the stable output folder with manifest and sums.
            string outDir = Path.Combine(buildRoot, "out");
            ResetDirectory(projectRoot, outDir);
            string outBundle = Path.Combine(outDir, PhoenixShaderContract.BundleFileName);
            File.Copy(bundleA, outBundle);
            File.Copy(bundleA + ".manifest", outBundle + ".manifest");
            string manifestPath = Path.Combine(outDir, "phoenix-build-manifest.json");
            WriteUtf8(manifestPath, ToJson(facts));
            var sums = new StringBuilder();
            foreach (var f in new[] { outBundle, outBundle + ".manifest", manifestPath })
                sums.Append(Sha256File(f)).Append("  ").Append(Path.GetFileName(f)).Append('\n');
            WriteUtf8(Path.Combine(outDir, "SHA256SUMS.txt"), sums.ToString());
            WriteUtf8(Path.Combine(outDir, "build-log.txt"),
                "built-utc " + DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) + "\n" +
                "bundle " + shaA + "\n");
            Debug.Log("[PhoenixShaderBuilder] OK " + outBundle + " sha256=" + shaA);
        }

        // ------------------------------------------------------------------ preflight
        private static void Preflight(string projectRoot, IDictionary<string, string> facts, bool allowCacheSuffixMismatch)
        {
            Require(Application.unityVersion == PhoenixShaderContract.UnityVersion,
                $"Editor {Application.unityVersion} != required {PhoenixShaderContract.UnityVersion}");
            string buildHash = InternalEditorUtility.GetUnityBuildHash() ?? "";
            Require(buildHash.StartsWith(PhoenixShaderContract.UnityRevision, StringComparison.OrdinalIgnoreCase),
                $"Editor revision {buildHash} != required {PhoenixShaderContract.UnityRevision}");
            facts["editor.version"] = Application.unityVersion;
            facts["editor.revision"] = buildHash;

            CheckPackage(PhoenixShaderContract.HdrpPackage, PhoenixShaderContract.HdrpVersion,
                PhoenixShaderContract.HdrpPackageCacheSuffix, facts, allowCacheSuffixMismatch);
            CheckPackage(PhoenixShaderContract.CorePackage, PhoenixShaderContract.CoreVersion,
                PhoenixShaderContract.CorePackageCacheSuffix, facts, allowCacheSuffixMismatch);

            Require(!PlayerSettings.GetUseDefaultGraphicsAPIs(Target), "Default graphics APIs in use. Run PhoenixProjectSetup first");
            var apis = PlayerSettings.GetGraphicsAPIs(Target);
            Require(apis.Length > 0 && apis[0] == GraphicsDeviceType.Direct3D12, "Direct3D12 must be the first Windows graphics API");
            facts["player.graphicsApis"] = string.Join(",", apis.Select(a => a.ToString()));

            // Source integrity and forbidden dependencies.
            foreach (string rel in PhoenixShaderContract.SourceFiles)
            {
                string full = Path.Combine(projectRoot, rel);
                Require(File.Exists(full), "Missing source " + rel);
                Require(File.Exists(full + ".meta"), "Missing meta (fixed GUID) for " + rel);
                string text = File.ReadAllText(full);
                foreach (string bad in new[] { "Internal-Colored", "multi_compile", "shader_feature", "ShaderVariables.hlsl", "UnityCG.cginc", "_ShaderVariablesGlobal" })
                    Require(!ContainsCode(text, bad), $"{rel} contains forbidden token '{bad}'");
                facts["source.sha256." + rel] = Sha256File(full);
                facts["source.sha256." + rel + ".meta"] = Sha256File(full + ".meta");
            }
            foreach (string rel in new[] { "Packages/manifest.json", "Packages/packages-lock.json", "ProjectSettings/ProjectVersion.txt" })
            {
                string full = Path.Combine(projectRoot, rel);
                Require(File.Exists(full), "Missing " + rel);
                facts["project.sha256." + rel] = Sha256File(full);
            }

            // Editor-side compile and contract checks (compiled for the Editor's API).
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(PhoenixShaderContract.MarkerAssetPath);
            Require(shader != null && shader.name == PhoenixShaderContract.MarkerShaderName, "Marker shader missing or renamed");
            Require(!ShaderUtil.ShaderHasError(shader), "Marker shader has errors");
            var shaderErrors = ShaderUtil.GetShaderMessages(shader).Where(m => m.severity == ShaderCompilerMessageSeverity.Error).ToArray();
            Require(shaderErrors.Length == 0, "Marker shader errors: " + string.Join(" | ", shaderErrors.Select(m => m.message)));
            RequireOnlyBuiltInKeywords(shader.keywordSpace.keywordNames, "Marker shader", facts);
            CheckPasses(shader);

            var cs = AssetDatabase.LoadAssetAtPath<ComputeShader>(PhoenixShaderContract.CapabilityAssetPath);
            Require(cs != null, "Capability compute shader missing");
            var csErrors = ShaderUtil.GetComputeShaderMessages(cs).Where(m => m.severity == ShaderCompilerMessageSeverity.Error).ToArray();
            Require(csErrors.Length == 0, "Compute errors: " + string.Join(" | ", csErrors.Select(m => m.message)));
            RequireOnlyBuiltInKeywords(cs.keywordSpace.keywordNames, "Compute shader", facts);
            CheckKernels(cs);
        }

        // T0-B finding (6000.2.7f2): every shader's keyword space contains Unity's built-in XR stereo
        // keywords even when the source declares none. They are not multi_compile/shader_feature
        // (forbidden in source above) and add no variants. Exactly these names are tolerated;
        // any other keyword still fails the build.
        private static readonly string[] BuiltInKeywords =
            { "STEREO_CUBEMAP_RENDER_ON", "STEREO_INSTANCING_ON", "STEREO_MULTIVIEW_ON", "UNITY_SINGLE_PASS_STEREO" };

        private static void RequireOnlyBuiltInKeywords(string[] names, string what, IDictionary<string, string> facts)
        {
            var extra = names.Where(n => Array.IndexOf(BuiltInKeywords, n) < 0).ToArray();
            Require(extra.Length == 0, what + " declares keywords: " + string.Join(",", extra));
            facts["keywords." + what.Replace(' ', '.')] = string.Join(",", names.OrderBy(n => n, StringComparer.Ordinal));
        }

        private static void CheckPackage(string name, string version, string suffix, IDictionary<string, string> facts, bool allowSuffixMismatch)
        {
            var info = PackageInfo.FindForAssetPath("Packages/" + name + "/package.json");
            Require(info != null, "Package not resolved: " + name);
            Require(info.version == version, $"{name} {info.version} != required {version}");
            string folder = Path.GetFileName((info.resolvedPath ?? "").TrimEnd('/', '\\'));
            bool suffixOk = folder.EndsWith("@" + suffix, StringComparison.OrdinalIgnoreCase);
            Require(suffixOk || allowSuffixMismatch, $"{name} cache folder '{folder}' does not end with game suffix @{suffix}");
            facts["package." + name] = info.version + " " + folder + (suffixOk ? "" : " SUFFIX-MISMATCH-ALLOWED");
        }

        private static void CheckPasses(Shader shader)
        {
            var mat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                Require(mat.passCount == PhoenixShaderContract.MarkerPasses.Length, $"passCount {mat.passCount}");
                for (int i = 0; i < mat.passCount; i++)
                    Require(mat.GetPassName(i) == PhoenixShaderContract.MarkerPasses[i], $"pass {i} is '{mat.GetPassName(i)}'");
                foreach (string p in PhoenixShaderContract.MarkerProperties)
                    Require(mat.HasProperty(p), "Missing material property " + p);
                foreach (string p in PhoenixShaderContract.TextureProperties)
                    Require(mat.HasProperty(p), "Missing texture property " + p);
            }
            finally { UnityEngine.Object.DestroyImmediate(mat); }
        }

        private static void CheckKernels(ComputeShader cs)
        {
            for (int i = 0; i < PhoenixShaderContract.CapabilityKernels.Length; i++)
            {
                string k = PhoenixShaderContract.CapabilityKernels[i];
                Require(cs.HasKernel(k), "Missing kernel " + k);
                cs.GetKernelThreadGroupSizes(cs.FindKernel(k), out uint x, out uint y, out uint z);
                var e = PhoenixShaderContract.KernelThreadGroups[i];
                Require(x == e[0] && y == e[1] && z == e[2], $"{k} thread groups {x},{y},{z}");
            }
        }

        // ------------------------------------------------------------------ build
        private static string BuildOnce(string projectRoot, string buildRoot, string run,
            out IReadOnlyDictionary<string, int> survivors, out AssetBundleManifest manifest)
        {
            string dir = Path.Combine(buildRoot, run);
            ResetDirectory(projectRoot, dir);
            var builds = new[]
            {
                new AssetBundleBuild
                {
                    assetBundleName = PhoenixShaderContract.BundleFileName,
                    assetNames = new[] { PhoenixShaderContract.MarkerAssetPath, PhoenixShaderContract.CapabilityAssetPath },
                    addressableNames = new[] { PhoenixShaderContract.MarkerAssetName, PhoenixShaderContract.CapabilityAssetName },
                },
            };
            PhoenixStripGuard.Begin();
            try { manifest = BuildPipeline.BuildAssetBundles(dir, builds, Options, Target); }
            finally { survivors = PhoenixStripGuard.End(); }
            Require(manifest != null, "BuildAssetBundles returned null");
            var names = manifest.GetAllAssetBundles();
            Require(names.Length == 1 && names[0] == PhoenixShaderContract.BundleFileName, "Unexpected bundle set: " + string.Join(",", names));
            string path = Path.Combine(dir, PhoenixShaderContract.BundleFileName);
            Require(File.Exists(path), "Bundle file missing after build");
            return path;
        }

        private static void VerifySurvivors(IReadOnlyDictionary<string, int> survivors)
        {
            Require(survivors.Count > 0, "Strip guard recorded nothing. Preprocessors did not run for our shaders");
            Require(!survivors.Keys.Any(k => k.EndsWith("|NONE", StringComparison.Ordinal)), "A pass or kernel lost all variants: " +
                string.Join(",", survivors.Keys.Where(k => k.EndsWith("|NONE", StringComparison.Ordinal))));
            foreach (string pass in PhoenixShaderContract.MarkerPasses)
                foreach (string stage in new[] { "Vertex", "Fragment" })
                    Require(survivors.TryGetValue($"pass|{pass}|{stage}|D3D", out int n) && n > 0, $"No D3D {stage} variant for {pass}");
            foreach (string k in PhoenixShaderContract.CapabilityKernels)
                Require(survivors.TryGetValue($"kernel|{k}|D3D", out int n) && n > 0, $"No D3D variant for kernel {k}");
        }

        // ------------------------------------------------------------------ post-build
        private static void VerifyBundle(string path, IDictionary<string, string> facts)
        {
            ReadHeader(path, out string signature, out uint format, out string player, out string engine);
            Require(signature == "UnityFS", "Not a UnityFS bundle: " + signature);
            Require(engine == PhoenixShaderContract.UnityVersion, "Bundle engine version " + engine);
            facts["bundle.header"] = $"{signature} {format} {player} {engine}";

            var bundle = AssetBundle.LoadFromFile(path);
            Require(bundle != null, "Editor could not load the built bundle");
            try
            {
                var assets = bundle.GetAllAssetNames().OrderBy(n => n, StringComparer.Ordinal).ToArray();
                facts["bundle.assets"] = string.Join(",", assets);
                Require(assets.Length == 2, "Bundle asset count " + assets.Length);
                var shader = bundle.LoadAsset<Shader>(PhoenixShaderContract.MarkerAssetName);
                Require(shader != null && shader.name == PhoenixShaderContract.MarkerShaderName, "Marker not loadable by addressable name");
                var cs = bundle.LoadAsset<ComputeShader>(PhoenixShaderContract.CapabilityAssetName);
                Require(cs != null, "Compute not loadable by addressable name");
                foreach (string k in PhoenixShaderContract.CapabilityKernels) Require(cs.HasKernel(k), "Bundled kernel missing " + k);
                Require(bundle.LoadAsset<Shader>("PhoenixMarker.shader") == null, "Load by file name must be disabled");
            }
            finally { bundle.Unload(true); }
        }

        private static void ReadHeader(string path, out string signature, out uint format, out string player, out string engine)
        {
            using var r = new BinaryReader(File.OpenRead(path));
            signature = ReadCString(r);
            byte[] f = r.ReadBytes(4);
            format = (uint)(f[0] << 24 | f[1] << 16 | f[2] << 8 | f[3]);
            player = ReadCString(r);
            engine = ReadCString(r);
        }

        private static string ReadCString(BinaryReader r)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < 64; i++) { byte b = r.ReadByte(); if (b == 0) break; sb.Append((char)b); }
            return sb.ToString();
        }

        // ------------------------------------------------------------------ helpers
        private static void ResetDirectory(string projectRoot, string dir)
        {
            string full = Path.GetFullPath(dir);
            string allowed = Path.GetFullPath(Path.Combine(projectRoot, "Build")) + Path.DirectorySeparatorChar;
            Require(full.StartsWith(allowed, StringComparison.OrdinalIgnoreCase), "Refusing to touch " + full);
            if (Directory.Exists(full)) Directory.Delete(full, recursive: true);
            Directory.CreateDirectory(full);
        }

        private static bool ContainsCode(string text, string token)
        {
            // Ignore // comments so documentation may name forbidden things.
            foreach (string line in text.Split('\n'))
            {
                int c = line.IndexOf("//", StringComparison.Ordinal);
                string code = c >= 0 ? line.Substring(0, c) : line;
                if (code.IndexOf(token, StringComparison.Ordinal) >= 0) return true;
            }
            return false;
        }

        private static string Sha256File(string path)
        {
            using var sha = SHA256.Create();
            using var s = File.OpenRead(path);
            return string.Concat(sha.ComputeHash(s).Select(b => b.ToString("X2", CultureInfo.InvariantCulture)));
        }

        private static string ToJson(SortedDictionary<string, string> facts)
        {
            var sb = new StringBuilder("{\n");
            sb.Append("  \"contract\": \"").Append(PhoenixShaderContract.ContractVersion).Append('"');
            foreach (var kv in facts)
                sb.Append(",\n  \"").Append(Escape(kv.Key)).Append("\": \"").Append(Escape(kv.Value)).Append('"');
            return sb.Append("\n}\n").ToString();
        }

        private static string Escape(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "");

        private static void WriteUtf8(string path, string text) => File.WriteAllText(path, text, new UTF8Encoding(false));

        private static bool HasArg(string name) => Environment.GetCommandLineArgs().Contains(name);

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
