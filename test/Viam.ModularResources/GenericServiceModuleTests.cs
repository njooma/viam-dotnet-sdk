using System.Net.Sockets;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Viam.Api.Resources;
using Viam.App.V1;
using Viam.Core.Resources;
using Viam.Core.Resources.Services.GenericService;
using Viam.Module.V1;
using Model = Viam.Api.Resources.Model;

namespace Viam.ModularResources.Test
{
    /// <summary>
    /// Runs a real module host serving a generic service on a Unix socket and calls it over gRPC, as viam-server would.
    /// </summary>
    public class GenericServiceModuleTests
    {
        private string _socket = null!;
        private Module _module = null!;
        private Viam.Core.Grpc.GrpcChannel _channel = null!;

        [OneTimeSetUp]
        public async Task StartModule()
        {
            _socket = Path.Combine(Path.GetTempPath(), $"gs{Guid.NewGuid():N}"[..10] + ".sock");
            _module = new ModuleBuilder(new ModuleArguments(_socket, LogLevel.Warning, TcpMode: false))
                .RegisterResource<IGenericService, FakeGenericService>()
                .Build();
            await _module.Start();

            var handler = new SocketsHttpHandler
            {
                ConnectCallback = async (_, ct) =>
                {
                    var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                    await socket.ConnectAsync(new UnixDomainSocketEndPoint(_socket), ct);
                    return new NetworkStream(socket, ownsSocket: true);
                }
            };
            var grpcChannel = Grpc.Net.Client.GrpcChannel.ForAddress("http://localhost",
                new Grpc.Net.Client.GrpcChannelOptions { HttpHandler = handler });
            _channel = new Viam.Core.Grpc.GrpcChannel(grpcChannel, "module"); // disposes grpcChannel

            var moduleClient = new Viam.Module.V1.ModuleService.ModuleServiceClient(_channel);
            await moduleClient.AddResourceAsync(new AddResourceRequest
            {
                Config = new ComponentConfig { Api = "rdk:service:generic", Model = "test:generic:fake", Name = "g1", Attributes = new Struct() }
            });
        }

        [OneTimeTearDown]
        public async Task StopModule()
        {
            _channel.Dispose();
            await _module.Stop();
            File.Delete(_socket);
        }

        private GenericServiceClient Client(string name) =>
            new(new ViamResourceName(GenericServiceClient.SubType, name), _channel, NullLogger<GenericServiceClient>.Instance);

        [Test]
        public async Task ReadyAdvertisesTheGenericServiceModel()
        {
            var moduleClient = new Viam.Module.V1.ModuleService.ModuleServiceClient(_channel);
            var ready = await moduleClient.ReadyAsync(new ReadyRequest { ParentAddress = "/tmp/unused-parent.sock" });
            var handler = ready.Handlermap.Handlers.Single();
            Assert.That(handler.Subtype.ProtoService, Is.EqualTo("viam.service.generic.v1.GenericService"));
            Assert.That(handler.Subtype.Subtype.Type, Is.EqualTo("service"));
            Assert.That(handler.Subtype.Subtype.Subtype, Is.EqualTo("generic"));
            Assert.That(handler.Models, Is.EqualTo(new[] { "test:generic:fake" }));
        }

        [Test]
        public async Task ServesGetStatus()
        {
            var status = await Client("g1").GetStatus();
            Assert.That(status.Fields["counter"].NumberValue, Is.EqualTo(42));
        }

        [Test]
        public async Task ServesDoCommand()
        {
            var result = await Client("g1").DoCommand(new Struct { Fields = { ["echo"] = Value.ForString("hello") } });
            Assert.That(result!.Fields["echo"].StringValue, Is.EqualTo("hello"));
        }

        [Test]
        public void UnsupportedCommandsAreUnimplemented()
        {
            var ex = Assert.ThrowsAsync<RpcException>(async () =>
                await Client("g1").DoCommand(new Struct { Fields = { ["launch"] = Value.ForBool(true) } }));
            Assert.That(ex!.StatusCode, Is.EqualTo(StatusCode.Unimplemented));
        }

        [Test]
        public void UnknownResourceIsNotFound()
        {
            var ex = Assert.ThrowsAsync<RpcException>(async () => await Client("missing").DoCommand(new Struct()));
            Assert.That(ex!.StatusCode, Is.EqualTo(StatusCode.NotFound));
        }
    }

    internal sealed class FakeGenericService(ViamResourceName resourceName) : IGenericService, IModularResourceService, IAsyncReconfigurable
    {
        public static Model Model { get; } = new("test", "generic", "fake");
        public static SubType SubType { get; } = GenericServiceClient.SubType;
        public ViamResourceName ResourceName { get; } = resourceName;

        public ValueTask Reconfigure(ComponentConfig config, Dependencies dependencies) => ValueTask.CompletedTask;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        public ValueTask<Struct> GetStatus(TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(new Struct { Fields = { ["counter"] = Value.ForNumber(42) } });

        public ValueTask<Struct?> DoCommand(Struct command, TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            command.Fields.TryGetValue("echo", out var echo)
                ? ValueTask.FromResult<Struct?>(new Struct { Fields = { ["echo"] = echo } })
                : throw new NotImplementedException($"Unsupported command {command}");
    }
}
