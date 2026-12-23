using System.Net.Sockets;
using Microsoft.Extensions.Logging.Abstractions;
using Viam.Client.Clients;
using Viam.Client.Dialing;
using Viam.Client.WebRTC;
using Viam.Core.Grpc;

namespace Viam.Core.Test.Dialing
{
    public class DowngradeTests
    {
        private const string ApiKeyId = "8f7ad4b7-0d5c-4a1b-9a47-3b3a9c1c3a10";

        private sealed class CapturingRustUtils : IRustUtils
        {
            public bool? AllowInsecure { get; private set; }
            public string? Entity { get; private set; }
            public int InitCount { get; private set; }

            public IntPtr InitRustRuntime()
            {
                InitCount++;
                return new IntPtr(42);
            }

            public int FreeRustRuntime(IntPtr runtime) => 0;

            public string Dial(string uri, string? entity, string? type, string? payload, bool allowInsecure,
                float timeout, IntPtr runtime, NativeDialOptions options)
            {
                AllowInsecure = allowInsecure;
                Entity = entity;
                return Path.Combine(Path.GetTempPath(), "viam-test-proxy.sock");
            }
        }

        private static WebRtcDialer WebRtcDialer(IRustUtils rustUtils) =>
            new(NullLogger<WebRtcDialer>.Instance, NullLoggerFactory.Instance, rustUtils);

        // The same rule as the Python SDK: insecure, or downgrading with credentials allowed, or downgrading allowed
        // and there are no credentials.
        [TestCase(false, false, false, false, false)]
        [TestCase(false, false, false, true, false)]
        [TestCase(true, false, false, false, true)]
        [TestCase(true, false, false, true, true)]
        [TestCase(false, true, false, false, true)]
        [TestCase(false, true, false, true, false)]
        [TestCase(false, false, true, false, true)]
        [TestCase(false, false, true, true, true)]
        [TestCase(false, true, true, true, true)]
        public async Task WebRtcAllowsInsecureConnectionsLikePython(bool insecure, bool allowDowngrade,
            bool allowWithCredsDowngrade, bool withCredentials, bool expected)
        {
            var options = DialOptions.FromAddress("my-bot.abc.viam.cloud")
                .SetInsecure(insecure)
                .SetAllowInsecureDowngrade(allowDowngrade)
                .SetAllowInsecureWithCredsDowngrade(allowWithCredsDowngrade);
            if (withCredentials)
                options.WithApiCredentials("key", ApiKeyId);

            var rust = new CapturingRustUtils();
            using var channel = await WebRtcDialer(rust).DialDirectAsync(options.ToWebRtcDialOptions());

            Assert.That(rust.AllowInsecure, Is.EqualTo(expected));
        }

        [Test]
        public async Task WebRtcPassesTheAuthEntityOverride()
        {
            var options = DialOptions.FromAddress("my-bot.abc.viam.cloud")
                .WithCredentials(new Credentials("robot-secret", "secret", ""));
            var rust = new CapturingRustUtils();
            using (await WebRtcDialer(rust).DialDirectAsync(options.ToWebRtcDialOptions()))
            {
                // With no entity the native dialer picks one from the address.
                Assert.That(rust.Entity, Is.Null);
            }

            options.WithAuthEntity("my-bot.local");
            using (await WebRtcDialer(rust).DialDirectAsync(options.ToWebRtcDialOptions()))
            {
                Assert.That(rust.Entity, Is.EqualTo("my-bot.local"));
            }
        }

        [Test]
        public void WebRtcRejectsAccessTokens()
        {
            var options = DialOptions.FromAddress("my-bot.abc.viam.cloud").WithAccessToken("token");
            var rust = new CapturingRustUtils();

            var ex = Assert.ThrowsAsync<NotSupportedException>(async () =>
                await WebRtcDialer(rust).DialDirectAsync(options.ToWebRtcDialOptions()));
            Assert.That(ex!.Message, Does.Contain("SetDisableWebRtc"));
            Assert.That(rust.InitCount, Is.Zero);
        }

        [Test]
        public void MachineClientDoesNotRetryAnUnsupportedWebRtcAccessToken()
        {
            // Not dialed: the access token is rejected before anything is attempted, and isn't retried.
            var options = DialOptions.FromAddress("my-bot.abc.viam.cloud").WithAccessToken("token")
                .WithInitialConnectionAttempts(0);
            Assert.ThrowsAsync<NotSupportedException>(async () => await MachineClient.CreateFromDialOptions(options));
        }

        [Test]
        public async Task ProbeDetectsATlsServer()
        {
            using var certificate = DialTestServer.CreateSelfSignedCertificate();
            await using var server = await DialTestServer.StartAsync(certificate: certificate);

            Assert.That(await GrpcDialer.SpeaksTlsAsync("127.0.0.1", server.Port, TimeSpan.FromSeconds(5), default),
                Is.True);
        }

        [Test]
        public async Task ProbeDetectsAPlaintextServer()
        {
            await using var server = await DialTestServer.StartAsync();

            Assert.That(await GrpcDialer.SpeaksTlsAsync("127.0.0.1", server.Port, TimeSpan.FromSeconds(5), default),
                Is.False);
        }

        [Test]
        public void ProbeThrowsWhenNothingIsListening()
        {
            Assert.ThrowsAsync(Is.InstanceOf<SocketException>(), async () =>
                await GrpcDialer.SpeaksTlsAsync("127.0.0.1", DialTestServer.FreePort(), TimeSpan.FromSeconds(5),
                    default));
        }

        public enum Creds
        {
            None,
            AccessToken,
            ApiKey
        }

        // Dialing a plaintext server without asking for an insecure connection. As in the Python SDK, the downgrade
        // is allowed by AllowInsecureDowngrade without credentials and by AllowInsecureWithCredsDowngrade with them.
        [TestCase(false, false, Creds.None, false)]
        [TestCase(true, false, Creds.None, true)]
        [TestCase(false, true, Creds.None, false)]
        [TestCase(false, false, Creds.AccessToken, false)]
        [TestCase(true, false, Creds.AccessToken, false)]
        [TestCase(false, true, Creds.AccessToken, true)]
        [TestCase(true, false, Creds.ApiKey, false)]
        [TestCase(false, true, Creds.ApiKey, true)]
        public async Task GrpcDowngradesOnlyWhenAllowed(bool allowDowngrade, bool allowWithCredsDowngrade,
            Creds credentials, bool expectConnected)
        {
            await using var server = await DialTestServer.StartAsync();
            var options = DialOptions.FromAddress($"127.0.0.1:{server.Port}")
                .SetDisableWebRtc()
                .SetDisableSessions()
                .WithInitialConnectionAttempts(1)
                .SetAllowInsecureDowngrade(allowDowngrade)
                .SetAllowInsecureWithCredsDowngrade(allowWithCredsDowngrade);
            if (credentials == Creds.AccessToken)
                options.WithAccessToken("my-token");
            else if (credentials == Creds.ApiKey)
                options.WithApiCredentials("key", ApiKeyId);

            if (expectConnected)
            {
                await using var client = await MachineClient.CreateFromDialOptions(options);
                Assert.That(server.Recorder.ResourceNamesCalls, Is.EqualTo(1));
                if (credentials != Creds.None)
                {
                    Assert.That(server.Recorder.Requests.Where(r => r.Path.EndsWith("/ResourceNames"))
                        .Select(r => r.Authorization), Has.All.StartWith("Bearer "));
                }
            }
            else
            {
                var ex = Assert.ThrowsAsync<InsecureConnectionException>(async () =>
                    await MachineClient.CreateFromDialOptions(options));
                Assert.That(ex!.Authenticated, Is.EqualTo(credentials != Creds.None));
                Assert.That(server.Recorder.Requests, Is.Empty);
            }
        }

        [Test]
        public async Task GrpcDoesNotProbeWhenInsecureIsRequested()
        {
            await using var server = await DialTestServer.StartAsync();
            var options = DialOptions.FromAddress($"http://127.0.0.1:{server.Port}")
                .SetDisableWebRtc()
                .SetDisableSessions()
                .WithAccessToken("my-token");

            await using var client = await MachineClient.CreateFromDialOptions(options);
            Assert.That(server.Recorder.ResourceNamesCalls, Is.EqualTo(1));
        }
    }
}
