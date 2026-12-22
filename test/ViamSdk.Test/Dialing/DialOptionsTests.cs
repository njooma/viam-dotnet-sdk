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
    }
}
