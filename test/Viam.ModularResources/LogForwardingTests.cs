using System.Net;
using Grpc.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Viam.Common.V1;
using Viam.Core.Clients;
using Viam.ModularResources.Logging;
using Viam.Robot.V1;

namespace Viam.ModularResources.Test
{
    public class LogForwardingTests
    {
        private sealed class LogSink
        {
            public int Calls;
            public int Entries;
            public System.Collections.Concurrent.ConcurrentQueue<string> Messages { get; } = new();
        }

        private sealed class LogCountingRobotService(LogSink sink) : RobotService.RobotServiceBase
        {
            public override Task<LogResponse> Log(LogRequest request, ServerCallContext context)
            {
                Interlocked.Increment(ref sink.Calls);
                Interlocked.Add(ref sink.Entries, request.Logs.Count);
                foreach (var log in request.Logs)
                    sink.Messages.Enqueue($"{log.LoggerName}: {log.Message}");
                return Task.FromResult(new LogResponse());
            }
        }

        private sealed class TestMachineClient(ILoggerFactory loggerFactory, Viam.Core.ViamChannel channel)
            : MachineClientBase(loggerFactory, channel);

        private static LogEntry Entry(int i) => new() { Message = $"entry {i}", Level = "INFO" };

        [Test]
        public void FillBatchTakesUpToTheBatchSize()
        {
            var provider = new ViamLoggerProvider(new ViamLoggerProviderOptions());
            for (var i = 0; i < 250; i++)
                Assert.That(provider.Writer.TryWrite(Entry(i)), Is.True);

            var sizes = new List<int>();
            var buffer = new List<LogEntry>();
            while (provider.Reader.Count > 0)
            {
                ViamLoggerSinkWorker.FillBatch(provider, buffer, 100);
                sizes.Add(buffer.Count);
                buffer.Clear();
            }

            Assert.That(sizes, Is.EqualTo(new[] { 100, 100, 50 }));
        }

        [Test]
        public void SuppressedLogsAreNotForwarded()
        {
            var provider = new ViamLoggerProvider(new ViamLoggerProviderOptions());
            var logger = provider.CreateLogger("test");

            ViamLoggerProvider.SuppressForwarding.Value = true;
            try
            {
                logger.LogInformation("hidden");
            }
            finally
            {
                ViamLoggerProvider.SuppressForwarding.Value = false;
            }

            logger.LogInformation("visible");
            Assert.That(provider.Reader.Count, Is.EqualTo(1));
        }

        [Test]
        public async Task ForwardingDoesNotFeedBackIntoItself()
        {
            var sink = new LogSink();
            var builder = WebApplication.CreateSlimBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(o => o.Listen(IPAddress.Loopback, 0, l => l.Protocols = HttpProtocols.Http2));
            builder.Services.AddGrpc();
            builder.Services.AddSingleton(sink);
            await using var app = builder.Build();
            app.MapGrpcService<LogCountingRobotService>();
            await app.StartAsync();
            var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();

            // Everything, including the machine client's and gRPC client's own Trace/Debug logs, goes to the provider.
            var options = new ViamLoggerProviderOptions { MaxBatchSize = 100 };
            var provider = new ViamLoggerProvider(options);
            using var loggerFactory = LoggerFactory.Create(b => b.SetMinimumLevel(LogLevel.Trace).AddProvider(provider));
            var grpcChannel = Grpc.Net.Client.GrpcChannel.ForAddress(address,
                new Grpc.Net.Client.GrpcChannelOptions { LoggerFactory = loggerFactory });
            await using var client = new TestMachineClient(loggerFactory,
                new Viam.Core.Grpc.GrpcChannel(grpcChannel, address));
            var accessor = new MachineClientAccessor();
            accessor.TrySet(client);

            using var worker = new ViamLoggerSinkWorker(provider, options, accessor);
            await worker.StartAsync(CancellationToken.None);

            var logger = loggerFactory.CreateLogger("module");
            for (var i = 0; i < 5; i++)
                logger.LogInformation("message {Index}", i);

            await Task.Delay(TimeSpan.FromSeconds(1));
            var entriesAfterOneSecond = sink.Entries;
            await Task.Delay(TimeSpan.FromSeconds(1));
            await worker.StopAsync(CancellationToken.None);

            // The module's messages arrive, the per-call logs produced by sending them do not, and the count stops
            // growing. (One-off connection setup logs from gRPC's background connectivity tasks are forwarded, as they
            // should be.)
            var messages = sink.Messages.ToArray();
            Assert.That(messages.Count(m => m.StartsWith("module: ")), Is.EqualTo(5));
            Assert.That(messages, Has.None.Contains("Starting gRPC call"));
            Assert.That(messages, Has.None.StartsWith(typeof(MachineClientBase).FullName!));
            Assert.That(sink.Entries, Is.EqualTo(entriesAfterOneSecond), "forwarding logs generated more logs to forward");
        }
    }
}
