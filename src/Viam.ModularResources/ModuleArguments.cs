using System.Net;

namespace Viam.ModularResources
{
    /// <summary>
    /// The command line arguments viam-server passes to a module process.
    /// </summary>
    /// <remarks>
    /// viam-server launches a module as <c>module &lt;address&gt; [--log-level=&lt;level&gt;] [--tcp-mode]</c>.
    /// The address is a Unix socket path, or a <c>host:port</c> pair when <c>--tcp-mode</c> is set.
    /// </remarks>
    /// <param name="Address">The address the module's gRPC server must listen on.</param>
    /// <param name="LogLevel">The minimum log level requested by viam-server.</param>
    /// <param name="TcpMode">Whether the module must listen on TCP rather than a Unix socket.</param>
    public sealed record ModuleArguments(string Address, LogLevel LogLevel, bool TcpMode)
    {
        private const string LogLevelFlag = "--log-level";
        private const string TcpModeFlag = "--tcp-mode";

        /// <summary>
        /// Parse the arguments viam-server passed to the module. Unknown flags are ignored so that
        /// newer viam-server versions can add flags without breaking older modules.
        /// </summary>
        /// <exception cref="ArgumentException">No address was provided, or an argument is malformed.</exception>
        public static ModuleArguments Parse(IReadOnlyList<string> args)
        {
            string? address = null;
            var logLevel = LogLevel.Information;
            var tcpMode = false;

            for (var i = 0; i < args.Count; i++)
            {
                var arg = args[i];
                if (arg == TcpModeFlag)
                {
                    tcpMode = true;
                }
                else if (arg.StartsWith(LogLevelFlag + "=", StringComparison.Ordinal))
                {
                    logLevel = ParseLogLevel(arg[(LogLevelFlag.Length + 1)..]);
                }
                else if (arg == LogLevelFlag)
                {
                    if (i + 1 >= args.Count)
                        throw new ArgumentException($"{LogLevelFlag} requires a value");
                    logLevel = ParseLogLevel(args[++i]);
                }
                else if (arg.StartsWith("--", StringComparison.Ordinal))
                {
                    // Unknown flag: ignore for forward compatibility.
                }
                else if (address == null)
                {
                    address = arg;
                }
                else
                {
                    throw new ArgumentException($"Unexpected argument '{arg}'. Only one module address may be provided.");
                }
            }

            if (string.IsNullOrWhiteSpace(address))
                throw new ArgumentException(
                    "You must provide the module address (a Unix socket path, or host:port with --tcp-mode)");

            return new ModuleArguments(address, logLevel, tcpMode);
        }

        /// <summary>
        /// Map a viam-server log level name to a <see cref="Microsoft.Extensions.Logging.LogLevel"/>.
        /// </summary>
        public static LogLevel ParseLogLevel(string level) =>
            level.Trim().ToLowerInvariant() switch
            {
                "trace" => LogLevel.Trace,
                "debug" => LogLevel.Debug,
                "info" or "information" or "" => LogLevel.Information,
                "warn" or "warning" => LogLevel.Warning,
                "error" => LogLevel.Error,
                "critical" or "fatal" => LogLevel.Critical,
                _ => throw new ArgumentException($"Unknown log level '{level}'")
            };

        /// <summary>
        /// Split a TCP mode address (<c>host:port</c>, <c>[ipv6]:port</c> or <c>scheme://host:port</c>)
        /// into its host and port.
        /// </summary>
        public static (string Host, int Port) ParseTcpAddress(string address)
        {
            var value = address;
            var schemeIndex = value.IndexOf("://", StringComparison.Ordinal);
            if (schemeIndex >= 0)
                value = value[(schemeIndex + 3)..];
            value = value.TrimEnd('/');

            var colon = value.LastIndexOf(':');
            if (colon <= 0 || colon == value.Length - 1 || value.EndsWith(']'))
                throw new ArgumentException($"TCP mode address '{address}' must be in the form host:port");

            var host = value[..colon].Trim('[', ']');
            if (!int.TryParse(value[(colon + 1)..], out var port) || port is < 0 or > 65535)
                throw new ArgumentException($"TCP mode address '{address}' has an invalid port");

            return (host, port);
        }

        /// <summary>
        /// Resolve the host of a TCP mode address to an <see cref="IPAddress"/> to listen on, or null when
        /// the host is <c>localhost</c> (listen on the loopback interfaces).
        /// </summary>
        internal static IPAddress? ResolveListenAddress(string host)
        {
            if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase))
                return null;
            if (IPAddress.TryParse(host, out var ip))
                return ip;
            return IPAddress.Any;
        }
    }
}
