using Grpc.Core;
using Grpc.Core.Interceptors;
using Viam.Api.Resources;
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
using Viam.ModularResources.GrpcServices;
using ArmService = Viam.Core.Resources.Components.Arm.ArmService;
using AudioInService = Viam.Core.Resources.Components.AudioIn.AudioInService;
using AudioOutService = Viam.Core.Resources.Components.AudioOut.AudioOutService;
using BaseService = Viam.Core.Resources.Components.Base.BaseService;
using BoardService = Viam.Core.Resources.Components.Board.BoardService;
using ButtonService = Viam.Core.Resources.Components.Button.ButtonService;
using CameraService = Viam.Core.Resources.Components.Camera.CameraService;
using EncoderService = Viam.Core.Resources.Components.Encoder.EncoderService;
using GantryService = Viam.Core.Resources.Components.Gantry.GantryService;

namespace Viam.ModularResources
{
    public class Startup
    {
        public void ConfigureServices(IServiceCollection services)
        {
            services.AddGrpc(o =>
            {
                // Interceptors run in the order added: translate exceptions outermost so it also covers the
                // resource lookup.
                o.Interceptors.Add<ExceptionToStatusInterceptor>();
                o.Interceptors.Add<PopulateResourceByNameInterceptor>();
            });
            services.AddGrpcReflection();
            services.AddSingleton<ResourceManager>();
        }

        public void Configure(IApplicationBuilder app, IWebHostEnvironment env)
        {
            app.UseRouting();
            app.UseEndpoints(e =>
            {
                e.MapGrpcService<SignalingService>();
                e.MapGrpcService<RobotService>();
                e.MapGrpcService<ModuleService>();
                MapComponentGrpcServices(e);
                MapServiceGrpcServices(e);
                e.MapGrpcReflectionService();
            });
        }

        private static void MapServiceGrpcServices(IEndpointRouteBuilder e)
        {
            if (e.ServiceProvider.GetService<DiscoveryGrpcService>() != null)
                e.MapGrpcService<DiscoveryGrpcService>();

            if (e.ServiceProvider.GetService<GenericGrpcService>() != null)
                e.MapGrpcService<GenericGrpcService>();

            if (e.ServiceProvider.GetService<MLModelGrpcService>() != null)
                e.MapGrpcService<MLModelGrpcService>();

            if (e.ServiceProvider.GetService<MotionGrpcService>() != null)
                e.MapGrpcService<MotionGrpcService>();

            if (e.ServiceProvider.GetService<NavigationGrpcService>() != null)
                e.MapGrpcService<NavigationGrpcService>();

            if (e.ServiceProvider.GetService<SlamGrpcService>() != null)
                e.MapGrpcService<SlamGrpcService>();

            if (e.ServiceProvider.GetService<VisionGrpcService>() != null)
                e.MapGrpcService<VisionGrpcService>();

            if (e.ServiceProvider.GetService<WorldStateStoreGrpcService>() != null)
                e.MapGrpcService<WorldStateStoreGrpcService>();
        }

        private static void MapComponentGrpcServices(IEndpointRouteBuilder e)
        {
            if (e.ServiceProvider.GetService<ArmService>() != null)
                e.MapGrpcService<ArmService>();

            if (e.ServiceProvider.GetService<AudioInService>() != null)
                e.MapGrpcService<AudioInService>();

            if (e.ServiceProvider.GetService<AudioOutService>() != null)
                e.MapGrpcService<AudioOutService>();

            if (e.ServiceProvider.GetService<BaseService>() != null)
                e.MapGrpcService<BaseService>();

            if (e.ServiceProvider.GetService<BoardService>() != null)
                e.MapGrpcService<BoardService>();

            if (e.ServiceProvider.GetService<ButtonService>() != null)
                e.MapGrpcService<ButtonService>();

            if (e.ServiceProvider.GetService<CameraService>() != null)
                e.MapGrpcService<CameraService>();

            if (e.ServiceProvider.GetService<EncoderService>() != null)
                e.MapGrpcService<EncoderService>();

            if (e.ServiceProvider.GetService<GantryService>() != null)
                e.MapGrpcService<GantryService>();

            if (e.ServiceProvider.GetService<GenericService>() != null)
                e.MapGrpcService<GenericService>();

            if (e.ServiceProvider.GetService<GripperService>() != null)
                e.MapGrpcService<GripperService>();

            if (e.ServiceProvider.GetService<InputControllerService>() != null)
                e.MapGrpcService<InputControllerService>();

            if (e.ServiceProvider.GetService<MotorService>() != null)
                e.MapGrpcService<MotorService>();

            if (e.ServiceProvider.GetService<MovementSensorService>() != null)
                e.MapGrpcService<MovementSensorService>();

            if (e.ServiceProvider.GetService<PoseTrackerService>() != null)
                e.MapGrpcService<PoseTrackerService>();

            if (e.ServiceProvider.GetService<PowerSensorService>() != null)
                e.MapGrpcService<PowerSensorService>();

            if (e.ServiceProvider.GetService<SensorService>() != null)
                e.MapGrpcService<SensorService>();

            if (e.ServiceProvider.GetService<ServoService>() != null)
                e.MapGrpcService<ServoService>();

            if (e.ServiceProvider.GetService<SwitchService>() != null)
                e.MapGrpcService<SwitchService>();
        }
    }

    /// <summary>
    /// Looks up the resource a call to a resource's gRPC service is addressed to (from the request's <c>Name</c>
    /// field) and stores it in <see cref="ServerCallContext.UserState"/> under <c>"resource"</c> for the service
    /// implementation. Calls for an unknown resource fail with <see cref="StatusCode.NotFound"/>.
    /// </summary>
    internal class PopulateResourceByNameInterceptor(
        ILogger<PopulateResourceByNameInterceptor> logger,
        ResourceManager resourceManager) : Interceptor
    {
        internal const string ResourceKey = "resource";

        public override async Task ServerStreamingServerHandler<TRequest, TResponse>(TRequest request,
            IServerStreamWriter<TResponse> responseStream,
            ServerCallContext context,
            ServerStreamingServerMethod<TRequest, TResponse> continuation)
        {
            PopulateResource(request, context);
            await continuation(request, responseStream, context);
        }

        public override async Task<TResponse> UnaryServerHandler<TRequest, TResponse>(TRequest request,
            ServerCallContext context,
            UnaryServerMethod<TRequest, TResponse> continuation)
        {
            PopulateResource(request, context);
            return await continuation(request, context);
        }

        public override async Task<TResponse> ClientStreamingServerHandler<TRequest, TResponse>(
            IAsyncStreamReader<TRequest> requestStream,
            ServerCallContext context,
            ClientStreamingServerMethod<TRequest, TResponse> continuation)
        {
            return await continuation(await PopulateResourceFromFirstMessage(requestStream, context), context);
        }

        public override async Task DuplexStreamingServerHandler<TRequest, TResponse>(
            IAsyncStreamReader<TRequest> requestStream,
            IServerStreamWriter<TResponse> responseStream,
            ServerCallContext context,
            DuplexStreamingServerMethod<TRequest, TResponse> continuation)
        {
            await continuation(await PopulateResourceFromFirstMessage(requestStream, context), responseStream,
                context);
        }

        /// <summary>
        /// A streaming request names its resource in its first message, either directly (e.g. the arm's
        /// <c>MoveThroughJointPositionsStreamed</c>) or in an init message (e.g. the audio out's <c>PlayStream</c>).
        /// Read that message to find the resource, and hand the handler a stream that still starts with it.
        /// </summary>
        private async Task<IAsyncStreamReader<TRequest>> PopulateResourceFromFirstMessage<TRequest>(
            IAsyncStreamReader<TRequest> requestStream, ServerCallContext context)
        {
            if (!await requestStream.MoveNext(context.CancellationToken))
                return requestStream; // The handler sees the empty stream and rejects it.

            var first = requestStream.Current;
            PopulateResource(first, context, GetResourceName(first) ?? GetNestedResourceName(first));
            return new PeekedStreamReader<TRequest>(first, requestStream);
        }

        private void PopulateResource<TRequest>(TRequest request, ServerCallContext context) =>
            PopulateResource(request, context, GetResourceName(request));

        private void PopulateResource<TRequest>(TRequest request, ServerCallContext context, string? name)
        {
            if (name == null)
                return;

            var serviceName = GetServiceName(context.Method);
            if (!resourceManager.TryResolveForService(serviceName, name, out var resource))
                return; // Not a resource service this module serves (e.g. the module or robot service).

            if (resource == null)
            {
                logger.LogWarning("Unable to locate resource {ResourceName} for {Method}", name, context.Method);
                throw new RpcException(new Status(StatusCode.NotFound, $"Resource {name} not found"));
            }

            logger.LogTrace("Added {ResourceName} to UserState", resource.ResourceName);
            context.UserState[ResourceKey] = resource;
        }

        /// <summary>
        /// Extract the service name from a full method name such as <c>/viam.component.arm.v1.ArmService/Stop</c>.
        /// </summary>
        internal static string GetServiceName(string method)
        {
            var trimmed = method.TrimStart('/');
            var slash = trimmed.IndexOf('/');
            return slash < 0 ? trimmed : trimmed[..slash];
        }

        /// <summary>
        /// The fields that hold the resource name. Most requests use <c>Name</c>; the input controller's use
        /// <c>Controller</c>, and some of the board's use <c>BoardName</c>.
        /// </summary>
        private static readonly string[] ResourceNameProperties = ["Name", "Controller", "BoardName"];

        private string? GetResourceName<TRequest>(TRequest request)
        {
            foreach (var propertyName in ResourceNameProperties)
            {
                if (typeof(TRequest).GetProperty(propertyName)?.GetValue(request) is string name)
                    return name;
            }

            logger.LogTrace("No string 'Name' property in request");
            return null;
        }

        /// <summary>
        /// Find the resource name in a message field of the request, such as <c>PlayStreamRequest.Init.Name</c>.
        /// </summary>
        private static string? GetNestedResourceName<TRequest>(TRequest request)
        {
            foreach (var property in typeof(TRequest).GetProperties())
            {
                if (!typeof(Google.Protobuf.IMessage).IsAssignableFrom(property.PropertyType))
                    continue;
                var nested = property.GetValue(request);
                if (nested?.GetType().GetProperty("Name")?.GetValue(nested) is string { Length: > 0 } name)
                    return name;
            }

            return null;
        }
    }
}