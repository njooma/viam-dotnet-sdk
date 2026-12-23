using System.Net.Sockets;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Viam.Api.Resources;
using Viam.App.V1;
using Viam.Common.V1;
using Viam.Component.Camera.V1;
using Viam.Core.Resources;
using Viam.Core.Resources.Components;
using Viam.Core.Resources.Services.VisionService;
using Viam.Module.V1;
using Viam.Service.Vision.V1;
using CoreMimeType = Viam.Core.Resources.MimeType;
using Model = Viam.Api.Resources.Model;

namespace Viam.ModularResources.Test
{
    /// <summary>
    /// Runs a real module host on a Unix socket and calls it over gRPC, as viam-server would.
    /// </summary>
    public class VisionModuleTests
    {
        private string _socket = null!;
        private Module _module = null!;
        private Viam.Core.Grpc.GrpcChannel _channel = null!;

        [OneTimeSetUp]
        public async Task StartModule()
        {
            _socket = Path.Combine(Path.GetTempPath(), $"vm{Guid.NewGuid():N}"[..10] + ".sock");
            _module = new ModuleBuilder(new ModuleArguments(_socket, LogLevel.Warning, TcpMode: false))
                .RegisterResource<IVisionService, FakeVision>()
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
                Config = new ComponentConfig { Api = "rdk:service:vision", Model = "test:vision:fake", Name = "v1", Attributes = new Struct() }
            });
            await moduleClient.AddResourceAsync(new AddResourceRequest
            {
                Config = new ComponentConfig { Api = "rdk:service:vision", Model = "test:vision:fake", Name = FakeVision.Unimplemented, Attributes = new Struct() }
            });
        }

        [OneTimeTearDown]
        public async Task StopModule()
        {
            _channel.Dispose();
            await _module.Stop();
            File.Delete(_socket);
        }

        private VisionServiceClient Client(string name) =>
            new(new ViamResourceName(VisionServiceClient.SubType, name), _channel, NullLogger<VisionServiceClient>.Instance);

        [Test]
        public async Task ReadyAdvertisesTheVisionModel()
        {
            var moduleClient = new Viam.Module.V1.ModuleService.ModuleServiceClient(_channel);
            var ready = await moduleClient.ReadyAsync(new ReadyRequest { ParentAddress = "/tmp/unused-parent.sock" });
            var handler = ready.Handlermap.Handlers.Single();
            Assert.That(handler.Subtype.ProtoService, Is.EqualTo("viam.service.vision.v1.VisionService"));
            Assert.That(handler.Models, Is.EqualTo(new[] { "test:vision:fake" }));
        }

        [Test]
        public async Task ServesGetStatus()
        {
            var status = await Client("v1").GetStatus();
            Assert.That(status.Fields["ready"].BoolValue, Is.True);
        }

        [Test]
        public async Task ServesVisionCalls()
        {
            var detections = await Client("v1").GetDetectionsFromCamera("cam");
            Assert.That(detections.Single().ClassName, Is.EqualTo("cam"));

            var classifications = await Client("v1").GetClassifications(
                new ViamImage(new byte[] { 1, 2, 3 }, CoreMimeType.Jpeg, 4, 5), 4, 5, CoreMimeType.Jpeg, 2);
            Assert.That(classifications.Single().ClassName, Is.EqualTo("3 bytes 4x5 Jpeg n=2"));

            var result = await Client("v1").DoCommand(new Struct { Fields = { ["ping"] = Value.ForBool(true) } });
            Assert.That(result!.Fields["pong"].BoolValue, Is.True);
        }

        [Test]
        public async Task ServesDetectionsAndClassifications()
        {
            var detections = await Client("v1").GetDetections(
                new ViamImage(new byte[] { 1, 2 }, CoreMimeType.Png, 6, 7), 6, 7, CoreMimeType.Png);
            Assert.That(detections.Single().ClassName, Is.EqualTo("2 bytes 6x7 Png"));

            var classifications = await Client("v1").GetClassificationsFromCamera("cam", 3);
            Assert.That(classifications.Single().ClassName, Is.EqualTo("cam n=3"));
        }

        [Test]
        public async Task ServesGetDetections3D()
        {
            var detections = await Client("v1").GetDetections3D("depth",
                new Struct { Fields = { ["threshold"] = Value.ForNumber(0.5) } });
            var detection = detections.Single();
            Assert.That(detection.Classifications.Single().ClassName, Is.EqualTo("depth"));
            Assert.That(detection.Classifications.Single().Confidence, Is.EqualTo(0.5));
            Assert.That(detection.Transforms.Single().ReferenceFrame, Is.EqualTo("box"));
        }

        [Test]
        public async Task ServesGetObjectPointClouds()
        {
            var objects = await Client("v1").GetObjectPointClouds("depth", CoreMimeType.Pcd);
            Assert.That(objects.Single().PointCloud.ToByteArray(), Is.EqualTo(new byte[] { 9, 8, 7 }));
        }

        [Test]
        public async Task ServesGetProperties()
        {
            var properties = await Client("v1").GetProperties();
            Assert.That(properties.ClassificationsSupported, Is.True);
            Assert.That(properties.DetectionsSupported, Is.False);
            Assert.That(properties.ObjectPointCloudsSupported, Is.True);
            Assert.That(properties.DefaultCamera, Is.EqualTo("default-cam"));
            Assert.That(properties.Detections3DSupported, Is.True);
        }

        [Test]
        public async Task ServesCaptureAllFromCamera()
        {
            var result = await Client("v1").CaptureAllFromCamera("cam", returnImage: true,
                returnClassifications: true, returnDetections: true, returnObjectPointClouds: true,
                returnDetections3D: true);
            Assert.That(result.Image.SourceName, Is.EqualTo("cam"));
            Assert.That(result.Classifications.Single().ClassName, Is.EqualTo("classification"));
            Assert.That(result.Detections.Single().ClassName, Is.EqualTo("detection"));
            Assert.That(result.Objects, Has.Length.EqualTo(1));
            Assert.That(result.Detections3D.Single().Classifications.Single().ClassName, Is.EqualTo("detection3d"));
            Assert.That(result.Extra!.Fields["model"].StringValue, Is.EqualTo("fake"));

            var nothing = await Client("v1").CaptureAllFromCamera("cam", false, false, false, false);
            Assert.That(nothing.Image, Is.Null);
            Assert.That(nothing.Detections3D, Is.Empty);
        }

        [Test]
        public void HandlerExceptionsBecomeMeaningfulStatuses()
        {
            var ex = Assert.ThrowsAsync<RpcException>(async () => await Client(FakeVision.Unimplemented).GetProperties());
            Assert.That(ex!.StatusCode, Is.EqualTo(StatusCode.Unimplemented));
            Assert.That(ex.Status.Detail, Is.EqualTo("properties are not implemented"));
        }

        [Test]
        public void UnknownResourceIsNotFound()
        {
            var ex = Assert.ThrowsAsync<RpcException>(async () => await Client("missing").GetDetectionsFromCamera("cam"));
            Assert.That(ex!.StatusCode, Is.EqualTo(StatusCode.NotFound));
        }
    }

    internal sealed class FakeVision(ViamResourceName resourceName) : IVisionService, IModularResourceService, IAsyncReconfigurable
    {
        /// <summary>The name of a resource whose <see cref="GetProperties"/> is not implemented.</summary>
        public const string Unimplemented = "unimplemented";

        public static Model Model { get; } = new("test", "vision", "fake");
        public static SubType SubType { get; } = VisionServiceClient.SubType;
        public ViamResourceName ResourceName { get; } = resourceName;

        public ValueTask Reconfigure(ComponentConfig config, Dependencies dependencies) => ValueTask.CompletedTask;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        public ValueTask<Struct> GetStatus(TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(new Struct { Fields = { ["ready"] = Value.ForBool(true) } });

        public ValueTask<Struct?> DoCommand(Struct command, TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<Struct?>(new Struct { Fields = { ["pong"] = Value.ForBool(command.Fields["ping"].BoolValue) } });

        public Task<(Image Image, Classification[] Classifications, Detection[] Detections, PointCloudObject[] Objects,
            Detection3D[] Detections3D, Struct? Extra)> CaptureAllFromCamera(
            string cameraName, bool returnImage, bool returnClassifications, bool returnDetections, bool returnObjectPointClouds,
            bool returnDetections3D = false, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<(Image, Classification[], Detection[], PointCloudObject[], Detection3D[], Struct?)>((
                returnImage ? new Image { SourceName = cameraName } : null!,
                returnClassifications ? [new Classification { ClassName = "classification" }] : [],
                returnDetections ? [new Detection { ClassName = "detection" }] : [],
                returnObjectPointClouds ? [new PointCloudObject()] : [],
                returnDetections3D ? [MakeDetection3D("detection3d", 1)] : [],
                new Struct { Fields = { ["model"] = Value.ForString("fake") } }));

        private static Detection3D MakeDetection3D(string className, double confidence) => new()
        {
            Classifications = { new Classification { ClassName = className, Confidence = confidence } },
            Transforms = { new Transform { ReferenceFrame = "box" } }
        };

        public Task<Classification[]> GetClassificationsFromCamera(string cameraName, int count, Struct? extra = null,
            TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(new[] { new Classification { ClassName = $"{cameraName} n={count}" } });

        public Task<Detection[]> GetDetectionsFromCamera(string cameraName, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new[] { new Detection { ClassName = cameraName } });

        public Task<Classification[]> GetClassifications(ViamImage image, int width, int height, CoreMimeType mimeType, int count,
            Struct? extra = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(new[] { new Classification { ClassName = $"{image.bytes.Length} bytes {width}x{height} {mimeType} n={count}" } });

        public Task<Detection[]> GetDetections(ViamImage image, int width, int height, CoreMimeType mimeType, Struct? extra = null,
            TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(new[] { new Detection { ClassName = $"{image.bytes.Length} bytes {width}x{height} {mimeType}" } });

        public Task<Detection3D[]> GetDetections3D(string cameraName, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new[] { MakeDetection3D(cameraName, extra?.Fields["threshold"].NumberValue ?? 0) });

        public Task<PointCloudObject[]> GetObjectPointClouds(string cameraName, CoreMimeType mimeType, Struct? extra = null,
            TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(new[] { new PointCloudObject { PointCloud = ByteString.CopyFrom(9, 8, 7) } });

        public Task<(bool ClassificationsSupported, bool DetectionsSupported, bool ObjectPointCloudsSupported,
            string? DefaultCamera, bool Detections3DSupported)> GetProperties(
            Struct? extra = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            ResourceName.Name == Unimplemented
                ? throw new NotImplementedException("properties are not implemented")
                : Task.FromResult<(bool, bool, bool, string?, bool)>((true, false, true, "default-cam", true));
    }
}
