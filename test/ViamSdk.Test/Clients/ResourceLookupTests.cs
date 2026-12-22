using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Viam.Api.Resources;
using Viam.Common.V1;
using Viam.Core.Clients;
using Viam.Core.Resources;
using Viam.Core.Resources.Components.Arm;
using Viam.Core.Resources.Components.Generic;
using Viam.Core.Resources.Components.Motor;
using GrpcChannel = Viam.Core.Grpc.GrpcChannel;

namespace Viam.Core.Test.Clients
{
    public class ResourceLookupTests
    {
        private sealed class TestMachineClient(ViamChannel channel)
            : MachineClientBase(NullLoggerFactory.Instance, channel)
        {
            public Task Refresh() => RefreshAsync();
        }

        private FakeMachineServer _server = null!;
        private TestMachineClient _client = null!;

        private static ResourceName Rn(string ns, string type, string subtype, string name) =>
            new() { Namespace = ns, Type = type, Subtype = subtype, Name = name };

        [SetUp]
        public async Task SetUp()
        {
            var state = new FakeMachineState();
            state.Resources.Add(Rn("rdk", "component", "generic", "g1"));
            state.Resources.Add(Rn("acme", "component", "arm", "not-an-rdk-arm"));
            _server = await FakeMachineServer.StartAsync(state);
            _client = new TestMachineClient(new GrpcChannel(
                global::Grpc.Net.Client.GrpcChannel.ForAddress(_server.Address), _server.Address.ToString()));
            await _client.Refresh();
        }

        [TearDown]
        public async Task TearDown()
        {
            await _client.DisposeAsync();
            await _server.DisposeAsync();
        }

        [Test]
        public async Task ResolvesGenericComponent()
        {
            var generic = await _client.GetComponent<IGenericClient>(new ViamResourceName(SubType.Generic, "g1"));
            Assert.That(generic.ResourceName.Name, Is.EqualTo("g1"));
        }

        [Test]
        public void DoesNotTreatOtherNamespacesAsRdk()
        {
            var name = new ViamResourceName(new SubType("acme", "component", "arm"), "not-an-rdk-arm");
            var ex = Assert.ThrowsAsync<ComponentNotFoundException>(() => _client.GetComponent<IArmClient>(name));
            Assert.That(ex!.Message, Does.Contain("No client is registered for acme:component:arm"));
        }

        [Test]
        public async Task ResolvesCustomApiAfterRegistration()
        {
            var widget = new SubType("acme", "component", $"widget{Guid.NewGuid():N}");
            _server.State.Resources.Add(Rn(widget.Namespace, widget.ResourceType, widget.ResourceSubType, "w1"));
            var name = new ViamResourceName(widget, "w1");

            Assert.ThrowsAsync<ComponentNotFoundException>(() => _client.GetComponent(name));

            ResourceClientRegistry.Register(widget,
                (n, c, l) => new GenericClient(n, c, l.CreateLogger<GenericClient>()));
            var resource = await _client.GetComponent(name);

            Assert.That(resource.ResourceName, Is.EqualTo(name));
            Assert.Throws<ResourceAlreadyRegisteredException>(() =>
                ResourceClientRegistry.Register(widget, (n, c, l) => new GenericClient(n, c, l.CreateLogger<GenericClient>())));
        }

        [Test]
        public async Task ForgetsRemovedResources()
        {
            var m1 = new ViamResourceName(SubType.Motor, "m1");
            Assert.That(await _client.GetComponent<IMotorClient>(m1), Is.Not.Null);

            _server.State.Resources.RemoveAll(r => r.Name == "m1");
            await _client.Refresh();

            Assert.ThrowsAsync<ComponentNotFoundException>(() => _client.GetComponent<IMotorClient>(m1));
        }

        [Test]
        public void WrongTypeThrowsComponentNotFound()
        {
            var m1 = new ViamResourceName(SubType.Motor, "m1");
            var ex = Assert.ThrowsAsync<ComponentNotFoundException>(() => _client.GetComponent<IArmClient>(m1));
            Assert.That(ex!.Message, Does.Contain("not a IArmClient"));
        }
    }
}

namespace Viam.Core.Test.Clients
{
    public class ResourceLookupConcurrencyTests
    {
        private sealed class TestMachineClient(ViamChannel channel)
            : MachineClientBase(Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance, channel)
        {
            public Task Refresh() => RefreshAsync();
        }

        [Test]
        public async Task ConcurrentRefreshesAndLookupsAreSafe()
        {
            var state = new FakeMachineState();
            for (var i = 0; i < 50; i++)
                state.Resources.Add(new ResourceName { Namespace = "rdk", Type = "component", Subtype = "motor", Name = $"motor{i}" });
            await using var server = await FakeMachineServer.StartAsync(state);
            await using var client = new TestMachineClient(new GrpcChannel(
                global::Grpc.Net.Client.GrpcChannel.ForAddress(server.Address), server.Address.ToString()));

            var tasks = Enumerable.Range(0, 200).Select(i => Task.Run(async () =>
            {
                if (i % 2 == 0)
                    await client.Refresh();
                var motor = await client.GetComponent<IMotorClient>(
                    new ViamResourceName(SubType.Motor, $"motor{i % 50}"));
                Assert.That(motor.ResourceName.Name, Is.EqualTo($"motor{i % 50}"));
            }));

            await Task.WhenAll(tasks);
        }
    }
}
