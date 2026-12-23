using System.Net.Sockets;
using Google.Protobuf.WellKnownTypes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Viam.Api.Resources;
using Viam.App.V1;
using Viam.Core;
using Viam.Core.Resources;
using Viam.Core.Resources.Components;
using Viam.Core.Resources.Components.Arm;
using Viam.Core.Resources.Components.AudioIn;
using Viam.Core.Resources.Components.AudioOut;
using Viam.Core.Resources.Components.Board;
using Viam.Core.Resources.Components.Button;
using Viam.Core.Resources.Components.Gantry;
using Viam.Core.Resources.Components.Gripper;
using Viam.Core.Resources.Components.InputController;
using Viam.Core.Resources.Components.Motor;
using Viam.Core.Resources.Components.PoseTracker;
using Viam.Core.Resources.Components.Sensor;
using Viam.Core.Resources.Components.Switch;
using Viam.Module.V1;

namespace Viam.ModularResources.Test.Components
{
    /// <summary>
    /// Runs one module host on a Unix socket, serving a fake of every component the tests in this namespace cover,
    /// and connects to it as viam-server would. Every fake is added as a resource named <see cref="ResourceName"/>.
    /// </summary>
    [SetUpFixture]
    public class ComponentModuleFixture
    {
        internal const string ResourceName = "c1";

        private static string Socket { get; set; } = null!;
        private static Module Module { get; set; } = null!;
        internal static Viam.Core.Grpc.GrpcChannel Channel { get; private set; } = null!;

        [OneTimeSetUp]
        public async Task StartModule()
        {
            Socket = Path.Combine(Path.GetTempPath(), $"cm{Guid.NewGuid():N}"[..10] + ".sock");
            Module = new ModuleBuilder(new ModuleArguments(Socket, LogLevel.Warning, TcpMode: false))
                .RegisterComponent<IArm, FakeArm>()
                .RegisterComponent<IAudioIn, FakeAudioIn>()
                .RegisterComponent<IAudioOut, FakeAudioOut>()
                .RegisterComponent<IBoard, FakeBoard>()
                .RegisterComponent<IButton, FakeButton>()
                .RegisterComponent<IGantry, FakeGantry>()
                .RegisterComponent<IGripper, FakeGripper>()
                .RegisterComponent<IInputController, FakeInputController>()
                .RegisterComponent<IMotor, FakeMotor>()
                .RegisterComponent<IPoseTracker, FakePoseTracker>()
                .RegisterComponent<ISensor, FakeSensor>()
                .RegisterComponent<ISwitch, FakeSwitch>()
                .Build();
            await Module.Start();

            var handler = new SocketsHttpHandler
            {
                ConnectCallback = async (_, ct) =>
                {
                    var socket = new System.Net.Sockets.Socket(AddressFamily.Unix, SocketType.Stream,
                        ProtocolType.Unspecified);
                    await socket.ConnectAsync(new UnixDomainSocketEndPoint(Socket), ct);
                    return new NetworkStream(socket, ownsSocket: true);
                }
            };
            var grpcChannel = Grpc.Net.Client.GrpcChannel.ForAddress("http://localhost",
                new Grpc.Net.Client.GrpcChannelOptions { HttpHandler = handler });
            Channel = new Viam.Core.Grpc.GrpcChannel(grpcChannel, "module"); // disposes grpcChannel

            var moduleClient = new ModuleService.ModuleServiceClient(Channel);
            foreach (var subType in new[]
                     {
                         FakeArm.SubType, FakeAudioIn.SubType, FakeAudioOut.SubType, FakeBoard.SubType,
                         FakeButton.SubType, FakeGantry.SubType, FakeGripper.SubType, FakeInputController.SubType,
                         FakeMotor.SubType, FakePoseTracker.SubType, FakeSensor.SubType, FakeSwitch.SubType
                     })
            {
                await moduleClient.AddResourceAsync(new AddResourceRequest
                {
                    Config = new ComponentConfig
                    {
                        Api = subType.ToString(),
                        Model = $"test:{subType.ResourceSubType}:fake",
                        Name = ResourceName,
                        Attributes = new Struct()
                    }
                });
            }
        }

        [OneTimeTearDown]
        public async Task StopModule()
        {
            Channel.Dispose();
            await Module.Stop();
            File.Delete(Socket);
        }

        /// <summary>
        /// Create a client for the fake of a component API.
        /// </summary>
        internal static T Client<T>(SubType subType, Func<ViamResourceName, ViamChannel, ILogger<T>, T> create)
            where T : class => create(new ViamResourceName(subType, ResourceName), Channel, NullLogger<T>.Instance);

        /// <summary>
        /// Check the DoCommand and GetStatus round trips, which every fake answers the same way.
        /// </summary>
        internal static async Task AssertDoCommandAndGetStatus(IComponentBase client, string fakeName)
        {
            var result = await client.DoCommand(new Struct { Fields = { ["ping"] = Value.ForNumber(1) } });
            Assert.That(result!.Fields["echo"].StructValue.Fields["ping"].NumberValue, Is.EqualTo(1));

            var status = await client.GetStatus();
            Assert.That(status.Fields["fake"].StringValue, Is.EqualTo(fakeName));
        }
    }

    /// <summary>
    /// The parts every fake component shares: DoCommand echoes the command, and GetStatus names the fake.
    /// </summary>
    internal abstract class FakeComponent(ViamResourceName resourceName) : IAsyncReconfigurable
    {
        public ViamResourceName ResourceName { get; } = resourceName;

        public ValueTask Reconfigure(ComponentConfig config, Dependencies dependencies) => ValueTask.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        public ValueTask<Struct> GetStatus(TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(new Struct { Fields = { ["fake"] = Value.ForString(GetType().Name) } });

        public ValueTask<Struct?> DoCommand(Struct command, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<Struct?>(new Struct { Fields = { ["echo"] = Value.ForStruct(command) } });

        protected static Viam.Common.V1.Geometry[] Geometries(string label) =>
            [new Viam.Common.V1.Geometry { Label = label }];
    }
}
