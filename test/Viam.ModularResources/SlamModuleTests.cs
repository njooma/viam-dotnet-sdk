using System.Net.Sockets;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Viam.Api.Resources;
using Viam.App.V1;
using Viam.Common.V1;
using Viam.Core.Resources;
using Viam.Core.Resources.Services.SlamService;
using Viam.Module.V1;
using Viam.Service.Slam.V1;
using GetPropertiesResponse = Viam.Service.Slam.V1.GetPropertiesResponse;
using Model = Viam.Api.Resources.Model;

namespace Viam.ModularResources.Test
{
    /// <summary>
    /// Runs a module serving a fake SLAM service on a Unix socket and calls every RPC through the real client.
    /// </summary>
    public class SlamModuleTests
    {
        private const int ChunkSize = 1 << 20;

        private string _socket = null!;
        private Module _module = null!;
        private Viam.Core.Grpc.GrpcChannel _channel = null!;

        [OneTimeSetUp]
        public async Task StartModule()
        {
            _socket = Path.Combine(Path.GetTempPath(), $"sm{Guid.NewGuid():N}"[..10] + ".sock");
            _module = new ModuleBuilder(new ModuleArguments(_socket, LogLevel.Warning, TcpMode: false))
                .RegisterResource<ISlamService, FakeSlam>()
                .Build();
            await _module.Start();

            var handler = new SocketsHttpHandler
            {
                ConnectCallback = async (_, ct) =>
                {
                    var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                    await socket.ConnectAsync(new UnixDomainSocketEndPoint(_socket), ct);
                    return new NetworkStream(socket, ownsSocket: true);
                }
            };
            var grpcChannel = Grpc.Net.Client.GrpcChannel.ForAddress("http://localhost",
                new Grpc.Net.Client.GrpcChannelOptions { HttpHandler = handler });
            _channel = new Viam.Core.Grpc.GrpcChannel(grpcChannel, "module"); // disposes grpcChannel

            var moduleClient = new Viam.Module.V1.ModuleService.ModuleServiceClient(_channel);
            await moduleClient.AddResourceAsync(new AddResourceRequest
            {
                Config = new ComponentConfig
                {
                    Api = "rdk:service:slam",
                    Model = "test:slam:fake",
                    Name = "slam",
                    Attributes = new Struct()
                }
            });
        }

        [OneTimeTearDown]
        public async Task StopModule()
        {
            _channel.Dispose();
            await _module.Stop();
            File.Delete(_socket);
        }

        private SlamServiceClient Client(string name = "slam") =>
            new(new ViamResourceName(SlamServiceClient.SubType, name), _channel,
                NullLogger<SlamServiceClient>.Instance);

        [Test]
        public async Task ReadyAdvertisesTheSlamModel()
        {
            var moduleClient = new Viam.Module.V1.ModuleService.ModuleServiceClient(_channel);
            var ready = await moduleClient.ReadyAsync(new ReadyRequest { ParentAddress = "/tmp/unused-parent.sock" });
            var handler = ready.Handlermap.Handlers.Single();
            Assert.That(handler.Subtype.ProtoService, Is.EqualTo("viam.service.slam.v1.SLAMService"));
            Assert.That(handler.Models, Is.EqualTo(new[] { "test:slam:fake" }));
        }

        [Test]
        public async Task ServesGetStatusAndDoCommand()
        {
            var status = await Client().GetStatus();
            Assert.That(status.Fields["ready"].BoolValue, Is.True);

            var result = await Client().DoCommand(new Struct { Fields = { ["ping"] = Value.ForBool(true) } });
            Assert.That(result!.Fields["pong"].BoolValue, Is.True);
        }

        [Test]
        public async Task ServesGetPosition()
        {
            var pose = await Client().GetPosition();
            Assert.That(pose, Is.EqualTo(FakeSlam.Pose));
        }

        [Test]
        public async Task ServesGetProperties()
        {
            var properties = await Client().GetProperties();
            Assert.That(properties.MappingMode, Is.EqualTo(MappingMode.LocalizeOnly));
            Assert.That(properties.InternalStateFileType, Is.EqualTo(".pbstream"));
            Assert.That(properties.SensorInfo.Single().Type, Is.EqualTo(SensorType.Camera));
        }

        [Test]
        public async Task ConcatenatesThePointCloudMapChunks()
        {
            var map = await Client().GetPointCloudMap();
            Assert.That(map, Is.EqualTo(FakeSlam.Map(edited: false)));

            var edited = await Client().GetPointCloudMap(returnEditedMap: true);
            Assert.That(edited, Is.EqualTo(FakeSlam.Map(edited: true)));
        }

        [Test]
        public async Task ConcatenatesTheInternalStateChunks()
        {
            var state = await Client().GetInternalState();
            Assert.That(state, Is.EqualTo(FakeSlam.InternalState));
        }

        [Test]
        public async Task StreamsLargePayloadsInChunks()
        {
            var raw = new SLAMService.SLAMServiceClient(_channel);
            using var call = raw.GetPointCloudMap(new GetPointCloudMapRequest { Name = "slam" });
            var sizes = new List<int>();
            while (await call.ResponseStream.MoveNext(CancellationToken.None))
                sizes.Add(call.ResponseStream.Current.PointCloudPcdChunk.Length);

            var length = FakeSlam.Map(edited: false).Length;
            Assert.That(sizes, Has.Count.EqualTo((length + ChunkSize - 1) / ChunkSize));
            Assert.That(sizes, Has.All.LessThanOrEqualTo(ChunkSize));
            Assert.That(sizes.Sum(), Is.EqualTo(length));
        }

        [Test]
        public void UnknownResourceIsNotFound()
        {
            var ex = Assert.ThrowsAsync<RpcException>(async () => await Client("missing").GetPointCloudMap());
            Assert.That(ex!.StatusCode, Is.EqualTo(StatusCode.NotFound));
        }
    }

    internal sealed class FakeSlam(ViamResourceName resourceName)
        : ISlamService, IModularResourceService, IAsyncReconfigurable
    {
        internal static readonly Pose Pose = new() { X = 1, Y = 2, Z = 3, OZ = 1, Theta = 90 };

        // Small enough to arrive in one chunk.
        internal static readonly byte[] InternalState = [1, 2, 3, 4];

        // 2.5 MiB: three chunks of at most 1 MiB, the last one partial.
        internal static byte[] Map(bool edited) =>
            Enumerable.Range(0, (5 << 20) / 2).Select(i => (byte)(edited ? 255 - i % 251 : i % 251)).ToArray();

        public static Model Model { get; } = new("test", "slam", "fake");
        public static SubType SubType { get; } = SlamServiceClient.SubType;
        public ViamResourceName ResourceName { get; } = resourceName;

        public ValueTask Reconfigure(ComponentConfig config, Dependencies dependencies) => ValueTask.CompletedTask;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        public ValueTask<Struct> GetStatus(TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(new Struct { Fields = { ["ready"] = Value.ForBool(true) } });

        public ValueTask<Struct?> DoCommand(Struct command, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<Struct?>(new Struct
            {
                Fields = { ["pong"] = Value.ForBool(command.Fields["ping"].BoolValue) }
            });

        public Task<Pose> GetPosition(TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(Pose);

        public Task<byte[]> GetPointCloudMap(bool returnEditedMap = false, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => Task.FromResult(Map(returnEditedMap));

        public Task<byte[]> GetInternalState(TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(InternalState);

        public Task<GetPropertiesResponse> GetProperties(TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new GetPropertiesResponse
            {
                MappingMode = MappingMode.LocalizeOnly,
                InternalStateFileType = ".pbstream",
                SensorInfo = { new SensorInfo { Name = "lidar", Type = SensorType.Camera } }
            });
    }
}
