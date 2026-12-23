using Grpc.Core;
using Grpc.Net.Client;

using Microsoft.Extensions.Logging;

using System.Net.Sockets;
using System.Runtime.InteropServices;

using Viam.Core;
using Viam.Core.Grpc;
using Viam.Core.Logging;

namespace Viam.Client.WebRTC
{
    public record WebRtcDialOptions(
        Uri SignalingAddress,
        string MachineAddress,
        GrpcDialOptions SignalingOptions,
        bool InsecureSignaling,
        bool AllowInsecureDowngrade,
        Credentials? Credentials,
        TimeSpan Timeout,
        HttpKeepAlivePingPolicy? KeepAlivePingPolicy,
        TimeSpan? KeepAlivePingDelay,
        TimeSpan? KeepAlivePingTimeout)
    {
        /// <summary>
        /// Allow an insecure connection even though credentials are given. When false, <see cref="AllowInsecureDowngrade"/>
        /// only applies to connections without credentials.
        /// </summary>
        public bool AllowInsecureWithCredsDowngrade { get; init; }

        /// <summary>
        /// Only use TURN (relay) candidates. Can't be combined with <see cref="ForceP2P"/>.
        /// </summary>
        public bool ForceRelay { get; init; }

        /// <summary>
        /// Don't use TURN servers, so the connection must be peer-to-peer. Can't be combined with
        /// <see cref="ForceRelay"/>.
        /// </summary>
        public bool ForceP2P { get; init; }

        /// <summary>
        /// Only use the TURN server matching this URI (by scheme, host, port and transport, which defaults to UDP),
        /// e.g. <c>turn:turn.viam.com:443</c>. Null uses every TURN server the signaling server offers.
        /// </summary>
        public string? TurnUri { get; init; }
    }

    /// <summary>
    /// Thrown when a machine cannot be dialed over WebRTC.
    /// </summary>
    public class WebRtcDialException : Exception
    {
        public WebRtcDialException(string message) : base(message) { }
        public WebRtcDialException(string message, Exception innerException) : base(message, innerException) { }
    }

    /// <summary>
    /// A Dialer that uses WebRTC to connect to the Smart Machine
    /// </summary>
    /// <param name="logger">The <see cref="ILogger{WebRtcDialer}"/> to use for state logging</param>
    internal class WebRtcDialer(ILogger<WebRtcDialer> logger, ILoggerFactory loggerFactory, IRustUtils rustUtils)
    {
        internal static readonly Uri DefaultSignalingAddress = new("https://app.viam.com");

        public WebRtcDialer(ILogger<WebRtcDialer> logger, ILoggerFactory loggerFactory)
            : this(logger, loggerFactory, NativeRustUtils.Instance)
        {
        }

        /// <summary>
        /// Dial a Viam Smart Machine using WebRTC
        /// </summary>
        /// <param name="dialOptions">The <see cref="WebRtcDialOptions"/> to use when dialing the smart machine</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> to cancel the operation</param>
        /// <returns>A <see cref="ValueTask{ViamChannel}"/></returns>
        public async ValueTask<ViamChannel> DialDirectAsync(WebRtcDialOptions dialOptions,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            logger.LogDebug("Dialing {address} over WebRTC", dialOptions.MachineAddress);
            if (dialOptions.SignalingAddress != DefaultSignalingAddress)
            {
                logger.LogWarning(
                    "Ignoring signaling address {signalingAddress}: the WebRTC dialer finds the signaling server from the machine address",
                    dialOptions.SignalingAddress);
            }

            if (dialOptions.Credentials is { IsAccessToken: true })
            {
                throw new NotSupportedException(
                    "Access tokens can't be used to dial a machine over WebRTC: the native WebRTC dialer only accepts credentials it can exchange for a token. Use an API key, or dial directly over gRPC with DialOptions.SetDisableWebRtc().");
            }

            if (dialOptions is { ForceRelay: true, ForceP2P: true })
            {
                throw new ArgumentException(
                    "ForceRelay and ForceP2P can't both be set: forcing a peer-to-peer connection removes the TURN servers a relayed connection needs.",
                    nameof(dialOptions));
            }

            var allowInsecure = AllowInsecure(dialOptions);
            var nativeOptions = new NativeDialOptions(dialOptions.ForceRelay, dialOptions.ForceP2P, dialOptions.TurnUri);
            IntPtr runtime;
            try
            {
                runtime = rustUtils.InitRustRuntime();
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
            {
                throw new PlatformNotSupportedException(
                    $"WebRTC dialing needs the libviam_rust_utils native library, which could not be loaded for {RuntimeInformation.RuntimeIdentifier}. Dial the machine directly over gRPC instead with DialOptions.SetDisableWebRtc().",
                    ex);
            }

            // The native dial blocks until it connects or times out and can't be interrupted, so run it on the thread
            // pool and stop waiting for it if we're cancelled. The runtime can only be freed once the dial returns.
            // An empty entity lets the native dialer default to the machine address.
            var authEntity = string.IsNullOrEmpty(dialOptions.Credentials?.AuthEntity)
                ? null
                : dialOptions.Credentials.AuthEntity;
            var dial = Task.Run(() => rustUtils.Dial(dialOptions.MachineAddress,
                authEntity, dialOptions.Credentials?.Type, dialOptions.Credentials?.Payload,
                allowInsecure, (float)dialOptions.Timeout.TotalSeconds, runtime, nativeOptions), CancellationToken.None);

            string proxyPath;
            try
            {
                proxyPath = await dial.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                logger.LogDebug("WebRTC dial to {address} cancelled", dialOptions.MachineAddress);
                _ = dial.ContinueWith(_ => FreeRuntime(runtime), CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                throw;
            }
            catch (Exception ex)
            {
                FreeRuntime(runtime);
                logger.LogDebug(ex, "WebRTC dial to {address} failed", dialOptions.MachineAddress);
                if (ex is WebRtcDialException)
                    throw;
                throw new WebRtcDialException($"Failed to dial {dialOptions.MachineAddress} over WebRTC", ex);
            }

            try
            {
                var channel = new WebRTCViamChannel(logger, rustUtils, runtime,
                    CreateProxyChannel(proxyPath, dialOptions), dialOptions.MachineAddress);
                logger.LogDialComplete();
                return channel;
            }
            catch (Exception ex)
            {
                FreeRuntime(runtime);
                throw new WebRtcDialException(
                    $"Dialed {dialOptions.MachineAddress} over WebRTC but could not use the proxy at {proxyPath}", ex);
            }
        }

        /// <summary>
        /// Whether the native dialer may connect insecurely, matching the Python SDK: when insecure was requested,
        /// when downgrading with credentials is allowed, or when downgrading is allowed and there are no credentials.
        /// </summary>
        internal static bool AllowInsecure(WebRtcDialOptions dialOptions)
        {
            var hasCredentials = !string.IsNullOrEmpty(dialOptions.Credentials?.Type)
                                 || !string.IsNullOrEmpty(dialOptions.Credentials?.Payload);
            return dialOptions.InsecureSignaling
                   || dialOptions.AllowInsecureWithCredsDowngrade
                   || (!hasCredentials && dialOptions.AllowInsecureDowngrade);
        }

        private void FreeRuntime(IntPtr runtime)
        {
            try
            {
                rustUtils.FreeRustRuntime(runtime);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to free the Rust runtime");
            }
        }

        private global::Grpc.Net.Client.GrpcChannel CreateProxyChannel(string proxyPath, WebRtcDialOptions dialOptions)
        {
            logger.LogTrace("Connecting to WebRTC proxy at {path}", proxyPath);
            var channelOptions = new GrpcChannelOptions { LoggerFactory = loggerFactory };
            Uri uri;
            if (OperatingSystem.IsWindows())
            {
                // On Windows the proxy listens on a TCP address rather than a Unix socket.
                uri = new Uri($"http://{proxyPath}");
            }
            else
            {
                var endpoint = new UnixDomainSocketEndPoint(proxyPath);
                var factory = new UnixDomainSocketsConnectionFactory(endpoint, logger);
                var handler = new SocketsHttpHandler
                {
                    ConnectCallback = factory.ConnectAsync,
                    UseProxy = false,
                    AllowAutoRedirect = false
                };

                if (dialOptions.KeepAlivePingPolicy.HasValue)
                    handler.KeepAlivePingPolicy = dialOptions.KeepAlivePingPolicy.Value;
                if (dialOptions.KeepAlivePingDelay.HasValue)
                    handler.KeepAlivePingDelay = dialOptions.KeepAlivePingDelay.Value;
                if (dialOptions.KeepAlivePingTimeout.HasValue)
                    handler.KeepAlivePingTimeout = dialOptions.KeepAlivePingTimeout.Value;

                channelOptions.HttpHandler = handler;
                uri = new Uri("http://localhost:9090");
            }

            logger.LogDebug("Using proxy URI: {uri}", uri);
            return global::Grpc.Net.Client.GrpcChannel.ForAddress(uri, channelOptions);
        }
    }

    internal class WebRTCViamChannel(
        ILogger<WebRtcDialer> logger,
        IRustUtils rustUtils,
        IntPtr rustRuntime,
        global::Grpc.Net.Client.GrpcChannel channel,
        string remote)
        : ViamChannel(remote)
    {
        private int _disposed;

        public override void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 1)
                return;
            logger.LogDebug("Disposing of channel");
            channel.Dispose();
            logger.LogDebug("Disposed of channel, freeing Rust runtime");
            rustUtils.FreeRustRuntime(rustRuntime);
            logger.LogDebug("Rust runtime freed");
            GC.SuppressFinalize(this);
        }

        protected override CallInvoker GetCallInvoker() => channel.CreateCallInvoker();
    }
}
