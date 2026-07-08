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
        /// The version of the Viam API this SDK was generated against. Updated automatically
        /// by the update-protos workflow (.github/workflows/update-protos.yml).
        /// </summary>
        public const string ApiVersion = "X.Y.Z";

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
