using System;
using System.Threading.Tasks;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using Viam.Api.Resources;
using Viam.Common.V1;
using Viam.Core.Logging;
using Viam.Core.Resources.Components;
using Viam.Core.Utils;
using Viam.Service.Vision.V1;
using GetPropertiesRequest = Viam.Service.Vision.V1.GetPropertiesRequest;
using GetPropertiesResponse = Viam.Service.Vision.V1.GetPropertiesResponse;

namespace Viam.Core.Resources.Services.VisionService
{
    /// <summary>
    /// Serves the vision service gRPC API for vision resources implemented in a module.
    /// </summary>
    /// <remarks>
    /// Named <c>VisionGrpcService</c> rather than <c>VisionService</c> (as the component services are) because the
    /// enclosing namespace is already called <c>VisionService</c>.
    /// </remarks>
    internal class VisionGrpcService(ILogger<VisionGrpcService> logger)
        : Viam.Service.Vision.V1.VisionService.VisionServiceBase, IComponentServiceBase
    {
        public static Resources.Service ServiceName => Resources.Service.VisionService;
        public static SubType SubType { get; } = VisionServiceClient.SubType;

        public override async Task<global::Viam.Common.V1.GetStatusResponse> GetStatus(
            global::Viam.Common.V1.GetStatusRequest request, ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IResourceBase)context.UserState["resource"];
                var status = await resource.GetStatus(context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false);
                var response = new global::Viam.Common.V1.GetStatusResponse() { Result = status };
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        private static IVisionService Resource(ServerCallContext context) => (IVisionService)context.UserState["resource"];

        private async Task<TResponse> Invoke<TRequest, TResponse>(TRequest request, Func<Task<TResponse>> call)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var response = await call().ConfigureAwait(false);
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override Task<DoCommandResponse> DoCommand(DoCommandRequest request, ServerCallContext context) =>
            Invoke(request, async () => new DoCommandResponse
            {
                Result = await Resource(context)
                    .DoCommand(request.Command, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override Task<GetDetectionsFromCameraResponse> GetDetectionsFromCamera(
            GetDetectionsFromCameraRequest request, ServerCallContext context) =>
            Invoke(request, async () => new GetDetectionsFromCameraResponse
            {
                Detections =
                {
                    await Resource(context)
                        .GetDetectionsFromCamera(request.CameraName, request.Extra, context.GetTimeout(),
                            context.CancellationToken)
                        .ConfigureAwait(false)
                }
            });

        public override Task<GetDetectionsResponse> GetDetections(GetDetectionsRequest request,
            ServerCallContext context) =>
            Invoke(request, async () =>
            {
                var mimeType = MimeTypeExtensions.FromGrpc(request.MimeType);
                var image = new ViamImage(request.Image.Memory, mimeType, (int)request.Width, (int)request.Height);
                return new GetDetectionsResponse
                {
                    Detections =
                    {
                        await Resource(context)
                            .GetDetections(image, (int)request.Width, (int)request.Height, mimeType, request.Extra,
                                context.GetTimeout(), context.CancellationToken)
                            .ConfigureAwait(false)
                    }
                };
            });

        public override Task<GetClassificationsFromCameraResponse> GetClassificationsFromCamera(
            GetClassificationsFromCameraRequest request, ServerCallContext context) =>
            Invoke(request, async () => new GetClassificationsFromCameraResponse
            {
                Classifications =
                {
                    await Resource(context)
                        .GetClassificationsFromCamera(request.CameraName, request.N, request.Extra,
                            context.GetTimeout(), context.CancellationToken)
                        .ConfigureAwait(false)
                }
            });

        public override Task<GetClassificationsResponse> GetClassifications(GetClassificationsRequest request,
            ServerCallContext context) =>
            Invoke(request, async () =>
            {
                var mimeType = MimeTypeExtensions.FromGrpc(request.MimeType);
                var image = new ViamImage(request.Image.Memory, mimeType, request.Width, request.Height);
                return new GetClassificationsResponse
                {
                    Classifications =
                    {
                        await Resource(context)
                            .GetClassifications(image, request.Width, request.Height, mimeType, request.N,
                                request.Extra, context.GetTimeout(), context.CancellationToken)
                            .ConfigureAwait(false)
                    }
                };
            });

        public override Task<GetDetections3DResponse> GetDetections3D(GetDetections3DRequest request,
            ServerCallContext context) =>
            Invoke(request, async () => new GetDetections3DResponse
            {
                Detections3D =
                {
                    await Resource(context)
                        .GetDetections3D(request.CameraName, request.Extra, context.GetTimeout(),
                            context.CancellationToken)
                        .ConfigureAwait(false)
                }
            });

        public override Task<GetObjectPointCloudsResponse> GetObjectPointClouds(GetObjectPointCloudsRequest request,
            ServerCallContext context) =>
            Invoke(request, async () => new GetObjectPointCloudsResponse
            {
                MimeType = request.MimeType,
                Objects =
                {
                    await Resource(context)
                        .GetObjectPointClouds(request.CameraName, MimeTypeExtensions.FromGrpc(request.MimeType),
                            request.Extra, context.GetTimeout(), context.CancellationToken)
                        .ConfigureAwait(false)
                }
            });

        public override Task<GetPropertiesResponse> GetProperties(GetPropertiesRequest request,
            ServerCallContext context) =>
            Invoke(request, async () =>
            {
                var (classifications, detections, objects, defaultCamera, detections3D) = await Resource(context)
                    .GetProperties(request.Extra, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false);
                var response = new GetPropertiesResponse
                {
                    ClassificationsSupported = classifications,
                    DetectionsSupported = detections,
                    ObjectPointCloudsSupported = objects,
                    Detections3DSupported = detections3D
                };
                if (defaultCamera != null)
                    response.DefaultCamera = defaultCamera;
                return response;
            });

        public override Task<CaptureAllFromCameraResponse> CaptureAllFromCamera(CaptureAllFromCameraRequest request,
            ServerCallContext context) =>
            Invoke(request, async () =>
            {
                var (image, classifications, detections, objects, detections3D, extra) = await Resource(context)
                    .CaptureAllFromCamera(request.CameraName, request.ReturnImage, request.ReturnClassifications,
                        request.ReturnDetections, request.ReturnObjectPointClouds, request.ReturnDetections3D,
                        request.Extra,
                        context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false);
                var response = new CaptureAllFromCameraResponse
                {
                    Image = image,
                    Classifications = { classifications },
                    Detections = { detections },
                    Objects = { objects },
                    Detections3D = { detections3D },
                    Extra = extra
                };
                return response;
            });
    }
}
