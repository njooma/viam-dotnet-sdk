using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Viam.Api.Resources;
using Viam.App.V1;
using Viam.Core.Resources;
using Viam.Core.Resources.Services.DiscoveryService;
using Model = Viam.Api.Resources.Model;

namespace Viam.ModularResources.Test
{
    /// <summary>
    /// Calls a discovery service served by a real module host over gRPC.
    /// </summary>
    public class DiscoveryModuleTests
    {
        private UnixSocketModuleHost Host { get; set; } = null!;

        [OneTimeSetUp]
        public async Task StartModule() =>
            Host = await UnixSocketModuleHost.Start(b => b.RegisterResource<IDiscoveryService, FakeDiscovery>(),
                new ComponentConfig
                {
                    Api = "rdk:service:discovery",
                    Model = "test:discovery:fake",
                    Name = "d1",
                    Attributes = new Struct()
                });

        [OneTimeTearDown]
        public async Task StopModule() => await Host.DisposeAsync();

        private DiscoveryServiceClient Client(string name = "d1") =>
            new(new ViamResourceName(DiscoveryServiceClient.SubType, name), Host.Channel,
                NullLogger<DiscoveryServiceClient>.Instance);

        [Test]
        public async Task ServesGetStatusAndDoCommand()
        {
            var status = await Client().GetStatus();
            Assert.That(status.Fields["ready"].BoolValue, Is.True);

            var result = await Client().DoCommand(new Struct { Fields = { ["ping"] = Value.ForBool(true) } });
            Assert.That(result!.Fields["pong"].BoolValue, Is.True);
        }

        [Test]
        public async Task ServesDiscoverResources()
        {
            var extra = new Struct { Fields = { ["prefix"] = Value.ForString("cam") } };

            var discoveries = await Client().DiscoverResources(extra);

            Assert.That(discoveries.Select(d => d.Name), Is.EqualTo(new[] { "cam-0", "cam-1" }));
            Assert.That(discoveries[0].Api, Is.EqualTo("rdk:component:camera"));
            Assert.That(discoveries[0].Attributes.Fields["index"].NumberValue, Is.EqualTo(0));
        }

        [Test]
        public void UnknownResourceIsNotFound()
        {
            var ex = Assert.ThrowsAsync<RpcException>(async () => await Client("missing").DiscoverResources());
            Assert.That(ex!.StatusCode, Is.EqualTo(StatusCode.NotFound));
        }
    }

    internal sealed class FakeDiscovery(ViamResourceName resourceName) : IDiscoveryService, IModularResourceService,
        IAsyncReconfigurable
    {
        public static Model Model { get; } = new("test", "discovery", "fake");
        public static SubType SubType { get; } = DiscoveryServiceClient.SubType;
        public ViamResourceName ResourceName { get; } = resourceName;

        public ValueTask Reconfigure(ComponentConfig config, Dependencies dependencies) => ValueTask.CompletedTask;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        public ValueTask<Struct> GetStatus(TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(new Struct { Fields = { ["ready"] = Value.ForBool(true) } });

        public ValueTask<Struct?> DoCommand(Struct command, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<Struct?>(new Struct
            {
                Fields = { ["pong"] = Value.ForBool(command.Fields["ping"].BoolValue) }
            });

        public Task<ComponentConfig[]> DiscoverResources(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var prefix = extra?.Fields["prefix"].StringValue ?? "res";
            return Task.FromResult(Enumerable.Range(0, 2)
                .Select(i => new ComponentConfig
                {
                    Name = $"{prefix}-{i}",
                    Api = "rdk:component:camera",
                    Model = "test:camera:fake",
                    Attributes = new Struct { Fields = { ["index"] = Value.ForNumber(i) } }
                })
                .ToArray());
        }
    }
}
