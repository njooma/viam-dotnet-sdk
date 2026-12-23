using System.Net.Sockets;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Viam.Api.Resources;
using Viam.App.V1;
using Viam.Core.Resources;
using Viam.Core.Resources.Services.MLModelService;
using Viam.Module.V1;
using Viam.Service.Mlmodel.V1;
using Model = Viam.Api.Resources.Model;
using ModelMetadata = Viam.Service.Mlmodel.V1.Metadata;

namespace Viam.ModularResources.Test
{
    /// <summary>
    /// Runs a real module host serving an ML model on a Unix socket and calls it over gRPC, as viam-server would.
    /// </summary>
    public class MLModelModuleTests
    {
        private string _socket = null!;
        private Module _module = null!;
        private Viam.Core.Grpc.GrpcChannel _channel = null!;

        [OneTimeSetUp]
        public async Task StartModule()
        {
            _socket = Path.Combine(Path.GetTempPath(), $"ml{Guid.NewGuid():N}"[..10] + ".sock");
            _module = new ModuleBuilder(new ModuleArguments(_socket, LogLevel.Warning, TcpMode: false))
                .RegisterResource<IMLModelService, FakeMLModel>()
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
                Config = new ComponentConfig { Api = "rdk:service:mlmodel", Model = "test:mlmodel:fake", Name = "m1", Attributes = new Struct() }
            });
        }

        [OneTimeTearDown]
        public async Task StopModule()
        {
            _channel.Dispose();
            await _module.Stop();
            System.IO.File.Delete(_socket);
        }

        private MLModelServiceClient Client(string name) =>
            new(new ViamResourceName(MLModelServiceClient.SubType, name), _channel, NullLogger<MLModelServiceClient>.Instance);

        [Test]
        public async Task ReadyAdvertisesTheMLModelModel()
        {
            var moduleClient = new Viam.Module.V1.ModuleService.ModuleServiceClient(_channel);
            var ready = await moduleClient.ReadyAsync(new ReadyRequest { ParentAddress = "/tmp/unused-parent.sock" });
            var handler = ready.Handlermap.Handlers.Single();
            Assert.That(handler.Subtype.ProtoService, Is.EqualTo("viam.service.mlmodel.v1.MLModelService"));
            Assert.That(handler.Subtype.Subtype.Subtype, Is.EqualTo("mlmodel"));
            Assert.That(handler.Models, Is.EqualTo(new[] { "test:mlmodel:fake" }));
        }

        [Test]
        public async Task ServesGetStatus()
        {
            var status = await Client("m1").GetStatus();
            Assert.That(status.Fields["loaded"].BoolValue, Is.True);
        }

        [Test]
        public async Task ServesInfer()
        {
            var inputs = new Dictionary<string, Tensor>
            {
                ["image"] = Tensor.Create(new byte[] { 1, 2, 3, 4, 5, 6 }, 1, 2, 3, 1),
                ["offsets"] = Tensor.Create(new short[] { -2, 3 }, 2),
            };
            var outputs = await Client("m1").Infer(inputs,
                new Struct { Fields = { ["scale"] = Value.ForNumber(0.5) } });

            Assert.That(outputs.Keys, Is.EquivalentTo(new[] { "image", "offsets", "scores" }));
            Assert.That(outputs["image"].Shape, Is.EqualTo(new[] { 1, 2, 3, 1 }));
            Assert.That(outputs["image"].As<byte>().Data, Is.EqualTo(new byte[] { 1, 2, 3, 4, 5, 6 }));
            Assert.That(outputs["offsets"].As<short>().Data, Is.EqualTo(new short[] { -2, 3 }));
            var scores = outputs["scores"].As<float>();
            Assert.That(scores.Shape, Is.EqualTo(new[] { 1, 2 }));
            Assert.That(scores.Data, Is.EqualTo(new[] { 3f, 0.5f }));
        }

        [Test]
        public async Task ServesMetadata()
        {
            var metadata = await Client("m1").Metadata();
            Assert.That(metadata.Name, Is.EqualTo("fake"));
            Assert.That(metadata.Type, Is.EqualTo("classifier"));
            var input = metadata.InputInfo.Single();
            Assert.That(input.Name, Is.EqualTo("image"));
            Assert.That(input.DataType, Is.EqualTo("uint8"));
            Assert.That(input.Shape, Is.EqualTo(new[] { 1, -1, -1, 3 }));
            Assert.That(metadata.OutputInfo.Single().AssociatedFiles.Single().LabelType,
                Is.EqualTo(LabelType.TensorValue));
        }

        [Test]
        public void InvalidTensorsAreInvalidArguments()
        {
            // A flat tensor whose shape doesn't match its data can't be converted, so the module rejects it.
            var raw = new Viam.Service.Mlmodel.V1.MLModelService.MLModelServiceClient(_channel);
            var ex = Assert.ThrowsAsync<RpcException>(async () => await raw.InferAsync(new InferRequest
            {
                Name = "m1",
                InputTensors = new FlatTensors
                {
                    Tensors = { ["bad"] = new FlatTensor { Shape = { 3 }, FloatTensor = new FlatTensorDataFloat { Data = { 1f } } } }
                }
            }));
            Assert.That(ex!.StatusCode, Is.EqualTo(StatusCode.InvalidArgument));
        }

        [Test]
        public void UnknownResourceIsNotFound()
        {
            var ex = Assert.ThrowsAsync<RpcException>(async () => await Client("missing").Metadata());
            Assert.That(ex!.StatusCode, Is.EqualTo(StatusCode.NotFound));
        }
    }

    internal sealed class FakeMLModel(ViamResourceName resourceName) : IMLModelService, IModularResourceService, IAsyncReconfigurable
    {
        public static Model Model { get; } = new("test", "mlmodel", "fake");
        public static SubType SubType { get; } = MLModelServiceClient.SubType;
        public ViamResourceName ResourceName { get; } = resourceName;

        public ValueTask Reconfigure(ComponentConfig config, Dependencies dependencies) => ValueTask.CompletedTask;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        public ValueTask<Struct> GetStatus(TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(new Struct { Fields = { ["loaded"] = Value.ForBool(true) } });

        /// <summary>Echoes the inputs and adds a "scores" tensor of the input count and the "scale" extra.</summary>
        public Task<IReadOnlyDictionary<string, Tensor>> Infer(IReadOnlyDictionary<string, Tensor> inputTensors,
            Struct? extra = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
        {
            var outputs = new Dictionary<string, Tensor>(inputTensors)
            {
                ["scores"] = Tensor.Create(new[] { (float)inputTensors.Count + 1, (float)extra!.Fields["scale"].NumberValue }, 1, 2)
            };
            return Task.FromResult<IReadOnlyDictionary<string, Tensor>>(outputs);
        }

        public Task<ModelMetadata> Metadata(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new ModelMetadata
            {
                Name = "fake",
                Type = "classifier",
                Description = "a fake model",
                InputInfo = { new TensorInfo { Name = "image", DataType = "uint8", Shape = { 1, -1, -1, 3 } } },
                OutputInfo =
                {
                    new TensorInfo
                    {
                        Name = "scores",
                        DataType = "float32",
                        Shape = { 1, 2 },
                        AssociatedFiles = { new Viam.Service.Mlmodel.V1.File { Name = "labels.txt", LabelType = LabelType.TensorValue } }
                    }
                }
            });
    }
}
