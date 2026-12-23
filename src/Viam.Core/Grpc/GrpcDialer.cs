using Grpc.Core;
using Grpc.Net.Client;
using Microsoft.Extensions.Logging;
using System;
using System.IO;
using System.Net.Http;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Proto.Rpc.V1;
using Viam.Core.Logging;

namespace Viam.Core.Grpc
{
    public record GrpcDialOptions(
        Uri MachineAddress,
        bool Insecure = false,
        Credentials? Credentials = null,
        int Port = 8080)
    {
        /// <summary>
        /// When the server turns out to accept only insecure connections, connect insecurely instead of failing. Only
        /// applies when no credentials are given.
        /// </summary>
        public bool AllowInsecureDowngrade { get; init; }

        /// <summary>
        /// When the server turns out to accept only insecure connections, connect insecurely even though credentials
        /// will then be sent in the clear. This is generally unsafe.
        /// </summary>
        public bool AllowInsecureWithCredsDowngrade { get; init; }

        /// <summary>
        /// How long to wait while checking whether the server accepts secure connections.
        /// </summary>
        public TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(20);

        public override string ToString() =>
            $"Address: {MachineAddress}, Insecure: {Insecure}, Credentials: {Credentials}, Port: {Port}";
    }

    /// <summary>
    /// A Dialer that uses GRPC to connect to the Smart Machine
    /// </summary>
    /// <param name="logger">The <see cref="ILogger{GrpcDialer}"/> to use for state logging</param>
    internal class GrpcDialer(ILogger<GrpcDialer> logger, ILoggerFactory loggerFactory)
    {
        public async ValueTask<ViamChannel> DialDirectAsync(GrpcDialOptions dialOptions,
            CancellationToken cancellationToken = default, [CallerMemberName] string? caller = null)
        {
            logger.LogDialDirect(dialOptions);
            var insecure = dialOptions.Insecure;
            var address = dialOptions.MachineAddress;

            // As the Python SDK does, check that the server really accepts TLS, and only fall back to an insecure
            // connection if that was explicitly allowed.
            if (!insecure && !address.IsFile)
            {
                var speaksTls = await SpeaksTlsAsync(address.IdnHost, address.Port, dialOptions.ConnectTimeout,
                    cancellationToken).ConfigureAwait(false);
                if (!speaksTls)
                {
                    var hasCredentials = dialOptions.Credentials != null;
                    var allowed = hasCredentials
                        ? dialOptions.AllowInsecureWithCredsDowngrade
                        : dialOptions.AllowInsecureDowngrade;
                    if (!allowed)
                        throw new InsecureConnectionException(address.ToString(), hasCredentials);

                    logger.LogWarning("{Address} does not accept secure connections; downgrading to an insecure connection",
                        address);
                    insecure = true;
                    address = new UriBuilder(address) { Scheme = Uri.UriSchemeHttp }.Uri;
                }
            }

            var channelCredentialSecurity = insecure
                ? ChannelCredentials.Insecure
                : ChannelCredentials.SecureSsl;

            var channelOptions = new GrpcChannelOptions()
            {
                LoggerFactory = loggerFactory
            };

            // Custom transport implementation for UnixDomainSockets
            if (dialOptions.MachineAddress.IsFile)
            {
                // This is required because .NET 6.0 is the earliest version supported by the GRPC library and has domain socket support.
#if NET6_0_OR_GREATER
                var socketPath = dialOptions.MachineAddress.LocalPath;
                logger.LogDialUnixSocket(socketPath);
                // Unix domain sockets are supported on Linux, macOS and Windows 10+, which covers every
                // platform viam-server runs modules on.
                var endpoint = new UnixDomainSocketEndPoint(socketPath);
                var factory = new UnixDomainSocketsConnectionFactory(endpoint, logger);
                HttpMessageHandler handler = new SocketsHttpHandler()
                {
                    ConnectCallback = factory.ConnectAsync,
                    UseProxy = false,
                    AllowAutoRedirect = false
                };
                channelOptions.HttpHandler = handler;
                // This is needed to stop the GrpcChannel from trying to dial the actual file, which will fail
                address = new Uri($"http://localhost:9090");
#else
                throw new PlatformNotSupportedException("Unix Domain Sockets are only supported on .NET 6.0 or greater.");
#endif
            }

            AccessTokenProvider? tokenProvider = null;
            global::Grpc.Net.Client.GrpcChannel? grpcChannel = null;
            if (dialOptions.Credentials is { IsAccessToken: true } accessToken)
            {
                // An existing access token is sent as-is; there is nothing to authenticate.
                var authorization = $"Bearer {accessToken.Payload}";
                channelOptions.UnsafeUseInsecureChannelCallCredentials = insecure;
                var callCredentials = CallCredentials.FromInterceptor((_, metadata) =>
                {
                    metadata.Add("authorization", authorization);
                    return Task.CompletedTask;
                });
                channelOptions.Credentials = ChannelCredentials.Create(channelCredentialSecurity, callCredentials);
            }
            else if (dialOptions.Credentials is { } credentials)
            {
                var authEntity = string.IsNullOrEmpty(credentials.AuthEntity)
                    ? dialOptions.MachineAddress.Host
                    : credentials.AuthEntity;
                logger.LogDialCreateAuthChannel();
                // Authenticate once over the same channel and cache the token until it nears expiry, rather than
                // opening a new channel and authenticating on every call.
                tokenProvider = new AccessTokenProvider(async ct =>
                {
                    logger.LogDialAuthStart(authEntity);
                    var authClient = new AuthService.AuthServiceClient(grpcChannel!);
                    var authResponse = await authClient.AuthenticateAsync(
                            new AuthenticateRequest()
                            {
                                Entity = authEntity,
                                Credentials = new global::Proto.Rpc.V1.Credentials()
                                {
                                    Payload = credentials.Payload,
                                    Type = credentials.Type
                                }
                            },
                            cancellationToken: ct)
                        .ConfigureAwait(false);
                    logger.LogDialAuthSuccess(authEntity);
                    return authResponse.AccessToken;
                });

                channelOptions.UnsafeUseInsecureChannelCallCredentials = insecure;
                var callCredentials = CallCredentials.FromInterceptor(async (context, metadata) =>
                {
                    // The authentication call itself must not carry (or wait on) a token.
                    if (IsAuthServiceCall(context.ServiceUrl))
                        return;
                    var token = await tokenProvider.GetTokenAsync(context.CancellationToken).ConfigureAwait(false);
                    metadata.Add("authorization", $"Bearer {token}");
                });

                channelOptions.Credentials = ChannelCredentials.Create(channelCredentialSecurity, callCredentials);
            }

            grpcChannel = global::Grpc.Net.Client.GrpcChannel.ForAddress(address, channelOptions);
            var channel = new GrpcChannel(grpcChannel, address.ToString(), tokenProvider);
            logger.LogDialComplete();
            return channel;
        }

        /// <summary>
        /// Whether the server at <paramref name="host"/>:<paramref name="port"/> accepts TLS. Starts a TLS handshake
        /// and reports false only when the server answers with something other than a TLS record (for example an
        /// HTTP/1.1 or HTTP/2 response from a plaintext server). Any other failure, such as the server being
        /// unreachable, is thrown. The certificate is not checked here; the connection itself checks it.
        /// </summary>
        internal static async Task<bool> SpeaksTlsAsync(string host, int port, TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            if (timeout > TimeSpan.Zero)
                cts.CancelAfter(timeout);
            try
            {
                using var client = new TcpClient();
                await client.ConnectAsync(host, port, cts.Token).ConfigureAwait(false);
                var recorder = new FirstByteRecordingStream(client.GetStream());
                await using var tls = new SslStream(recorder, leaveInnerStreamOpen: false);
                try
                {
                    await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
                    {
                        TargetHost = host,
                        ApplicationProtocols = [SslApplicationProtocol.Http2],
                        RemoteCertificateValidationCallback = (_, _, _, _) => true
                    }, cts.Token).ConfigureAwait(false);
                    return true;
                }
                catch (Exception ex) when (ex is AuthenticationException or IOException
                                           && recorder.FirstByte is { } first && !IsTlsRecordType(first))
                {
                    return false;
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException($"Timed out connecting to {host}:{port} after {timeout}");
            }
        }

        /// <summary>
        /// TLS records start with a content type of change_cipher_spec (20), alert (21), handshake (22) or
        /// application_data (23).
        /// </summary>
        private static bool IsTlsRecordType(byte value) => value is >= 20 and <= 23;

        /// <summary>
        /// Passes reads and writes through, remembering the first byte the server sent.
        /// </summary>
        private sealed class FirstByteRecordingStream(Stream inner) : Stream
        {
            public byte? FirstByte { get; private set; }

            public override bool CanRead => inner.CanRead;
            public override bool CanSeek => false;
            public override bool CanWrite => inner.CanWrite;
            public override long Length => throw new NotSupportedException();

            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            public override void Flush() => inner.Flush();
            public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);

            public override int Read(byte[] buffer, int offset, int count)
            {
                var read = inner.Read(buffer, offset, count);
                Record(buffer.AsSpan(offset, read));
                return read;
            }

            public override async ValueTask<int> ReadAsync(Memory<byte> buffer,
                CancellationToken cancellationToken = default)
            {
                var read = await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                Record(buffer.Span[..read]);
                return read;
            }

            public override Task<int> ReadAsync(byte[] buffer, int offset, int count,
                CancellationToken cancellationToken) =>
                ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

            public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);

            public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer,
                CancellationToken cancellationToken = default) => inner.WriteAsync(buffer, cancellationToken);

            public override Task WriteAsync(byte[] buffer, int offset, int count,
                CancellationToken cancellationToken) =>
                inner.WriteAsync(buffer, offset, count, cancellationToken);

            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                    inner.Dispose();
                base.Dispose(disposing);
            }

            private void Record(ReadOnlySpan<byte> data)
            {
                if (FirstByte == null && data.Length > 0)
                    FirstByte = data[0];
            }
        }

        internal static bool IsAuthServiceCall(string serviceUrl) =>
            serviceUrl.EndsWith("/" + AuthService.Descriptor.FullName, StringComparison.Ordinal);
    }
}
