using Viam.Client.Dialing;

namespace Viam.Core.Test.Dialing
{
    public class DialOptionsTests
    {
        [TestCase("localhost:8080", "localhost", 8080, false, "https://localhost:8080/")]
        [TestCase("http://localhost:8080", "localhost", 8080, true, "http://localhost:8080/")]
        [TestCase("http://localhost:9090", "localhost", 9090, true, "http://localhost:9090/")]
        [TestCase("192.168.1.5:8080", "192.168.1.5", 8080, false, "https://192.168.1.5:8080/")]
        [TestCase("my-bot.abc.viam.cloud", "my-bot.abc.viam.cloud", 443, false, "https://my-bot.abc.viam.cloud/")]
        [TestCase("my-bot.abc.viam.cloud:443", "my-bot.abc.viam.cloud", 443, false, "https://my-bot.abc.viam.cloud/")]
        [TestCase("https://my-bot.abc.viam.cloud/", "my-bot.abc.viam.cloud", 443, false, "https://my-bot.abc.viam.cloud/")]
        [TestCase("http://localhost", "localhost", 80, true, "http://localhost/")]
        [TestCase("[::1]:8080", "::1", 8080, false, "https://[::1]:8080/")]
        public void ParsesAddress(string address, string host, int port, bool insecure, string grpcUri)
        {
            var options = DialOptions.FromAddress(address);
            Assert.Multiple(() =>
            {
                Assert.That(options.MachineAddress, Is.EqualTo(host));
                Assert.That(options.Port, Is.EqualTo(port));
                Assert.That(options.Insecure, Is.EqualTo(insecure));
                Assert.That(options.ToGrpcDialOptions().MachineAddress.ToString(), Is.EqualTo(grpcUri));
            });
        }

        [Test]
        public void WithPortOverridesAddressPort()
        {
            var options = DialOptions.FromAddress("localhost:8080").WithPort(9000);
            Assert.That(options.Port, Is.EqualTo(9000));
            Assert.That(options.ToGrpcDialOptions().MachineAddress.Port, Is.EqualTo(9000));
        }

        [Test]
        public void SetInsecureChangesDefaultPortAndScheme()
        {
            var options = DialOptions.FromAddress("localhost").SetInsecure();
            Assert.That(options.Port, Is.EqualTo(80));
            Assert.That(options.ToGrpcDialOptions().MachineAddress.Scheme, Is.EqualTo("http"));
        }

        [Test]
        public void WebRtcReceivesTheAddressAsGiven()
        {
            var options = DialOptions.FromAddress("my-bot.abc.viam.cloud:443");
            Assert.That(options.ToWebRtcDialOptions().MachineAddress, Is.EqualTo("my-bot.abc.viam.cloud:443"));
        }

        [Test]
        public void IceOptionsArePassedToTheWebRtcDialer()
        {
            var options = DialOptions.FromAddress("my-bot.abc.viam.cloud")
                .SetForceP2P()
                .WithTurnUri("turn:turn.viam.com:443");

            var webRtc = options.ToWebRtcDialOptions();
            Assert.Multiple(() =>
            {
                Assert.That(webRtc.ForceRelay, Is.False);
                Assert.That(webRtc.ForceP2P, Is.True);
                Assert.That(webRtc.TurnUri, Is.EqualTo("turn:turn.viam.com:443"));
            });

            options.SetForceP2P(false).SetForceRelay().WithTurnUri(" ");
            webRtc = options.ToWebRtcDialOptions();
            Assert.Multiple(() =>
            {
                Assert.That(webRtc.ForceRelay, Is.True);
                Assert.That(webRtc.ForceP2P, Is.False);
                Assert.That(webRtc.TurnUri, Is.Null);
            });
        }

        [Test]
        public void CloudUsesPort443()
        {
            var options = DialOptions.FromCloud();
            Assert.That(options.ToGrpcDialOptions().MachineAddress.ToString(), Is.EqualTo("https://app.viam.com/"));
        }

        [TestCase("")]
        [TestCase(":8080")]
        [TestCase("localhost:0")]
        [TestCase("localhost:99999")]
        [TestCase("localhost:abc")]
        [TestCase("[::1")]
        public void RejectsInvalidAddresses(string address)
        {
            Assert.Throws<ArgumentException>(() => DialOptions.FromAddress(address));
        }

        private const string ApiKeyId = "8f7ad4b7-0d5c-4a1b-9a47-3b3a9c1c3a10";

        [Test]
        public void DefaultsMatchPython()
        {
            var options = DialOptions.FromAddress("my-bot.abc.viam.cloud");
            Assert.Multiple(() =>
            {
                Assert.That(options.AllowInsecureDowngrade, Is.False);
                Assert.That(options.AllowInsecureWithCredsDowngrade, Is.False);
                Assert.That(options.InitialConnectionAttempts, Is.EqualTo(3));
                Assert.That(options.InitialConnectionAttemptTimeout, Is.EqualTo(options.ConnectTimeout));
                Assert.That(options.AuthEntity, Is.Null);
                Assert.That(options.MachineClientOptions.RefreshInterval, Is.EqualTo(TimeSpan.Zero));
                Assert.That(options.MachineClientOptions.MaxReconnectAttempts, Is.EqualTo(3));
            });
        }

        [Test]
        public void InitialConnectionAttemptTimeoutFollowsTheConnectTimeoutUnlessSet()
        {
            var options = DialOptions.FromAddress("localhost").WithConnectTimeout(TimeSpan.FromSeconds(7));
            Assert.That(options.InitialConnectionAttemptTimeout, Is.EqualTo(TimeSpan.FromSeconds(7)));

            options.WithInitialConnectionAttempts(5, TimeSpan.FromSeconds(2));
            Assert.That(options.InitialConnectionAttempts, Is.EqualTo(5));
            Assert.That(options.InitialConnectionAttemptTimeout, Is.EqualTo(TimeSpan.FromSeconds(2)));

            // As in Python, a zero timeout means "use the connect timeout".
            options.WithInitialConnectionAttempts(5, TimeSpan.Zero);
            Assert.That(options.InitialConnectionAttemptTimeout, Is.EqualTo(TimeSpan.FromSeconds(7)));
        }

        [Test]
        public void RejectsInvalidOptions()
        {
            var options = DialOptions.FromAddress("localhost");
            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentOutOfRangeException>(() =>
                    options.WithInitialConnectionAttempts(3, TimeSpan.FromSeconds(-1)));
                Assert.Throws<ArgumentOutOfRangeException>(() => options.WithRefreshInterval(TimeSpan.FromSeconds(-1)));
                Assert.Throws<ArgumentException>(() => options.WithApiCredentials("key", "not-a-uuid"));
                Assert.Throws<ArgumentException>(() => options.WithApiCredentials("", ApiKeyId));
                Assert.Throws<ArgumentException>(() => options.WithAccessToken(" "));
                Assert.Throws<ArgumentException>(() => options.WithAuthEntity(""));
                Assert.Throws<ArgumentException>(() =>
                    options.WithCredentials(new Viam.Core.Grpc.Credentials("robot-secret", "", "")));
            });
        }

        [Test]
        public void RefreshIntervalIsAMachineClientOption()
        {
            var options = DialOptions.FromAddress("localhost").WithRefreshInterval(TimeSpan.FromSeconds(5));
            Assert.That(options.MachineClientOptions.RefreshInterval, Is.EqualTo(TimeSpan.FromSeconds(5)));
        }

        [Test]
        public void PassesDowngradeOptionsAndTimeoutToTheDialers()
        {
            var options = DialOptions.FromAddress("localhost")
                .SetAllowInsecureDowngrade()
                .SetAllowInsecureWithCredsDowngrade()
                .WithConnectTimeout(TimeSpan.FromSeconds(9));

            var grpc = options.ToGrpcDialOptions();
            var webRtc = options.ToWebRtcDialOptions(TimeSpan.FromSeconds(4));
            Assert.Multiple(() =>
            {
                Assert.That(grpc.AllowInsecureDowngrade, Is.True);
                Assert.That(grpc.AllowInsecureWithCredsDowngrade, Is.True);
                Assert.That(grpc.ConnectTimeout, Is.EqualTo(TimeSpan.FromSeconds(9)));
                Assert.That(webRtc.AllowInsecureDowngrade, Is.True);
                Assert.That(webRtc.AllowInsecureWithCredsDowngrade, Is.True);
                Assert.That(webRtc.Timeout, Is.EqualTo(TimeSpan.FromSeconds(4)));
            });
        }

        [Test]
        public void AuthEntityOverridesTheCredentialsEntity()
        {
            var options = DialOptions.FromAddress("localhost").WithApiCredentials("key", ApiKeyId);
            Assert.That(options.ToGrpcDialOptions().Credentials!.AuthEntity, Is.EqualTo(ApiKeyId));

            options.WithAuthEntity("other");
            Assert.That(options.ToGrpcDialOptions().Credentials!.AuthEntity, Is.EqualTo("other"));
            Assert.That(options.ToWebRtcDialOptions().Credentials!.AuthEntity, Is.EqualTo("other"));
            // The credentials given are left alone.
            Assert.That(options.Credentials!.AuthEntity, Is.EqualTo(ApiKeyId));

            options.WithAccessToken("token");
            Assert.That(options.ToGrpcDialOptions().Credentials, Is.EqualTo(new Viam.Core.Grpc.AccessTokenCredentials("token")));
        }
    }
}
