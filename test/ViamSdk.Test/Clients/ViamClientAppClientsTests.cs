using Microsoft.Extensions.Logging.Abstractions;
using Viam.App.V1;
using Viam.Client.Clients;
using Viam.Client.Dialing;
using Viam.Core.Clients;
using Viam.Core.Test.App;

namespace Viam.Core.Test.Clients
{
    public class ViamClientAppClientsTests
    {
        private sealed class FakeChannel(FakeCallInvoker invoker) : ViamChannel("app.test")
        {
            protected override global::Grpc.Core.CallInvoker GetCallInvoker() => invoker;
            public override void Dispose() { }
        }

        /// <summary>A Viam client that records the machines it is asked to dial instead of dialing them.</summary>
        private sealed class DialRecordingViamClient(FakeCallInvoker invoker)
            : ViamClientBase(NullLoggerFactory.Instance, new FakeChannel(invoker))
        {
            public List<string> Dialed { get; } = [];

            protected override ValueTask<IMachineClient> DialMachine(string address, CancellationToken cancellationToken)
            {
                Dialed.Add(address);
                return ValueTask.FromResult<IMachineClient>(null!);
            }
        }

        private sealed class PlainViamClient(FakeCallInvoker invoker)
            : ViamClientBase(NullLoggerFactory.Instance, new FakeChannel(invoker));

        [Test]
        public async Task ClientsCallThroughTheViamClientsChannel()
        {
            var invoker = new FakeCallInvoker();
            await using var client = new PlainViamClient(invoker);

            await client.AppClient.ListLocations("org-1");
            await client.DataClient.TagsByFilter();
            await client.MlTrainingClient.ListContainers("org-1");
            await client.BillingClient.GetInvoicesSummary("org-1");
            await client.CreateProvisioningClient().GetNetworkList();

            Assert.That(invoker.Calls.Select(c => c.Method), Is.EqualTo(new[]
            {
                "/viam.app.v1.AppService/ListLocations",
                "/viam.app.data.v1.DataService/TagsByFilter",
                "/viam.app.mltraining.v1.MLTrainingService/ListContainers",
                "/viam.app.v1.BillingService/GetInvoicesSummary",
                "/viam.provisioning.v1.ProvisioningService/GetNetworkList"
            }));
        }

        [Test]
        public async Task ClientPropertiesAreCachedAndFactoriesCreateNewClients()
        {
            await using var client = new PlainViamClient(new FakeCallInvoker());

            Assert.That(client.AppClient, Is.SameAs(client.AppClient));
            Assert.That(client.DataClient, Is.SameAs(client.DataClient));
            Assert.That(client.MlTrainingClient, Is.SameAs(client.MlTrainingClient));
            Assert.That(client.BillingClient, Is.SameAs(client.BillingClient));
            Assert.That(client.CreateAppClient(), Is.Not.SameAs(client.AppClient));
            Assert.That(client.CreateDataClient(), Is.Not.SameAs(client.DataClient));
            Assert.That(client.CreateMlTrainingClient(), Is.Not.SameAs(client.MlTrainingClient));
            Assert.That(client.CreateBillingClient(), Is.Not.SameAs(client.BillingClient));
            Assert.That(client.CreateDataSyncClient(), Is.Not.Null);
        }

        [Test]
        public async Task ConnectToMachineByAddressDialsTheAddress()
        {
            var invoker = new FakeCallInvoker();
            await using var client = new DialRecordingViamClient(invoker);

            await client.ConnectToMachine(address: "robot.example.viam.cloud");
            await client.ConnectToMachine(address: "other.example.viam.cloud", id: "ignored");

            Assert.That(client.Dialed, Is.EqualTo(new[] { "robot.example.viam.cloud", "other.example.viam.cloud" }));
            Assert.That(invoker.Requests, Is.Empty);
        }

        [Test]
        public async Task ConnectToMachineByIdDialsTheMainPart()
        {
            var invoker = new FakeCallInvoker().Respond(new GetRobotPartsResponse
            {
                Parts =
                {
                    new RobotPart { Id = "part-2", MainPart = false, Fqdn = "remote.example.viam.cloud" },
                    new RobotPart { Id = "part-1", MainPart = true, Fqdn = "main.example.viam.cloud" }
                }
            });
            await using var client = new DialRecordingViamClient(invoker);

            await client.ConnectToMachine(id: "robot-1");

            Assert.That(invoker.Single<GetRobotPartsRequest>().RobotId, Is.EqualTo("robot-1"));
            Assert.That(client.Dialed, Is.EqualTo(new[] { "main.example.viam.cloud" }));
        }

        [Test]
        public async Task ConnectToMachineByIdFailsWithoutAMainPart()
        {
            var invoker = new FakeCallInvoker().Respond(new GetRobotPartsResponse
            {
                Parts = { new RobotPart { MainPart = false, Fqdn = "remote.example.viam.cloud" } }
            });
            await using var client = new DialRecordingViamClient(invoker);

            Assert.ThrowsAsync<InvalidOperationException>(async () => await client.ConnectToMachine(id: "robot-1"));
            Assert.That(client.Dialed, Is.Empty);
        }

        [Test]
        public async Task ConnectToMachineRequiresAnAddressOrId()
        {
            var invoker = new FakeCallInvoker();
            await using var client = new DialRecordingViamClient(invoker);

            Assert.ThrowsAsync<ArgumentException>(async () => await client.ConnectToMachine());
            Assert.ThrowsAsync<ArgumentException>(async () => await client.ConnectToMachine(address: " ", id: ""));
            Assert.That(invoker.Requests, Is.Empty);
        }

        [Test]
        public async Task TheBaseClientCannotDialMachines()
        {
            await using var client = new PlainViamClient(new FakeCallInvoker());

            Assert.ThrowsAsync<NotSupportedException>(async () => await client.ConnectToMachine("robot.example"));
        }

        private const string KeyId = "6f8a2c1e-3b4d-4e5f-8a9b-0c1d2e3f4a5b";

        [Test]
        public async Task ViamClientDialsMachinesWithItsCredentials()
        {
            var loggerFactory = new NullLoggerFactory();
            var machineOptions = new MachineClientOptions { DisableSessions = true };
            var appOptions = DialOptions.FromCloud()
                .WithApiCredentials("secret-key", KeyId)
                .WithLogging(loggerFactory)
                .WithConnectTimeout(TimeSpan.FromSeconds(7))
                .WithMachineClientOptions(machineOptions);
            await using var client = new ViamClient(appOptions, new FakeChannel(new FakeCallInvoker()));

            var options = client.CreateMachineDialOptions("robot.example.viam.cloud");

            Assert.That(options.MachineAddress, Is.EqualTo("robot.example.viam.cloud"));
            Assert.That(options.Credentials, Is.EqualTo(new Viam.Core.Grpc.ApiCredentials("secret-key", KeyId)));
            Assert.That(options.LoggerFactory, Is.SameAs(loggerFactory));
            Assert.That(options.ConnectTimeout, Is.EqualTo(TimeSpan.FromSeconds(7)));
            Assert.That(options.MachineClientOptions, Is.EqualTo(machineOptions));
            Assert.That(options.DisableWebRtc, Is.False, "machines are dialed over WebRTC, unlike app");
        }

        [Test]
        public async Task ViamClientCannotDialMachinesOverWebRtcWithAnAccessToken()
        {
            var appOptions = DialOptions.FromCloud().WithAccessToken("token");
            await using var client = new ViamClient(appOptions, new FakeChannel(new FakeCallInvoker()));

            var ex = Assert.Throws<NotSupportedException>(() => client.CreateMachineDialOptions("robot.example"));
            Assert.That(ex!.Message, Does.Contain("SetDisableWebRtc"));
        }

        [Test]
        public async Task ViamClientWithoutCredentialsDialsMachinesWithoutCredentials()
        {
            await using var client = new ViamClient(DialOptions.FromCloud(), new FakeChannel(new FakeCallInvoker()));

            Assert.That(client.CreateMachineDialOptions("robot.example").Credentials, Is.Null);
        }
    }
}
