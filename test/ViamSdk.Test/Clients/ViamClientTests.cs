using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Viam.Core.Clients;

namespace Viam.Core.Test.Clients
{
    public class ViamClientTests
    {
        private sealed class TrackingLoggerFactory : ILoggerFactory
        {
            public bool Disposed { get; private set; }
            public ILogger CreateLogger(string categoryName) => NullLogger.Instance;
            public void AddProvider(ILoggerProvider provider) { }
            public void Dispose() => Disposed = true;
        }

        private sealed class TrackingChannel() : ViamChannel("test")
        {
            public int DisposeCount { get; private set; }
            protected override global::Grpc.Core.CallInvoker GetCallInvoker() => throw new NotSupportedException();
            public override void Dispose() => DisposeCount++;
        }

        private sealed class TestViamClient(ILoggerFactory loggerFactory, ViamChannel channel)
            : ViamClientBase(loggerFactory, channel);

        [Test]
        public async Task DisposeClosesChannelButNotTheCallersLoggerFactory()
        {
            using var loggerFactory = new TrackingLoggerFactory();
            var channel = new TrackingChannel();
            var client = new TestViamClient(loggerFactory, channel);

            await client.DisposeAsync();
            await client.DisposeAsync();

            Assert.That(loggerFactory.Disposed, Is.False);
            Assert.That(channel.DisposeCount, Is.EqualTo(1));
        }
    }
}
