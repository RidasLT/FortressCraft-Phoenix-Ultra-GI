// Phoenix Ultra GI bundle file checks with no UnityEngine dependency. Contract 0.6.0-t0.
// Pure .NET so it can be unit-tested offline. Used by PhoenixShaderBundle before
// any Unity AssetBundle API is touched.
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace InferSSD.PhoenixUltraGI.Shaders
{
    public readonly struct BundleHeader
    {
        public readonly string Signature;
        public readonly uint FormatVersion;
        public readonly string PlayerVersion;
        public readonly string EngineVersion;

        public BundleHeader(string signature, uint format, string player, string engine)
        {
            Signature = signature;
            FormatVersion = format;
            PlayerVersion = player;
            EngineVersion = engine;
        }
    }

    public static class PhoenixBundleFile
    {
        // A shader-only bundle is small. Refuse anything implausibly large.
        public const long MaxBundleBytes = 16L * 1024 * 1024;

        // ModManager loads plugins with Assembly.LoadFrom, so Location is the plugin DLL path
        // inside <Mods>/<Id>/<version>/. The bundle lives in <version>/GI/.
        public static string ResolveBundlePath(string pluginAssemblyLocation)
        {
            if (string.IsNullOrEmpty(pluginAssemblyLocation))
                throw new ArgumentException("Plugin assembly location is empty (assembly not loaded from file)");
            string dir = Path.GetDirectoryName(Path.GetFullPath(pluginAssemblyLocation));
            if (string.IsNullOrEmpty(dir)) throw new ArgumentException("No plugin directory");
            return Path.Combine(dir, PhoenixShaderContract.BundleFolder, PhoenixShaderContract.BundleFileName);
        }

        public static BundleHeader ReadHeader(Stream s)
        {
            using var r = new BinaryReader(s, Encoding.ASCII, leaveOpen: true);
            string sig = ReadCString(r);
            byte[] f = r.ReadBytes(4);
            if (f.Length != 4) throw new InvalidDataException("Truncated bundle header");
            uint format = (uint)(f[0] << 24 | f[1] << 16 | f[2] << 8 | f[3]);
            return new BundleHeader(sig, format, ReadCString(r), ReadCString(r));
        }

        public static string Sha256Hex(Stream s)
        {
            using var sha = SHA256.Create();
            return string.Concat(sha.ComputeHash(s).Select(b => b.ToString("X2")));
        }

        // Returns null when the file is acceptable, otherwise a reason. Never throws for
        // ordinary failures so the caller can fail closed with a precise status.
        public static string Verify(string path, string expectedSha256, string runtimeUnityVersion)
        {
            if (!File.Exists(path)) return "bundle missing: " + path;
            var info = new FileInfo(path);
            if (info.Length <= 0 || info.Length > MaxBundleBytes) return "bundle size out of range: " + info.Length;
            if (string.IsNullOrWhiteSpace(expectedSha256) || expectedSha256.Length != 64) return "no pinned SHA-256";
            if (runtimeUnityVersion != PhoenixShaderContract.UnityVersion)
                return $"runtime Unity {runtimeUnityVersion} != contract {PhoenixShaderContract.UnityVersion}";
            try
            {
                using var s = File.OpenRead(path);
                var h = ReadHeader(s);
                if (h.Signature != "UnityFS") return "not a UnityFS bundle: " + h.Signature;
                if (h.EngineVersion != PhoenixShaderContract.UnityVersion) return "bundle built by " + h.EngineVersion;
                s.Position = 0;
                string actual = Sha256Hex(s);
                if (!string.Equals(actual, expectedSha256, StringComparison.OrdinalIgnoreCase))
                    return "SHA-256 mismatch " + actual;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidDataException || e is EndOfStreamException)
            {
                return "bundle unreadable: " + e.GetType().Name + " " + e.Message;
            }
            return null;
        }

        private static string ReadCString(BinaryReader r)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < 64; i++)
            {
                byte b = r.ReadByte();
                if (b == 0) return sb.ToString();
                sb.Append((char)b);
            }
            throw new InvalidDataException("Unterminated header string");
        }
    }
}
