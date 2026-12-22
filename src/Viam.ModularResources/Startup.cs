using Grpc.Core;
using Grpc.Core.Interceptors;
using Viam.Api.Resources;
using Viam.Core.Resources.Components.Generic;
using Viam.Core.Resources.Components.Gripper;
using Viam.Core.Resources.Components.InputController;
using Viam.Core.Resources.Components.Motor;
using Viam.Core.Resources.Components.MovementSensor;
using Viam.Core.Resources.Components.PowerSensor;
using Viam.Core.Resources.Components.Sensor;
using Viam.Core.Resources.Components.Servo;
using Viam.Core.Resources.Services.VisionService;
using Viam.ModularResources.GrpcServices;
using ArmService = Viam.Core.Resources.Components.Arm.ArmService;
using BaseService = Viam.Core.Resources.Components.Base.BaseService;
using BoardService = Viam.Core.Resources.Components.Board.BoardService;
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
            if (e.ServiceProvider.GetService<VisionGrpcService>() != null)
                e.MapGrpcService<VisionGrpcService>();
        }

        private static void MapComponentGrpcServices(IEndpointRouteBuilder e)
        {
            if (e.ServiceProvider.GetService<ArmService>() != null)
                e.MapGrpcService<ArmService>();

            if (e.ServiceProvider.GetService<BaseService>() != null)
                e.MapGrpcService<BaseService>();

            if (e.ServiceProvider.GetService<BoardService>() != null)
                e.MapGrpcService<BoardService>();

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

            if (e.ServiceProvider.GetService<PowerSensorService>() != null)
                e.MapGrpcService<PowerSensorService>();

            if (e.ServiceProvider.GetService<SensorService>() != null)
                e.MapGrpcService<SensorService>();

            if (e.ServiceProvider.GetService<ServoService>() != null)
                e.MapGrpcService<ServoService>();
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

        private void PopulateResource<TRequest>(TRequest request, ServerCallContext context)
        {
            var name = GetResourceName(request);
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

        private string? GetResourceName<TRequest>(TRequest request)
        {
            var property = typeof(TRequest).GetProperty("Name");
            if (property?.GetValue(request) is not string name)
            {
                logger.LogTrace("No string 'Name' property in request");
                return null;
            }

            return name;
        }
    }
}