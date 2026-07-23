using System.Linq;
using System.Reflection;

namespace Viam.Core
{
    /// <summary>
    /// Version information for telemetry / diagnostics: the version of the external Viam API
    /// (protobuf definitions) this build was generated against, and the version of the SDK itself.
    /// </summary>
    public static class ApiInfo
    {
        /// <summary>
        /// The version of the Viam API (protobuf definitions) this SDK is built against — the
        /// <c>ViamApiVersion</c> pinned in Viam.Api.csproj (a buf.build vX.Y.Z label or commit hash),
        /// read from the Viam.Api assembly at runtime and bumped by the update-protos workflow.
        /// Returns <c>"unknown"</c> if unavailable.
        /// </summary>
        public static string ApiVersion { get; } =
            typeof(Viam.Api.Resources.ViamResourceName).Assembly
                .GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(a => a.Key == "ViamApiVersion")?.Value
            ?? "unknown";

        /// <summary>
        /// The version of this SDK package (from <c>VersionPrefix</c> in Viam.Core.csproj), read
        /// from the assembly at runtime. SemVer build metadata (e.g. the "+&lt;git commit&gt;"
        /// suffix the build appends) is stripped. Returns <c>"unknown"</c> if unavailable.
        /// </summary>
        public static string SdkVersion { get; } = GetSdkVersion();

        private static string GetSdkVersion()
        {
            var informational = typeof(ApiInfo).Assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
                .InformationalVersion;

            if (string.IsNullOrEmpty(informational))
            {
                return "unknown";
            }

            var plusIndex = informational.IndexOf('+');
            return plusIndex >= 0 ? informational.Substring(0, plusIndex) : informational;
        }
    }
}
