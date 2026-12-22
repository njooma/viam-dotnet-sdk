using Grpc.Core;
using Grpc.Net.Client;
using Microsoft.Extensions.Logging;
using System;
using System.Net.Http;
using System.Net.Sockets;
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
        public override string ToString() =>
            $"Address: {MachineAddress}, Insecure: {Insecure}, Credentials: {Credentials}, Port: {Port}";
    }

    /// <summary>
    /// A Dialer that uses GRPC to connect to the Smart Machine
    /// </summary>
    /// <param name="logger">The <see cref="ILogger{GrpcDialer}"/> to use for state logging</param>
    internal class GrpcDialer(ILogger<GrpcDialer> logger, ILoggerFactory loggerFactory)
    {
        public ValueTask<ViamChannel> DialDirectAsync(GrpcDialOptions dialOptions,
            CancellationToken cancellationToken = default, [CallerMemberName] string? caller = null)
        {
            logger.LogDialDirect(dialOptions);
            var channelCredentialSecurity = dialOptions.Insecure
                ? ChannelCredentials.Insecure
                : ChannelCredentials.SecureSsl;

            var channelOptions = new GrpcChannelOptions()
            {
                //Credentials = channelCredentialSecurity,
                LoggerFactory = loggerFactory
            };
            var address = dialOptions.MachineAddress;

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
            if (dialOptions.Credentials is { } credentials)
            {
                logger.LogDialCreateAuthChannel();
                // Authenticate once over the same channel and cache the token until it nears expiry, rather than
                // opening a new channel and authenticating on every call.
                tokenProvider = new AccessTokenProvider(async ct =>
                {
                    logger.LogDialAuthStart(credentials.AuthEntity);
                    var authClient = new AuthService.AuthServiceClient(grpcChannel!);
                    var authResponse = await authClient.AuthenticateAsync(
                            new AuthenticateRequest()
                            {
                                Entity = credentials.AuthEntity,
                                Credentials = new global::Proto.Rpc.V1.Credentials()
                                {
                                    Payload = credentials.Payload,
                                    Type = credentials.Type
                                }
                            },
                            cancellationToken: ct)
                        .ConfigureAwait(false);
                    logger.LogDialAuthSuccess(credentials.AuthEntity);
                    return authResponse.AccessToken;
                });

                channelOptions.UnsafeUseInsecureChannelCallCredentials = dialOptions.Insecure;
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
            return new ValueTask<ViamChannel>(channel);
        }

        internal static bool IsAuthServiceCall(string serviceUrl) =>
            serviceUrl.EndsWith("/" + AuthService.Descriptor.FullName, StringComparison.Ordinal);
    }
}
