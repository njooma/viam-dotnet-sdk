using Microsoft.Extensions.Logging.Abstractions;
using Viam.Core.Clients;
using Viam.Core.Resources.Components.Motor;
using GrpcChannel = Viam.Core.Grpc.GrpcChannel;

namespace Viam.Core.Test.Clients
{
    public class SessionAndReconnectTests
    {
        private sealed class TestMachineClient(
            ViamChannel channel,
            MachineClientOptions options,
            Func<CancellationToken, ValueTask<ViamChannel>>? redial = null)
            : MachineClientBase(NullLoggerFactory.Instance, channel, options, redial)
        {
            public Task Refresh() => RefreshAsync();
        }

        private static ViamChannel Dial(FakeMachineServer server) =>
            new GrpcChannel(global::Grpc.Net.Client.GrpcChannel.ForAddress(server.Address), server.Address.ToString());

        private static readonly MachineClientOptions NoReconnect = new()
        {
            CheckConnectionInterval = TimeSpan.Zero,
            AttemptReconnectInterval = TimeSpan.Zero
        };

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

        [Test]
        public void MonitoredMethodsComeFromProtoOptions()
        {
            Assert.That(SessionManager.MonitoredMethods, Does.Contain("/viam.component.motor.v1.MotorService/SetPower"));
            Assert.That(SessionManager.MonitoredMethods, Does.Contain("/viam.component.arm.v1.ArmService/MoveToPosition"));
            Assert.That(SessionManager.MonitoredMethods,
                Does.Not.Contain("/viam.component.motor.v1.MotorService/GetPosition"));
        }

        [Test]
        public async Task AttachesSessionToMonitoredCallsAndSendsHeartbeats()
        {
            await using var server = await FakeMachineServer.StartAsync(new FakeMachineState
            {
                HeartbeatWindow = TimeSpan.FromMilliseconds(250)
            });
            await using var client = new TestMachineClient(Dial(server), NoReconnect);
            await client.Refresh();
            var motor = await client.GetComponent<IMotorClient>(new Viam.Api.Resources.ViamResourceName(MotorClient.SubType, "m1"));

            await motor.SetPower(0.5);
            await motor.GetPosition();

            var calls = server.State.Calls.ToArray();
            Assert.That(calls[0], Is.EqualTo(("SetPower", (string?)"server-session-1")));
            Assert.That(calls[1], Is.EqualTo(("GetPosition", (string?)null)));
            Assert.That(client.SessionId, Is.EqualTo("server-session-1"));
            Assert.That(await WaitUntil(() => server.State.HeartbeatCalls >= 2, TimeSpan.FromSeconds(5)), Is.True);
            Assert.That(server.State.StartSessionCalls, Is.EqualTo(1));
        }

        [Test]
        public async Task StartsNewSessionAfterExpiry()
        {
            await using var server = await FakeMachineServer.StartAsync();
            await using var client = new TestMachineClient(Dial(server), NoReconnect);
            await client.Refresh();
            var motor = await client.GetComponent<IMotorClient>(new Viam.Api.Resources.ViamResourceName(MotorClient.SubType, "m1"));

            await motor.SetPower(0.5);
            server.State.ExpireNextSetPower = true;
            Assert.ThrowsAsync<global::Grpc.Core.RpcException>(async () => await motor.SetPower(0.5));
            await motor.SetPower(0.5);

            var sessions = server.State.Calls.Select(c => c.SessionId).ToArray();
            Assert.That(sessions, Is.EqualTo(new[] { "server-session-1", "server-session-1", "server-session-2" }));
        }

        [Test]
        public async Task ProceedsWithoutSessionWhenUnsupported()
        {
            await using var server = await FakeMachineServer.StartAsync(new FakeMachineState { SessionsSupported = false });
            await using var client = new TestMachineClient(Dial(server), NoReconnect);
            await client.Refresh();
            var motor = await client.GetComponent<IMotorClient>(new Viam.Api.Resources.ViamResourceName(MotorClient.SubType, "m1"));

            await motor.SetPower(0.5);
            await motor.SetPower(0.5);

            Assert.That(server.State.Calls.Select(c => c.SessionId), Is.All.Null);
            Assert.That(server.State.StartSessionCalls, Is.EqualTo(1));
        }

        [Test]
        public async Task DisabledSessionsNeverStartASession()
        {
            await using var server = await FakeMachineServer.StartAsync();
            await using var client = new TestMachineClient(Dial(server), NoReconnect with { DisableSessions = true });
            await client.Refresh();
            var motor = await client.GetComponent<IMotorClient>(new Viam.Api.Resources.ViamResourceName(MotorClient.SubType, "m1"));

            await motor.SetPower(0.5);

            Assert.That(server.State.StartSessionCalls, Is.EqualTo(0));
            Assert.That(server.State.Calls.Single().SessionId, Is.Null);
        }

        [Test]
        public async Task ReconnectsAfterConnectionLoss()
        {
            var first = await FakeMachineServer.StartAsync(new FakeMachineState { Name = "first" });
            await using var second = await FakeMachineServer.StartAsync(new FakeMachineState { Name = "second" });
            var redials = 0;
            var options = new MachineClientOptions
            {
                CheckConnectionInterval = TimeSpan.FromMilliseconds(100),
                AttemptReconnectInterval = TimeSpan.FromMilliseconds(50),
                CheckConnectionTimeout = TimeSpan.FromMilliseconds(500)
            };
            await using var client = new TestMachineClient(Dial(first), options, _ =>
            {
                Interlocked.Increment(ref redials);
                return ValueTask.FromResult(Dial(second));
            });
            await client.Refresh();
            var motor = await client.GetComponent<IMotorClient>(new Viam.Api.Resources.ViamResourceName(MotorClient.SubType, "m1"));
            await motor.SetPower(0.5);
            Assert.That(first.State.Calls, Has.Count.EqualTo(1));

            await first.DisposeAsync();

            Assert.That(await WaitUntil(() => redials > 0 && client.IsConnected, TimeSpan.FromSeconds(10)), Is.True);

            // The existing resource client keeps working over the new connection, with a new session.
            await motor.SetPower(0.5);
            Assert.That(second.State.Calls.Single(), Is.EqualTo(("SetPower", (string?)"second-session-1")));
        }
    }
}
