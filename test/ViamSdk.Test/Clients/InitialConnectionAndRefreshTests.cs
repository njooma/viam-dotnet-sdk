using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Viam.Api.Resources;
using Viam.Client.Clients;
using Viam.Client.Dialing;
using Viam.Common.V1;
using Viam.Core.Clients;
using Viam.Core.Resources.Components.Motor;
using Viam.Core.Test.Dialing;
using GrpcChannel = Viam.Core.Grpc.GrpcChannel;
using Status = Grpc.Core.Status;

namespace Viam.Core.Test.Clients
{
    public class InitialConnectionAndRefreshTests
    {
        private sealed class TestMachineClient(ViamChannel channel, MachineClientOptions options)
            : MachineClientBase(NullLoggerFactory.Instance, channel, options, redial: null)
        {
            public Task Refresh() => RefreshAsync();
        }

        private static readonly MachineClientOptions NoReconnect = new()
        {
            DisableSessions = true,
            CheckConnectionInterval = TimeSpan.Zero,
            AttemptReconnectInterval = TimeSpan.Zero
        };

        private static DialOptions Options(int port) =>
            DialOptions.FromAddress($"http://127.0.0.1:{port}")
                .SetDisableWebRtc()
                .WithMachineClientOptions(NoReconnect);

        private static ViamChannel Dial(int port)
        {
            var address = new Uri($"http://127.0.0.1:{port}");
            return new GrpcChannel(global::Grpc.Net.Client.GrpcChannel.ForAddress(address), address.ToString());
        }

        private static Func<int, Task> FailFirst(int failures) => call =>
            call <= failures
                ? throw new RpcException(new Status(StatusCode.Unavailable, "not ready"))
                : Task.CompletedTask;

        private static async Task<bool> WaitUntil(Func<bool> condition, TimeSpan timeout)
        {
            var deadline = DateTime.UtcNow + timeout;
            while (DateTime.UtcNow < deadline)
            {
                if (condition())
                    return true;
                await Task.Delay(20);
            }

            return condition();
        }

        private static ViamResourceName Motor(string name) => new(MotorClient.SubType, name);

        [Test]
        public async Task RetriesTheInitialConnectionThreeTimesByDefault()
        {
            await using var server = await DialTestServer.StartAsync(
                recorder: new DialTestRecorder { BeforeResourceNames = FailFirst(2) });

            await using var client = await MachineClient.CreateFromDialOptions(Options(server.Port));

            Assert.That(server.Recorder.ResourceNamesCalls, Is.EqualTo(3));
        }

        [Test]
        public async Task GivesUpAfterTheConfiguredAttempts()
        {
            await using var server = await DialTestServer.StartAsync(
                recorder: new DialTestRecorder { BeforeResourceNames = FailFirst(10) });

            var ex = Assert.ThrowsAsync<RpcException>(async () =>
                await MachineClient.CreateFromDialOptions(Options(server.Port).WithInitialConnectionAttempts(2)));

            Assert.That(ex!.StatusCode, Is.EqualTo(StatusCode.Unavailable));
            Assert.That(server.Recorder.ResourceNamesCalls, Is.EqualTo(2));
        }

        [TestCase(0)]
        [TestCase(-1)]
        public async Task ZeroOrNegativeAttemptsRetryUntilConnected(int attempts)
        {
            await using var server = await DialTestServer.StartAsync(
                recorder: new DialTestRecorder { BeforeResourceNames = FailFirst(5) });

            await using var client = await MachineClient.CreateFromDialOptions(
                Options(server.Port).WithInitialConnectionAttempts(attempts));

            Assert.That(server.Recorder.ResourceNamesCalls, Is.EqualTo(6));
        }

        [Test]
        public async Task KeepsTryingUntilTheMachineIsUp()
        {
            var port = DialTestServer.FreePort();
            var connecting = MachineClient.CreateFromDialOptions(
                Options(port).WithInitialConnectionAttempts(0, TimeSpan.FromSeconds(2))).AsTask();

            await Task.Delay(300);
            Assert.That(connecting.IsCompleted, Is.False);

            await using var server = await DialTestServer.StartAsync(port: port);
            await using var client = await connecting.WaitAsync(TimeSpan.FromSeconds(10));

            Assert.That(server.Recorder.ResourceNamesCalls, Is.EqualTo(1));
        }

        [Test]
        public async Task EachAttemptHasItsOwnTimeout()
        {
            // The first call hangs past the attempt timeout; the second attempt succeeds.
            await using var server = await DialTestServer.StartAsync(recorder: new DialTestRecorder
            {
                BeforeResourceNames = call => call == 1 ? Task.Delay(TimeSpan.FromSeconds(10)) : Task.CompletedTask
            });

            await using var client = await MachineClient.CreateFromDialOptions(
                    Options(server.Port).WithInitialConnectionAttempts(2, TimeSpan.FromMilliseconds(500)))
                .AsTask().WaitAsync(TimeSpan.FromSeconds(5));

            Assert.That(server.Recorder.ResourceNamesCalls, Is.EqualTo(2));
        }

        [Test]
        public void CancellingStopsRetrying()
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
            var port = DialTestServer.FreePort();

            Assert.That(async () => await MachineClient.CreateFromDialOptions(
                    Options(port).WithInitialConnectionAttempts(0), cts.Token),
                Throws.InstanceOf<OperationCanceledException>().Or.InstanceOf<RpcException>());
        }

        [Test]
        public async Task PeriodicRefreshPicksUpAddedAndRemovedResources()
        {
            await using var server = await FakeMachineServer.StartAsync();
            var options = NoReconnect with { RefreshInterval = TimeSpan.FromMilliseconds(100) };
            await using var client = new TestMachineClient(
                new GrpcChannel(global::Grpc.Net.Client.GrpcChannel.ForAddress(server.Address),
                    server.Address.ToString()), options);
            await client.Refresh();
            Assert.That(client.KnownResourceNames, Is.EquivalentTo(new[] { Motor("m1") }));

            server.State.Resources.Add(new ResourceName
            {
                Namespace = "rdk",
                Type = "component",
                Subtype = "motor",
                Name = "m2"
            });
            Assert.That(await WaitUntil(() => client.KnownResourceNames.Contains(Motor("m2")),
                TimeSpan.FromSeconds(5)), Is.True);

            server.State.Resources.RemoveAt(0);
            Assert.That(await WaitUntil(() => !client.KnownResourceNames.Contains(Motor("m1")),
                TimeSpan.FromSeconds(5)), Is.True);
        }

        [Test]
        public async Task NoPeriodicRefreshByDefault()
        {
            await using var server = await DialTestServer.StartAsync();
            await using var client = new TestMachineClient(Dial(server.Port), NoReconnect);
            await client.Refresh();

            await Task.Delay(500);

            Assert.That(server.Recorder.ResourceNamesCalls, Is.EqualTo(1));
        }

        [Test]
        public async Task PeriodicRefreshSurvivesFailuresAndStopsOnDispose()
        {
            // Every other refresh fails; refreshing carries on regardless.
            await using var server = await DialTestServer.StartAsync(recorder: new DialTestRecorder
            {
                BeforeResourceNames = call => call % 2 == 0
                    ? throw new RpcException(new Status(StatusCode.Internal, "boom"))
                    : Task.CompletedTask
            });
            var client = new TestMachineClient(Dial(server.Port),
                NoReconnect with { RefreshInterval = TimeSpan.FromMilliseconds(50) });

            Assert.That(await WaitUntil(() => server.Recorder.ResourceNamesCalls >= 5, TimeSpan.FromSeconds(5)),
                Is.True);

            await client.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
            var calls = server.Recorder.ResourceNamesCalls;
            await Task.Delay(300);
            Assert.That(server.Recorder.ResourceNamesCalls, Is.EqualTo(calls));
        }

        [Test]
        public async Task DialOptionsRefreshIntervalReachesTheClient()
        {
            await using var server = await DialTestServer.StartAsync();

            await using var client = await MachineClient.CreateFromDialOptions(
                Options(server.Port).WithRefreshInterval(TimeSpan.FromMilliseconds(50)));

            Assert.That(await WaitUntil(() => server.Recorder.ResourceNamesCalls >= 3, TimeSpan.FromSeconds(5)),
                Is.True);
        }
    }
}
