using Microsoft.AspNetCore.Server.Kestrel.Core;

using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Options;
using Viam.Core.Resources;
using Viam.Core.Resources.Components;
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
using Viam.ModularResources.Logging;

namespace Viam.ModularResources
{
    public class ModuleBuilder
    {
        private readonly IHostBuilder _hostBuilder;
        private readonly IList<Action<IServiceProvider>> _postConfigureActions = [];

        public static ModuleBuilder FromArgs(string[] args)
        {
            return new ModuleBuilder(args);
        }

        public ModuleBuilder(string[] args) : this(ModuleArguments.Parse(args))
        {
        }

        public ModuleBuilder(ModuleArguments arguments)
        {
            Arguments = arguments;
            // The module's arguments are owned by viam-server and parsed above, so they are deliberately not
            // passed to the host builder (whose command-line configuration provider would misinterpret them).
            _hostBuilder = Host.CreateDefaultBuilder()
                .ConfigureAppConfiguration((hostingContext, config) => config
                    .AddEnvironmentVariables()
                        .AddJsonFile("appsettings.json", optional: true, reloadOnChange: true)
                        .AddJsonFile($"appsettings.{hostingContext.HostingEnvironment.EnvironmentName}.json", optional: true, reloadOnChange: true))
                .ConfigureServices((c, s) =>
                {
                    s.AddSingleton(arguments);
                    s.AddSingleton<IMachineClientAccessor, MachineClientAccessor>();
                })
                .ConfigureLogging(c =>
                {
                    c.ClearProviders();
                    c.SetMinimumLevel(arguments.LogLevel);
                    c.Services.AddOptions<ViamLoggerProviderOptions>().BindConfiguration("Logging:Viam")
                        .ValidateDataAnnotations();
                    c.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<ViamLoggerProviderOptions>>().Value);
                    c.Services.AddSingleton<ViamLoggerProvider>();
                    c.Services.AddSingleton<ILoggerProvider>(sp => sp.GetRequiredService<ViamLoggerProvider>());
                    c.Services.AddHostedService<ViamLoggerSinkWorker>();
                })
                .ConfigureWebHostDefaults(b => { b.UseStartup<Startup>(); })
                .ConfigureWebHost(webBuilder =>
                {
                    webBuilder.ConfigureKestrel(options => ConfigureListener(options, arguments));
                });
            RegisterService<ArmService>();
            RegisterService<AudioInService>();
            RegisterService<AudioOutService>();
            RegisterService<BaseService>();
            RegisterService<BoardService>();
            RegisterService<ButtonService>();
            RegisterService<CameraService>();
            RegisterService<DiscoveryGrpcService>();
            RegisterService<EncoderService>();
            RegisterService<GantryService>();
            RegisterService<GenericGrpcService>();
            RegisterService<GenericService>();
            RegisterService<GripperService>();
            RegisterService<InputControllerService>();
            RegisterService<MLModelGrpcService>();
            RegisterService<MotionGrpcService>();
            RegisterService<MotorService>();
            RegisterService<MovementSensorService>();
            RegisterService<NavigationGrpcService>();
            RegisterService<PoseTrackerService>();
            RegisterService<PowerSensorService>();
            RegisterService<SensorService>();
            RegisterService<ServoService>();
            RegisterService<SlamGrpcService>();
            RegisterService<SwitchService>();
            RegisterService<VisionGrpcService>();
            RegisterService<WorldStateStoreGrpcService>();
        }

        /// <summary>
        /// The arguments viam-server started the module with.
        /// </summary>
        public ModuleArguments Arguments { get; }

        private static void ConfigureListener(KestrelServerOptions options, ModuleArguments arguments)
        {
            if (!arguments.TcpMode)
            {
                options.ListenUnixSocket(arguments.Address, c => c.Protocols = HttpProtocols.Http2);
                return;
            }

            var (host, port) = ModuleArguments.ParseTcpAddress(arguments.Address);
            var ip = ModuleArguments.ResolveListenAddress(host);
            if (ip == null)
                options.ListenLocalhost(port, c => c.Protocols = HttpProtocols.Http2);
            else
                options.Listen(ip, port, c => c.Protocols = HttpProtocols.Http2);
        }

        public ModuleBuilder ConfigureAppConfiguration(Action<HostBuilderContext, IConfigurationBuilder> configureDelegate)
        {
            _hostBuilder.ConfigureAppConfiguration(configureDelegate);
            return this;
        }

        public ModuleBuilder ConfigureServices(Action<HostBuilderContext, IServiceCollection> configureDelegate)
        {
            _hostBuilder.ConfigureServices(configureDelegate);
            return this;
        }

        public ModuleBuilder ConfigureServices(Action<IServiceCollection> configureDelegate)
        {
            _hostBuilder.ConfigureServices(configureDelegate);
            return this;
        }

        public ModuleBuilder RegisterService<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TService>()
            where TService : class, IComponentServiceBase
        {
            _hostBuilder.ConfigureServices(s =>
            {
                s.AddSingleton<TService>();
                //s.AddSingleton<IComponentServiceBase, TService>(s => s.GetRequiredService<TService>());
            });
            return this;
        }

        /// <summary>
        /// Register a modular component model.
        /// </summary>
        /// <typeparam name="TComponentInterface">The component API interface, e.g. <c>ISensor</c>.</typeparam>
        /// <typeparam name="TComponent">The implementation.</typeparam>
        public ModuleBuilder RegisterComponent<
            TComponentInterface,
            [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors | DynamicallyAccessedMemberTypes.PublicProperties)]
        TComponent>()
            where TComponentInterface : class, IComponentBase
            where TComponent : class, IResourceBase, TComponentInterface, IModularResourceService =>
            RegisterResource<TComponentInterface, TComponent>();

        /// <summary>
        /// Register a modular resource model: a component or a service such as <c>IVisionService</c>.
        /// </summary>
        /// <typeparam name="TInterface">The resource API interface.</typeparam>
        /// <typeparam name="TResource">The implementation.</typeparam>
        public ModuleBuilder RegisterResource<
            TInterface,
            [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors | DynamicallyAccessedMemberTypes.PublicProperties)]
        TResource>()
            where TInterface : class, IResourceBase
            where TResource : class, IResourceBase, TInterface, IModularResourceService
        {
            _hostBuilder.ConfigureServices(s =>
            {
                _postConfigureActions.Add(RegisterTypeHelper<TInterface, TResource>);
            });
            return this;
        }

        public Module Build()
        {
            var host = _hostBuilder.Build();
            foreach (var action in _postConfigureActions)
            {
                action(host.Services);
            }

            return new Module(host);
        }

        private static void RegisterTypeHelper<
                TComponentInterface,
                [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors | DynamicallyAccessedMemberTypes.PublicProperties)]
        TComponent>
            (IServiceProvider services)
            where TComponentInterface : class, IResourceBase
            where TComponent : class, IResourceBase, TComponentInterface, IModularResourceService
        {
            var manager = services.GetRequiredService<ResourceManager>();
            manager.RegisterType<TComponentInterface, TComponent>();
        }
    }
}