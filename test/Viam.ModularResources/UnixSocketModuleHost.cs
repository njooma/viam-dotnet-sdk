using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using Viam.App.V1;
using Viam.Module.V1;

namespace Viam.ModularResources.Test
{
    /// <summary>
    /// Runs a real module host on a Unix socket, adds resources to it through the module service as viam-server
    /// would, and exposes a channel for calling the module's resources.
    /// </summary>
    internal sealed class UnixSocketModuleHost : IAsyncDisposable
    {
        private readonly string _socket;
        private readonly Module _module;

        private UnixSocketModuleHost(string socket, Module module, Viam.Core.Grpc.GrpcChannel channel)
        {
            _socket = socket;
            _module = module;
            Channel = channel;
        }

        /// <summary>
        /// The connection to the module.
        /// </summary>
        public Viam.Core.Grpc.GrpcChannel Channel { get; }

        /// <summary>
        /// Start a module with the resource models <paramref name="register"/> registers, and add
        /// <paramref name="resources"/> to it.
        /// </summary>
        public static async Task<UnixSocketModuleHost> Start(Func<ModuleBuilder, ModuleBuilder> register,
            params ComponentConfig[] resources)
        {
            var socket = Path.Combine(Path.GetTempPath(), $"wm{Guid.NewGuid():N}"[..10] + ".sock");
            var module = register(new ModuleBuilder(new ModuleArguments(socket, LogLevel.Warning, TcpMode: false)))
                .Build();
            await module.Start();

            var handler = new SocketsHttpHandler
            {
                ConnectCallback = async (_, ct) =>
                {
                    var s = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                    await s.ConnectAsync(new UnixDomainSocketEndPoint(socket), ct);
                    return new NetworkStream(s, ownsSocket: true);
                }
            };
            var grpcChannel = Grpc.Net.Client.GrpcChannel.ForAddress("http://localhost",
                new Grpc.Net.Client.GrpcChannelOptions { HttpHandler = handler });
            var channel = new Viam.Core.Grpc.GrpcChannel(grpcChannel, "module"); // disposes grpcChannel

            var moduleClient = new ModuleService.ModuleServiceClient(channel);
            foreach (var resource in resources)
            {
                await moduleClient.AddResourceAsync(new AddResourceRequest { Config = resource });
            }

            return new UnixSocketModuleHost(socket, module, channel);
        }

        public async ValueTask DisposeAsync()
        {
            Channel.Dispose();
            await _module.Stop();
            File.Delete(_socket);
        }
    }
}
