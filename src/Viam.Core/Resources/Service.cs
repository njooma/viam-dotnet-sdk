using System;
using System.Collections.Generic;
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
    public record struct Service(string Name)
    {
        public static Service ArmService => new("viam.component.arm.v1.ArmService");
        public static Service AudioInService => new("viam.component.audioin.v1.AudioInService");
        public static Service AudioOutService => new("viam.component.audioout.v1.AudioOutService");
        public static Service BaseService => new("viam.component.base.v1.BaseService");
        public static Service BoardService => new("viam.component.board.v1.BoardService");
        public static Service ButtonService => new("viam.component.button.v1.ButtonService");
        public static Service CameraService => new("viam.component.camera.v1.CameraService");
        public static Service DiscoveryService => new("viam.service.discovery.v1.DiscoveryService");
        public static Service EncoderService => new("viam.component.encoder.v1.EncoderService");
        public static Service GantryService => new("viam.component.gantry.v1.GantryService");
        public static Service GenericService => new("viam.component.generic.v1.GenericService");
        public static Service GenericServiceService => new("viam.service.generic.v1.GenericService");
        public static Service GripperService => new("viam.component.gripper.v1.GripperService");
        public static Service InputControllerService => new("viam.component.inputcontroller.v1.InputControllerService");
        public static Service MLModelService => new("viam.service.mlmodel.v1.MLModelService");
        public static Service MotionService => new("viam.service.motion.v1.MotionService");
        public static Service MotorService => new("viam.component.motor.v1.MotorService");
        public static Service MovementSensorService => new("viam.component.movementsensor.v1.MovementSensorService");
        public static Service NavigationService => new("viam.service.navigation.v1.NavigationService");
        public static Service PoseTrackerService => new("viam.component.posetracker.v1.PoseTrackerService");
        public static Service PowerSensorService => new("viam.component.powersensor.v1.PowerSensorService");
        public static Service SensorService => new("viam.component.sensor.v1.SensorService");
        public static Service ServoService => new("viam.component.servo.v1.ServoService");
        public static Service SlamService => new("viam.service.slam.v1.SLAMService");
        public static Service SwitchService => new("viam.component.switch.v1.SwitchService");
        public static Service VisionService => new("viam.service.vision.v1.VisionService");
        public static Service WorldStateStoreService => new("viam.service.worldstatestore.v1.WorldStateStoreService");
        public static implicit operator string(Service serviceName) => serviceName.Name;

        private static IDictionary<Type, Service> _serviceMap = new Dictionary<Type, Service>()
        {
            { typeof(IArm), ArmService },
            { typeof(IAudioIn), AudioInService },
            { typeof(IAudioOut), AudioOutService },
            { typeof(IBase), BaseService },
            { typeof(IBoard), BoardService },
            { typeof(IButton), ButtonService },
            { typeof(ICamera), CameraService },
            { typeof(IDiscoveryService), DiscoveryService },
            { typeof(IEncoder), EncoderService },
            { typeof(IGantry), GantryService },
            { typeof(IGeneric), GenericService },
            { typeof(IGenericService), GenericServiceService },
            { typeof(IGripper), GripperService },
            { typeof(IInputController), InputControllerService },
            { typeof(IMLModelService), MLModelService },
            { typeof(IMotionService), MotionService },
            { typeof(IMotor), MotorService },
            { typeof(IMovementSensor), MovementSensorService },
            { typeof(INavigationService), NavigationService },
            { typeof(IPoseTracker), PoseTrackerService },
            { typeof(IPowerSensor), PowerSensorService },
            { typeof(ISensor), SensorService },
            { typeof(IServo), ServoService },
            { typeof(ISlamService), SlamService },
            { typeof(ISwitch), SwitchService },
            { typeof(IVisionService), VisionService },
            { typeof(IWorldStateStoreService), WorldStateStoreService }
        };

        public static Service Lookup<T>() where T : IResourceBase
        {
            if (_serviceMap.TryGetValue(typeof(T), out var service))
                return service;
            throw new InvalidOperationException($"Unknown service type {typeof(T)}");
        }

        public static void RegisterCustomService<T>(string serviceName) where T : IResourceBase
        {
            _serviceMap[typeof(T)] = new Service(serviceName);
        }
    }
}