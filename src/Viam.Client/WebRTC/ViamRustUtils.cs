using System.Reflection;
using System.Runtime.InteropServices;

namespace Viam.Client.WebRTC
{
    /// <summary>
    /// The native calls the WebRTC dialer makes. Exists so the dialer's threading and cleanup can be tested without
    /// the native library.
    /// </summary>
    internal interface IRustUtils
    {
        IntPtr InitRustRuntime();
        int FreeRustRuntime(IntPtr runtime);

        /// <summary>
        /// Blocks until the machine has been dialed, returning the address of the local proxy to the machine.
        /// </summary>
        string Dial(string uri, string? entity, string? type, string? payload, bool allowInsecure, float timeout,
            IntPtr runtime, NativeDialOptions options);
    }

    /// <summary>
    /// The WebRTC options the native dialer takes besides the address, credentials and timeout.
    /// </summary>
    /// <param name="ForceRelay">Only use TURN (relay) candidates.</param>
    /// <param name="ForceP2P">Don't use TURN servers, so the connection must be peer-to-peer.</param>
    /// <param name="TurnUri">Only use the TURN server matching this URI, e.g. <c>turn:turn.viam.com:443</c>.</param>
    internal record NativeDialOptions(bool ForceRelay = false, bool ForceP2P = false, string? TurnUri = null)
    {
        public static readonly NativeDialOptions Default = new();
    }

    internal sealed class NativeRustUtils : IRustUtils
    {
        public static readonly NativeRustUtils Instance = new();

        public IntPtr InitRustRuntime() => ViamRustUtils.InitRustRuntime();
        public int FreeRustRuntime(IntPtr runtime) => ViamRustUtils.FreeRustRuntime(runtime);

        public string Dial(string uri, string? entity, string? type, string? payload, bool allowInsecure,
            float timeout, IntPtr runtime, NativeDialOptions options) =>
            ViamRustUtils.Dial(uri, entity, type, payload, allowInsecure, timeout, runtime, options);
    }

    internal partial class ViamRustUtils
    {
        private const string LibraryName = "libviam_rust_utils";

        static ViamRustUtils()
        {
            NativeLibrary.SetDllImportResolver(typeof(ViamRustUtils).Assembly, DllImportResolver);
        }

        /// <summary>
        /// Looks for the native library where a framework-dependent build (runtimes/&lt;rid&gt;/native) or a
        /// RID-specific publish (next to the app) puts it. If it isn't found, returns <see cref="IntPtr.Zero"/> so
        /// the runtime's default probing (deps.json, system library paths) gets a chance.
        /// </summary>
        private static IntPtr DllImportResolver(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
        {
            if (libraryName != LibraryName)
                return IntPtr.Zero;

            var fileName = GetLibraryFileName();
            if (fileName == null)
                return IntPtr.Zero;

            foreach (var candidate in GetCandidatePaths([AppContext.BaseDirectory], fileName, RuntimeInformation.RuntimeIdentifier,
                         GetPortableRuntimeIdentifier()))
            {
                if (File.Exists(candidate) && NativeLibrary.TryLoad(candidate, out var handle))
                    return handle;
            }

            return IntPtr.Zero;
        }

        internal static string? GetLibraryFileName()
        {
            if (OperatingSystem.IsLinux()) return LibraryName + ".so";
            if (OperatingSystem.IsMacOS()) return LibraryName + ".dylib";
            if (OperatingSystem.IsWindows()) return LibraryName + ".dll";
            return null;
        }

        internal static IEnumerable<string> GetCandidatePaths(IEnumerable<string> directories, string fileName,
            string runtimeIdentifier, string? portableRuntimeIdentifier)
        {
            var runtimeIdentifiers = new List<string> { runtimeIdentifier };
            if (portableRuntimeIdentifier != null && portableRuntimeIdentifier != runtimeIdentifier)
                runtimeIdentifiers.Add(portableRuntimeIdentifier);

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var directory in directories)
            {
                foreach (var rid in runtimeIdentifiers)
                {
                    var path = Path.Combine(directory, "runtimes", rid, "native", fileName);
                    if (seen.Add(path))
                        yield return path;
                }

                var flat = Path.Combine(directory, fileName);
                if (seen.Add(flat))
                    yield return flat;
            }
        }

        /// <summary>
        /// The portable RID for this machine (e.g. linux-musl-arm64), which is what the package's runtimes folder is
        /// named by. <see cref="RuntimeInformation.RuntimeIdentifier"/> can be distro-specific (e.g. ubuntu.24.04-x64)
        /// when .NET comes from a distro package.
        /// </summary>
        internal static string? GetPortableRuntimeIdentifier()
        {
            string os;
            if (OperatingSystem.IsWindows()) os = "win";
            else if (OperatingSystem.IsMacOS()) os = "osx";
            else if (OperatingSystem.IsLinux()) os = IsMusl() ? "linux-musl" : "linux";
            else return null;

            return GetPortableRuntimeIdentifier(os, RuntimeInformation.OSArchitecture);
        }

        internal static string? GetPortableRuntimeIdentifier(string os, Architecture architecture)
        {
            var arch = architecture switch
            {
                Architecture.X64 => "x64",
                Architecture.Arm64 => "arm64",
                Architecture.Arm => "arm",
                Architecture.X86 => "x86",
                _ => null
            };
            return arch == null ? null : $"{os}-{arch}";
        }

        private static bool IsMusl()
        {
            if (RuntimeInformation.RuntimeIdentifier.Contains("musl", StringComparison.OrdinalIgnoreCase))
                return true;
            try
            {
                return Directory.Exists("/lib") && Directory.EnumerateFiles("/lib", "ld-musl-*").Any();
            }
            catch (Exception)
            {
                return false;
            }
        }

        // The viam_-prefixed exports were added in rust-utils v0.6; the unprefixed ones are deprecated.
        [LibraryImport(LibraryName, EntryPoint = "viam_init_rust_runtime")]
        private static partial IntPtr InitRustRuntimeInternal();

        [LibraryImport(LibraryName, EntryPoint = "viam_free_rust_runtime")]
        private static partial int FreeRustRuntimeInternal(IntPtr pointer);

        [LibraryImport(LibraryName, EntryPoint = "viam_dial_opts_new")]
        private static partial IntPtr DialOptsNew();

        [LibraryImport(LibraryName, EntryPoint = "viam_dial_opts_free")]
        private static partial void DialOptsFree(IntPtr opts);

        [LibraryImport(LibraryName, EntryPoint = "viam_dial_opts_set_force_relay")]
        private static partial void DialOptsSetForceRelay(IntPtr opts, [MarshalAs(UnmanagedType.I1)] bool value);

        [LibraryImport(LibraryName, EntryPoint = "viam_dial_opts_set_force_p2p")]
        private static partial void DialOptsSetForceP2P(IntPtr opts, [MarshalAs(UnmanagedType.I1)] bool value);

        [LibraryImport(LibraryName, EntryPoint = "viam_dial_opts_set_turn_uri")]
        private static partial void DialOptsSetTurnUri(IntPtr opts, [MarshalAs(UnmanagedType.LPUTF8Str)] string? value);

        [LibraryImport(LibraryName, EntryPoint = "viam_dial_with_opts")]
        private static partial IntPtr DialWithOptsInternal(
            [MarshalAs(UnmanagedType.LPUTF8Str)] string c_uri,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string? c_entity,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string? c_type,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string? c_payload,
            [MarshalAs(UnmanagedType.I1)] bool c_allow_insec,
            float c_timeout,
            IntPtr rt_ptr,
            IntPtr opts);

        [LibraryImport(LibraryName, EntryPoint = "viam_free_string")]
        private static partial void FreeStringInternal(IntPtr ptr);

        public static IntPtr InitRustRuntime() => InitRustRuntimeInternal();

        public static int FreeRustRuntime(IntPtr pointer) => FreeRustRuntimeInternal(pointer);

        public static string Dial(string uri, string? entity, string? type, string? payload, bool allowInsecure,
            float timeout, IntPtr rtPtr, NativeDialOptions options)
        {
            var opts = DialOptsNew();
            if (opts == IntPtr.Zero)
                throw new WebRtcDialException($"Failed to dial {uri} over WebRTC: the native dialer could not allocate its options.");

            IntPtr result;
            try
            {
                DialOptsSetForceRelay(opts, options.ForceRelay);
                DialOptsSetForceP2P(opts, options.ForceP2P);
                if (!string.IsNullOrEmpty(options.TurnUri))
                    DialOptsSetTurnUri(opts, options.TurnUri);
                result = DialWithOptsInternal(uri, entity, type, payload, allowInsecure, timeout, rtPtr, opts);
            }
            finally
            {
                DialOptsFree(opts);
            }

            if (result == IntPtr.Zero)
            {
                // The native dial function doesn't report why it failed.
                throw new WebRtcDialException(
                    $"Failed to dial {uri} over WebRTC. Check that the address and credentials are correct, that the machine is online, and that this host can reach it.");
            }

            try
            {
                return Marshal.PtrToStringUTF8(result)
                       ?? throw new WebRtcDialException($"Dialed {uri} over WebRTC, but the native dialer returned no proxy address.");
            }
            finally
            {
                FreeStringInternal(result);
            }
        }
    }
}
