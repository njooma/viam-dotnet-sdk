using Microsoft.Extensions.Logging;
using ModuleService = Viam.ModularResources.GrpcServices.ModuleService;

namespace Viam.ModularResources.Test
{
    public class ModuleArgumentsTests
    {
        [Test]
        public void ParsesSocketOnly()
        {
            var args = ModuleArguments.Parse(["/tmp/viam/module.sock"]);
            Assert.That(args.Address, Is.EqualTo("/tmp/viam/module.sock"));
            Assert.That(args.LogLevel, Is.EqualTo(LogLevel.Information));
            Assert.That(args.TcpMode, Is.False);
        }

        [TestCase("--log-level=debug", LogLevel.Debug)]
        [TestCase("--log-level=info", LogLevel.Information)]
        [TestCase("--log-level=warn", LogLevel.Warning)]
        [TestCase("--log-level=error", LogLevel.Error)]
        public void ParsesLogLevel(string flag, LogLevel expected)
        {
            var args = ModuleArguments.Parse(["/tmp/module.sock", flag]);
            Assert.That(args.LogLevel, Is.EqualTo(expected));
        }

        [Test]
        public void ParsesTcpModeAndSeparatedLogLevel()
        {
            var args = ModuleArguments.Parse(["127.0.0.1:12345", "--log-level", "debug", "--tcp-mode"]);
            Assert.That(args.Address, Is.EqualTo("127.0.0.1:12345"));
            Assert.That(args.LogLevel, Is.EqualTo(LogLevel.Debug));
            Assert.That(args.TcpMode, Is.True);
        }

        [Test]
        public void IgnoresUnknownFlags()
        {
            var args = ModuleArguments.Parse(["/tmp/module.sock", "--some-future-flag"]);
            Assert.That(args.Address, Is.EqualTo("/tmp/module.sock"));
        }

        [Test]
        public void RejectsMissingAddress()
        {
            Assert.Throws<ArgumentException>(() => ModuleArguments.Parse(["--tcp-mode"]));
            Assert.Throws<ArgumentException>(() => ModuleArguments.Parse([]));
        }

        [Test]
        public void RejectsMultipleAddresses()
        {
            Assert.Throws<ArgumentException>(() => ModuleArguments.Parse(["/a.sock", "/b.sock"]));
        }

        [TestCase("127.0.0.1:8080", "127.0.0.1", 8080)]
        [TestCase("localhost:9000", "localhost", 9000)]
        [TestCase("[::1]:9000", "::1", 9000)]
        [TestCase("tcp://0.0.0.0:1234/", "0.0.0.0", 1234)]
        public void ParsesTcpAddress(string address, string host, int port)
        {
            Assert.That(ModuleArguments.ParseTcpAddress(address), Is.EqualTo((host, port)));
        }

        [TestCase("localhost")]
        [TestCase("[::1]")]
        [TestCase("host:notaport")]
        public void RejectsBadTcpAddress(string address)
        {
            Assert.Throws<ArgumentException>(() => ModuleArguments.ParseTcpAddress(address));
        }

        [Test]
        public void ParentAddressSocketPathBecomesFileUri()
        {
            var uri = ModuleService.ParseParentAddress("/tmp/parent.sock", tcpMode: false);
            Assert.That(uri.IsFile, Is.True);
            Assert.That(uri.LocalPath, Is.EqualTo("/tmp/parent.sock"));
        }

        [Test]
        public void ParentAddressInTcpModeBecomesHttpUri()
        {
            var uri = ModuleService.ParseParentAddress("127.0.0.1:8080", tcpMode: true);
            Assert.That(uri.Scheme, Is.EqualTo("http"));
            Assert.That(uri.Host, Is.EqualTo("127.0.0.1"));
            Assert.That(uri.Port, Is.EqualTo(8080));
        }
    }
}
