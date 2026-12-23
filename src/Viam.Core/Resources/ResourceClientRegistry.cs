using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Microsoft.Extensions.Logging;
using Viam.Api.Resources;
using Viam.Core.Resources.Components.Arm;
using Viam.Core.Resources.Components.AudioIn;
using Viam.Core.Resources.Components.AudioOut;
using Viam.Core.Resources.Components.Base;
using Viam.Core.Resources.Components.Board;
using Viam.Core.Resources.Components.Button;
using Viam.Core.Resources.Components.Camera;
using Viam.Core.Resources.Components.Encoder;
using Viam.Core.Resources.Components.Gantry;
using Viam.Core.Resources.Components.Generic;
using Viam.Core.Resources.Components.Gripper;
using Viam.Core.Resources.Components.InputController;
using Viam.Core.Resources.Components.Motor;
using Viam.Core.Resources.Components.MovementSensor;
using Viam.Core.Resources.Components.PoseTracker;
using Viam.Core.Resources.Components.PowerSensor;
using Viam.Core.Resources.Components.Sensor;
using Viam.Core.Resources.Components.Servo;
using Viam.Core.Resources.Components.Switch;
using Viam.Core.Resources.Services.DiscoveryService;
using Viam.Core.Resources.Services.GenericService;
using Viam.Core.Resources.Services.MLModelService;
using Viam.Core.Resources.Services.MotionService;
using Viam.Core.Resources.Services.NavigationService;
using Viam.Core.Resources.Services.SlamService;
using Viam.Core.Resources.Services.VisionService;
using Viam.Core.Resources.Services.WorldStateStoreService;

namespace Viam.Core.Resources
{
    /// <summary>
    /// Creates a client for a resource on a machine.
    /// </summary>
    /// <param name="resourceName">The full name of the resource.</param>
    /// <param name="channel">The connection to the machine.</param>
    /// <param name="loggerFactory">The logger factory for the client.</param>
    public delegate IResourceBase ResourceClientFactory(ViamResourceName resourceName, ViamChannel channel,
        ILoggerFactory loggerFactory);

    /// <summary>
    /// Maps resource APIs (<see cref="SubType"/>s such as <c>rdk:component:arm</c>) to the factories that create
    /// their clients. Machine clients use it to construct clients for the resources a machine reports, so registering
    /// a factory here makes custom or modular APIs available through <c>GetComponent</c> and as module dependencies.
    /// </summary>
    /// <remarks>Equivalent to <c>Registry.register_api</c> in the Python SDK.</remarks>
    public static class ResourceClientRegistry
    {
        private static readonly ConcurrentDictionary<SubType, ResourceClientFactory> Factories = new(
            new Dictionary<SubType, ResourceClientFactory>
            {
                [ArmClient.SubType] = (n, c, l) => new ArmClient(n, c, l.CreateLogger<ArmClient>()),
                [AudioInClient.SubType] = (n, c, l) => new AudioInClient(n, c, l.CreateLogger<AudioInClient>()),
                [AudioOutClient.SubType] = (n, c, l) => new AudioOutClient(n, c, l.CreateLogger<AudioOutClient>()),
                [BaseClient.SubType] = (n, c, l) => new BaseClient(n, c, l.CreateLogger<BaseClient>()),
                [BoardClient.SubType] = (n, c, l) => new BoardClient(n, c, l.CreateLogger<BoardClient>()),
                [ButtonClient.SubType] = (n, c, l) => new ButtonClient(n, c, l.CreateLogger<ButtonClient>()),
                [CameraClient.SubType] = (n, c, l) => new CameraClient(n, c, l.CreateLogger<CameraClient>()),
                [DiscoveryServiceClient.SubType] = (n, c, l) =>
                    new DiscoveryServiceClient(n, c, l.CreateLogger<DiscoveryServiceClient>()),
                [EncoderClient.SubType] = (n, c, l) => new EncoderClient(n, c, l.CreateLogger<EncoderClient>()),
                [GantryClient.SubType] = (n, c, l) => new GantryClient(n, c, l.CreateLogger<GantryClient>()),
                [GenericClient.SubType] = (n, c, l) => new GenericClient(n, c, l.CreateLogger<GenericClient>()),
                [GenericServiceClient.SubType] = (n, c, l) =>
                    new GenericServiceClient(n, c, l.CreateLogger<GenericServiceClient>()),
                [GripperClient.SubType] = (n, c, l) => new GripperClient(n, c, l.CreateLogger<GripperClient>()),
                [InputControllerClient.SubType] = (n, c, l) =>
                    new InputControllerClient(n, c, l.CreateLogger<InputControllerClient>()),
                [MLModelServiceClient.SubType] = (n, c, l) =>
                    new MLModelServiceClient(n, c, l.CreateLogger<MLModelServiceClient>()),
                [MotionServiceClient.SubType] = (n, c, l) =>
                    new MotionServiceClient(n, c, l.CreateLogger<MotionServiceClient>()),
                [MotorClient.SubType] = (n, c, l) => new MotorClient(n, c, l.CreateLogger<MotorClient>()),
                [MovementSensorClient.SubType] = (n, c, l) =>
                    new MovementSensorClient(n, c, l.CreateLogger<MovementSensorClient>()),
                [NavigationServiceClient.SubType] = (n, c, l) =>
                    new NavigationServiceClient(n, c, l.CreateLogger<NavigationServiceClient>()),
                [PoseTrackerClient.SubType] = (n, c, l) =>
                    new PoseTrackerClient(n, c, l.CreateLogger<PoseTrackerClient>()),
                [PowerSensorClient.SubType] = (n, c, l) =>
                    new PowerSensorClient(n, c, l.CreateLogger<PowerSensorClient>()),
                [SensorClient.SubType] = (n, c, l) => new SensorClient(n, c, l.CreateLogger<SensorClient>()),
                [ServoClient.SubType] = (n, c, l) => new ServoClient(n, c, l.CreateLogger<ServoClient>()),
                [SlamServiceClient.SubType] = (n, c, l) =>
                    new SlamServiceClient(n, c, l.CreateLogger<SlamServiceClient>()),
                [SwitchClient.SubType] = (n, c, l) => new SwitchClient(n, c, l.CreateLogger<SwitchClient>()),
                [VisionServiceClient.SubType] = (n, c, l) =>
                    new VisionServiceClient(n, c, l.CreateLogger<VisionServiceClient>()),
                [WorldStateStoreServiceClient.SubType] = (n, c, l) =>
                    new WorldStateStoreServiceClient(n, c, l.CreateLogger<WorldStateStoreServiceClient>()),
            });

        /// <summary>
        /// The APIs that currently have a registered client factory.
        /// </summary>
        public static ICollection<SubType> RegisteredSubTypes => Factories.Keys;

        /// <summary>
        /// Register the client factory for an API.
        /// </summary>
        /// <param name="subType">The API, e.g. <c>acme:component:widget</c>.</param>
        /// <param name="factory">Creates the client for a resource of this API.</param>
        /// <param name="replace">Replace an existing registration instead of throwing.</param>
        /// <exception cref="ResourceAlreadyRegisteredException">
        /// A factory is already registered for the API and <paramref name="replace"/> is false.
        /// </exception>
        public static void Register(SubType subType, ResourceClientFactory factory, bool replace = false)
        {
            ArgumentNullException.ThrowIfNull(factory);
            if (replace)
            {
                Factories[subType] = factory;
                return;
            }

            if (!Factories.TryAdd(subType, factory))
                throw new ResourceAlreadyRegisteredException(subType);
        }

        /// <summary>
        /// Get the client factory for an API, if one is registered.
        /// </summary>
        public static bool TryGetFactory(SubType subType, out ResourceClientFactory factory) =>
            Factories.TryGetValue(subType, out factory!);
    }
}
