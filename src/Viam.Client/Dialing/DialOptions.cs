using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Viam.Client.WebRTC;
using Viam.Core.Clients;
using Viam.Core.Grpc;

namespace Viam.Client.Dialing
{
    public class DialOptions
    {
        internal ILoggerFactory LoggerFactory { get; private set; } = new NullLoggerFactory();

        /// <summary>
        /// The host of the machine, without any scheme or port.
        /// </summary>
        public string MachineAddress { get; init; }
        [Obsolete("The WebRTC dialer finds the signaling server from the machine address and ignores this value. It will be removed in a future release.")]
        public Uri? SignalingAddress { get; private set; }
        public Credentials? Credentials { get; private set; }

        /// <summary>
        /// The entity to authenticate as, overriding the one in <see cref="Credentials"/>. Use it when the address
        /// dialed doesn't match the machine's name. When neither is set, the machine address is used.
        /// </summary>
        public string? AuthEntity { get; private set; }

        public bool DisableWebRtc { get; private set; }
        public bool Insecure { get; private set; }

        /// <summary>
        /// When the machine turns out to accept only insecure connections, connect insecurely instead of failing.
        /// Only applies when no credentials are given; see <see cref="AllowInsecureWithCredsDowngrade"/>.
        /// </summary>
        public bool AllowInsecureDowngrade { get; private set; }

        /// <summary>
        /// When the machine turns out to accept only insecure connections, connect insecurely even though credentials
        /// will then be sent in the clear. This is generally unsafe.
        /// </summary>
        public bool AllowInsecureWithCredsDowngrade { get; private set; }

        /// <summary>
        /// When dialing over WebRTC, only use TURN (relay) candidates. Useful for testing connectivity through a
        /// TURN server. Can't be combined with <see cref="ForceP2P"/>.
        /// </summary>
        public bool ForceRelay { get; private set; }

        /// <summary>
        /// When dialing over WebRTC, don't use TURN servers, so the connection must be peer-to-peer. Useful for
        /// testing direct connectivity. Can't be combined with <see cref="ForceRelay"/>, and makes
        /// <see cref="TurnUri"/> irrelevant.
        /// </summary>
        public bool ForceP2P { get; private set; }

        /// <summary>
        /// When dialing over WebRTC, only use the TURN server matching this URI (by scheme, host, port and transport,
        /// which defaults to UDP), e.g. <c>turn:turn.viam.com:443</c>. Null uses every TURN server.
        /// </summary>
        public string? TurnUri { get; private set; }

        /// <summary>
        /// How many times a machine client tries to make its initial connection before giving up. Zero or negative
        /// means it keeps trying until it connects or is cancelled. Defaults to 3.
        /// </summary>
        public int InitialConnectionAttempts { get; private set; } = 3;

        /// <summary>
        /// The timeout for each initial connection attempt. Defaults to <see cref="ConnectTimeout"/>.
        /// </summary>
        public TimeSpan InitialConnectionAttemptTimeout => _initialConnectionAttemptTimeout ?? ConnectTimeout;

        /// <summary>
        /// The port used when dialing directly over gRPC: the port set with <see cref="WithPort"/>, else the port in
        /// the address, else 80 for insecure connections and 443 otherwise.
        /// </summary>
        public int Port => _portOverride ?? _addressPort ?? (Insecure ? 80 : 443);
        public TimeSpan ConnectTimeout { get; private set; } = TimeSpan.FromSeconds(30);
        public HttpKeepAlivePingPolicy? KeepAlivePingPolicy { get; private set; }
        public TimeSpan? KeepAlivePingDelay { get; private set; }
        public TimeSpan? KeepAlivePingTimeout { get; private set; }

        /// <summary>
        /// Session, refresh and reconnection behaviour for machine clients created from these options.
        /// </summary>
        public MachineClientOptions MachineClientOptions { get; private set; } = MachineClientOptions.Default;

        private readonly string _address;
        private readonly int? _addressPort;
        private int? _portOverride;
        private TimeSpan? _initialConnectionAttemptTimeout;

        private DialOptions(string machineAddress)
        {
            var (scheme, host, port) = ParseAddress(machineAddress);
            _address = machineAddress.Trim().TrimEnd('/');
            MachineAddress = host;
            _addressPort = port;
            Insecure = scheme == "http";
        }

        /// <summary>
        /// Split a machine address into its scheme, host and port. Accepts <c>host</c>, <c>host:port</c>,
        /// <c>[ipv6]:port</c>, bare IPv6 addresses, and any of these prefixed with a scheme such as <c>https://</c>.
        /// </summary>
        /// <exception cref="ArgumentException">The address has no host or an invalid port.</exception>
        internal static (string? Scheme, string Host, int? Port) ParseAddress(string address)
        {
            if (string.IsNullOrWhiteSpace(address))
                throw new ArgumentException("Machine address cannot be empty", nameof(address));

            var rest = address.Trim();
            string? scheme = null;
            var schemeEnd = rest.IndexOf("://", StringComparison.Ordinal);
            if (schemeEnd >= 0)
            {
                scheme = rest[..schemeEnd].ToLowerInvariant();
                rest = rest[(schemeEnd + 3)..];
            }

            var pathStart = rest.IndexOf('/');
            if (pathStart >= 0)
                rest = rest[..pathStart];

            string host;
            string? portText = null;
            if (rest.StartsWith('['))
            {
                var close = rest.IndexOf(']');
                if (close < 0)
                    throw new ArgumentException($"Invalid machine address '{address}': unterminated IPv6 literal", nameof(address));
                host = rest[1..close];
                var after = rest[(close + 1)..];
                if (after.Length > 0)
                {
                    if (after[0] != ':')
                        throw new ArgumentException($"Invalid machine address '{address}'", nameof(address));
                    portText = after[1..];
                }
            }
            else
            {
                var firstColon = rest.IndexOf(':');
                var lastColon = rest.LastIndexOf(':');
                if (firstColon >= 0 && firstColon == lastColon)
                {
                    host = rest[..firstColon];
                    portText = rest[(firstColon + 1)..];
                }
                else
                {
                    // Either no port, or a bare IPv6 address (several colons, no brackets).
                    host = rest;
                }
            }

            if (string.IsNullOrWhiteSpace(host))
                throw new ArgumentException($"Invalid machine address '{address}': no host", nameof(address));

            int? port = null;
            if (portText != null)
            {
                if (!int.TryParse(portText, out var parsed) || parsed is < 1 or > 65535)
                    throw new ArgumentException($"Invalid machine address '{address}': bad port '{portText}'", nameof(address));
                port = parsed;
            }

            return (scheme, host, port);
        }

        private Uri MachineAddressToUri() => new UriBuilder(Insecure ? "http" : "https", MachineAddress, Port).Uri;

        /// <summary>
        /// The credentials with <see cref="AuthEntity"/> applied.
        /// </summary>
        private Credentials? EffectiveCredentials =>
            Credentials is { IsAccessToken: false } && AuthEntity != null
                ? Credentials with { AuthEntity = AuthEntity }
                : Credentials;

        internal GrpcDialOptions ToGrpcDialOptions(TimeSpan? timeout = null) =>
            new(MachineAddressToUri(), Insecure, EffectiveCredentials, Port)
            {
                AllowInsecureDowngrade = AllowInsecureDowngrade,
                AllowInsecureWithCredsDowngrade = AllowInsecureWithCredsDowngrade,
                ConnectTimeout = timeout ?? ConnectTimeout
            };

#pragma warning disable CS0618 // SignalingAddress is obsolete, but is still passed through so the dialer can warn that it's ignored
        internal WebRtcDialOptions ToWebRtcDialOptions(TimeSpan? timeout = null) =>
            new(SignalingAddress ?? WebRtcDialer.DefaultSignalingAddress,
                _address,
                new GrpcDialOptions(SignalingAddress ?? WebRtcDialer.DefaultSignalingAddress, Insecure, EffectiveCredentials, 443),
                Insecure,
                AllowInsecureDowngrade,
                EffectiveCredentials,
                timeout ?? ConnectTimeout,
                KeepAlivePingPolicy,
                KeepAlivePingDelay,
                KeepAlivePingTimeout)
            {
                AllowInsecureWithCredsDowngrade = AllowInsecureWithCredsDowngrade,
                ForceRelay = ForceRelay,
                ForceP2P = ForceP2P,
                TurnUri = TurnUri
            };
#pragma warning restore CS0618

        public static DialOptions FromAddress(string machineAddress) =>
            new(machineAddress);

        public static DialOptions FromCloud() =>
            new DialOptions("https://app.viam.com:443").SetDisableWebRtc();

        /// <summary>
        /// Authenticate with an API key.
        /// </summary>
        /// <param name="apiKey">The API key.</param>
        /// <param name="apiKeyId">The API key's id, which must be a UUID. It is used as the entity to authenticate as.</param>
        /// <exception cref="ArgumentException"><paramref name="apiKeyId"/> is not a UUID.</exception>
        public DialOptions WithApiCredentials(string apiKey, string apiKeyId)
        {
            ArgumentException.ThrowIfNullOrEmpty(apiKey);
            if (!Guid.TryParse(apiKeyId, out _))
                throw new ArgumentException($"{apiKeyId} is not a valid UUID", nameof(apiKeyId));
            Credentials = new ApiCredentials(apiKey, apiKeyId);
            return this;
        }

        /// <summary>
        /// Authenticate with the given credentials, such as a robot secret
        /// (<c>new Credentials("robot-secret", secret, "")</c>).
        /// </summary>
        public DialOptions WithCredentials(Credentials credentials)
        {
            ArgumentNullException.ThrowIfNull(credentials);
            ArgumentException.ThrowIfNullOrEmpty(credentials.Type, nameof(credentials));
            ArgumentException.ThrowIfNullOrEmpty(credentials.Payload, nameof(credentials));
            Credentials = credentials;
            return this;
        }

        /// <summary>
        /// Authenticate with an existing access token, which is sent as a bearer token on every call without calling
        /// the auth service. Only supported when dialing directly over gRPC (<see cref="SetDisableWebRtc"/>), which is
        /// always the case for <c>ViamClient</c>.
        /// </summary>
        public DialOptions WithAccessToken(string accessToken)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(accessToken);
            Credentials = new AccessTokenCredentials(accessToken);
            return this;
        }

        /// <summary>
        /// Set the entity to authenticate as, overriding the one in the credentials. Use it when the address dialed
        /// doesn't match the machine's name. Ignored for access tokens.
        /// </summary>
        public DialOptions WithAuthEntity(string authEntity)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(authEntity);
            AuthEntity = authEntity;
            return this;
        }

        /// <summary>
        /// Allow connecting insecurely when the machine only accepts insecure connections and no credentials are
        /// given.
        /// </summary>
        public DialOptions SetAllowInsecureDowngrade(bool allow = true)
        {
            AllowInsecureDowngrade = allow;
            return this;
        }

        /// <summary>
        /// Allow connecting insecurely when the machine only accepts insecure connections, even though credentials
        /// will then be sent in the clear. This is generally unsafe.
        /// </summary>
        public DialOptions SetAllowInsecureWithCredsDowngrade(bool allow = true)
        {
            AllowInsecureWithCredsDowngrade = allow;
            return this;
        }

        /// <summary>
        /// Set how many times a machine client tries to make its initial connection, and the timeout for each attempt.
        /// </summary>
        /// <param name="attempts">The number of attempts. Zero or negative means keep trying until connected or cancelled.</param>
        /// <param name="attemptTimeout">
        /// The timeout for each attempt. Null or <see cref="TimeSpan.Zero"/> uses <see cref="ConnectTimeout"/>.
        /// </param>
        public DialOptions WithInitialConnectionAttempts(int attempts, TimeSpan? attemptTimeout = null)
        {
            if (attemptTimeout < TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(attemptTimeout), attemptTimeout, "Must not be negative");
            InitialConnectionAttempts = attempts;
            _initialConnectionAttemptTimeout = attemptTimeout == TimeSpan.Zero ? null : attemptTimeout;
            return this;
        }

        /// <summary>
        /// Set how often a machine client refreshes the list of the machine's resources.
        /// <see cref="TimeSpan.Zero"/> (the default) disables periodic refreshes.
        /// </summary>
        public DialOptions WithRefreshInterval(TimeSpan interval)
        {
            if (interval < TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(interval), interval, "Must not be negative");
            MachineClientOptions = MachineClientOptions with { RefreshInterval = interval };
            return this;
        }

        [Obsolete("The WebRTC dialer finds the signaling server from the machine address and ignores this value. It will be removed in a future release.")]
        public DialOptions WithSignalingAddress(Uri signalingAddress)
        {
            SignalingAddress = signalingAddress;
            return this;
        }

        [Obsolete("The WebRTC dialer finds the signaling server from the machine address and ignores this value. It will be removed in a future release.")]
        public DialOptions WithSignalingAddress(string signalingAddress) =>
            WithSignalingAddress(new Uri(signalingAddress));

        /// <summary>
        /// When dialing over WebRTC, only use TURN (relay) candidates. Can't be combined with
        /// <see cref="SetForceP2P"/>.
        /// </summary>
        public DialOptions SetForceRelay(bool forceRelay = true)
        {
            ForceRelay = forceRelay;
            return this;
        }

        /// <summary>
        /// When dialing over WebRTC, don't use TURN servers, so the connection must be peer-to-peer. Can't be
        /// combined with <see cref="SetForceRelay"/>.
        /// </summary>
        public DialOptions SetForceP2P(bool forceP2P = true)
        {
            ForceP2P = forceP2P;
            return this;
        }

        /// <summary>
        /// When dialing over WebRTC, only use the TURN server matching <paramref name="turnUri"/>, e.g.
        /// <c>turn:turn.viam.com:443</c>. Null uses every TURN server.
        /// </summary>
        public DialOptions WithTurnUri(string? turnUri)
        {
            TurnUri = string.IsNullOrWhiteSpace(turnUri) ? null : turnUri;
            return this;
        }

        public DialOptions SetDisableWebRtc(bool disable = true)
        {
            DisableWebRtc = disable;
            return this;
        }

        public DialOptions SetInsecure(bool insecure = true)
        {
            Insecure = insecure;
            return this;
        }

        public DialOptions WithPort(int port = 8080)
        {
            if (port is < 1 or > 65535)
                throw new ArgumentOutOfRangeException(nameof(port), port, "Port must be between 1 and 65535");
            _portOverride = port;
            return this;
        }

        public DialOptions WithLogging(ILoggerFactory loggerFactory)
        {
            LoggerFactory = loggerFactory;
            return this;
        }

        public DialOptions WithKeepAlive(HttpKeepAlivePingPolicy keepAlivePingPolicy, TimeSpan keepAlivePingDelay, TimeSpan keepAlivePingTimeout)
        {
            if (DisableWebRtc)
                throw new InvalidOperationException("KeepAlive options can only be set for WebRTC connections.");
            KeepAlivePingPolicy = keepAlivePingPolicy;
            KeepAlivePingDelay = keepAlivePingDelay;
            KeepAlivePingTimeout = keepAlivePingTimeout;
            return this;
        }

        /// <summary>
        /// Disable sessions. Without a session the machine cannot tell when this client disconnects, so components it
        /// was actuating keep running.
        /// </summary>
        public DialOptions SetDisableSessions(bool disable = true)
        {
            MachineClientOptions = MachineClientOptions with { DisableSessions = disable };
            return this;
        }

        /// <summary>
        /// Set how often the connection is checked. <see cref="TimeSpan.Zero"/> disables the check.
        /// </summary>
        public DialOptions WithCheckConnectionInterval(TimeSpan interval)
        {
            MachineClientOptions = MachineClientOptions with { CheckConnectionInterval = interval };
            return this;
        }

        /// <summary>
        /// Set how long to wait between reconnection attempts, and how many attempts to make each time the connection
        /// is lost. <see cref="TimeSpan.Zero"/> disables reconnection.
        /// </summary>
        public DialOptions WithReconnect(TimeSpan attemptInterval, int maxAttempts = 3)
        {
            if (maxAttempts < 1)
                throw new ArgumentOutOfRangeException(nameof(maxAttempts), maxAttempts, "Must be at least 1");
            MachineClientOptions = MachineClientOptions with
            {
                AttemptReconnectInterval = attemptInterval,
                MaxReconnectAttempts = maxAttempts
            };
            return this;
        }

        /// <summary>
        /// Replace all session, refresh and reconnection options.
        /// </summary>
        public DialOptions WithMachineClientOptions(MachineClientOptions options)
        {
            MachineClientOptions = options ?? throw new ArgumentNullException(nameof(options));
            return this;
        }

        public DialOptions WithConnectTimeout(TimeSpan timeout)
        {
            ConnectTimeout = timeout;
            return this;
        }
    }
}