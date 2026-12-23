using Microsoft.Extensions.Logging.Abstractions;
using Viam.Client.Clients;
using Viam.Client.Dialing;
using Viam.Core.Grpc;
using Viam.Robot.V1;

namespace Viam.Core.Test.Dialing
{
    public class AccessTokenTests
    {
        private const string AuthenticatePath = "/proto.rpc.v1.AuthService/Authenticate";
        private const string ApiKeyId = "8f7ad4b7-0d5c-4a1b-9a47-3b3a9c1c3a10";

        private static DialOptions Options(DialTestServer server) =>
            DialOptions.FromAddress($"http://127.0.0.1:{server.Port}")
                .SetDisableWebRtc()
                .WithInitialConnectionAttempts(1);

        [Test]
        public async Task MachineClientSendsTheAccessTokenWithoutAuthenticating()
        {
            await using var server = await DialTestServer.StartAsync();

            await using (await MachineClient.CreateFromDialOptions(Options(server).WithAccessToken("my-token")))
            {
            }

            var requests = server.Recorder.Requests.ToArray();
            Assert.That(requests.Select(r => r.Path), Does.Contain("/viam.robot.v1.RobotService/ResourceNames"));
            Assert.That(requests.Select(r => r.Path), Does.Not.Contain(AuthenticatePath));
            Assert.That(requests.Select(r => r.Authorization), Has.All.EqualTo("Bearer my-token"));
        }

        [Test]
        public async Task ViamClientDialsWithTheAccessTokenWithoutAuthenticating()
        {
            await using var server = await DialTestServer.StartAsync();
            var options = Options(server).WithAccessToken("my-token");

            await using (await ViamClient.CreateFromDialOptions(options))
            {
            }

            // ViamClient dials directly over gRPC, as here; every call carries the token.
            var dialer = new Dialer(NullLoggerFactory.Instance);
            using var channel = await dialer.DialGrpcDirectAsync(options.ToGrpcDialOptions());
            await new RobotService.RobotServiceClient(channel).ResourceNamesAsync(new ResourceNamesRequest());

            var requests = server.Recorder.Requests.ToArray();
            Assert.That(requests.Select(r => r.Path), Is.EqualTo(new[] { "/viam.robot.v1.RobotService/ResourceNames" }));
            Assert.That(requests.Select(r => r.Authorization), Has.All.EqualTo("Bearer my-token"));
        }

        [Test]
        public async Task ApiKeysAuthenticateAsTheOverriddenEntity()
        {
            await using var server = await DialTestServer.StartAsync();
            var options = Options(server).WithApiCredentials("key", ApiKeyId).WithAuthEntity("other-entity");

            await using (await MachineClient.CreateFromDialOptions(options))
            {
            }

            Assert.That(server.Recorder.AuthenticatedEntities, Is.EqualTo(new[] { "other-entity" }));
            Assert.That(server.Recorder.Requests.Where(r => r.Path != AuthenticatePath).Select(r => r.Authorization),
                Has.All.EqualTo($"Bearer {FakeAuthService.IssuedToken}"));
        }

        [Test]
        public async Task CredentialsWithoutAnEntityAuthenticateAsTheMachineAddress()
        {
            await using var server = await DialTestServer.StartAsync();
            var options = Options(server).WithCredentials(new Credentials("robot-secret", "secret", ""));

            await using (await MachineClient.CreateFromDialOptions(options))
            {
            }

            Assert.That(server.Recorder.AuthenticatedEntities, Is.EqualTo(new[] { "127.0.0.1" }));
        }

        [Test]
        public void ViamClientRequiresCredentials()
        {
            Assert.ThrowsAsync<ArgumentException>(async () =>
                await ViamClient.CreateFromDialOptions(DialOptions.FromCloud()));
            Assert.ThrowsAsync<ArgumentException>(async () =>
                await ViamClient.CreateFromDialOptions(DialOptions.FromCloud()
                    .WithCredentials(new Credentials("robot-secret", "secret", "entity"))));
        }

        [Test]
        public void AccessTokensAreRedacted()
        {
            var credentials = new AccessTokenCredentials("my-token");
            Assert.That(credentials.ToString(), Does.Not.Contain("my-token"));
            Assert.That(credentials.IsAccessToken, Is.True);
            Assert.That(new Credentials(Credentials.AccessTokenType, "t", "").IsAccessToken, Is.True);
            Assert.That(new ApiCredentials("key", ApiKeyId).IsAccessToken, Is.False);
        }
    }
}
