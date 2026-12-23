using Grpc.Core;
using Microsoft.Extensions.Logging;
using System;
using System.Linq;
using System.Threading.Tasks;
using Google.Protobuf;
using Viam.Common.V1;
using Viam.Component.Camera.V1;
using GetPropertiesRequest = Viam.Component.Camera.V1.GetPropertiesRequest;
using GetPropertiesResponse = Viam.Component.Camera.V1.GetPropertiesResponse;
using Viam.Core.Logging;
using Viam.Core.Utils;
using Google.Api;
using Viam.Api;
using Viam.Api.Resources;
using Google.Protobuf.WellKnownTypes;


namespace Viam.Core.Resources.Components.Camera
{
    internal class CameraService(ILogger<CameraService> logger)
        : Component.Camera.V1.CameraService.CameraServiceBase, IComponentServiceBase
    {
        public static Service ServiceName => Service.CameraService;
        public static SubType SubType { get; } = SubType.Camera;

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

        public override async Task<DoCommandResponse> DoCommand(DoCommandRequest request, ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (ICamera)context.UserState["resource"];
                var resp = await resource.DoCommand(request.Command,
                    context.GetTimeout(),
                    context.CancellationToken).ConfigureAwait(false);

                var response = new DoCommandResponse() { Result = resp };
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<GetGeometriesResponse> GetGeometries(GetGeometriesRequest request,
            ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (ICamera)context.UserState["resource"];
                var resp = await resource.GetGeometries(request.Extra,
                    context.GetTimeout(),
                    context.CancellationToken).ConfigureAwait(false);

                var response = new GetGeometriesResponse() { Geometries = { resp } };
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<GetPropertiesResponse> GetProperties(GetPropertiesRequest request,
            ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (ICamera)context.UserState["resource"];
                var resp = await resource.GetProperties(context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false);

                var response = new GetPropertiesResponse()
                {
                    DistortionParameters = resp?.DistortionParameters?.ToGrpc(),
                    IntrinsicParameters = resp?.IntrinsicParameters?.ToGrpc(),
                    MimeTypes = { resp?.MimeTypes.Select(x => x.ToString()) ?? [] },
                    SupportsPcd = resp?.SupportsPcd ?? false
                };
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }



        public override async Task<GetImagesResponse?> GetImages(GetImagesRequest request, ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (ICamera)context.UserState["resource"];
                var resp = await resource.GetImages(
                        request.FilterSourceNames.ToArray(),
                        request.Extra,
                        context.GetTimeout(),
                        context.CancellationToken)
                    .ConfigureAwait(false);
                if (resp is null)
                {
                    logger.LogMethodInvocationSuccess(results: null);
                    return null;
                }
                var response = new GetImagesResponse
                {
                    ResponseMetadata = new ResponseMetadata
                    {
                        CapturedAt = Timestamp.FromDateTimeOffset(DateTimeOffset.UtcNow),
                    }
                };
                response.Images.AddRange(resp.Select(image => new Image()
                {
                    Image_ = ByteString.CopyFrom(image.bytes.Span),
                    MimeType = image.mimeType.ToGrpc(),
                    SourceName = image.sourceName,
                }));
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<GetPointCloudResponse?> GetPointCloud(GetPointCloudRequest request,
            ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (ICamera)context.UserState["resource"];
                var resp = await resource.GetPointCloud(
                        MimeTypeExtensions.FromGrpc(request.MimeType),
                        request.Extra,
                        context.GetTimeout(),
                        context.CancellationToken)
                    .ConfigureAwait(false);

                if (resp is null)
                {
                    logger.LogMethodInvocationSuccess(results: null);
                    return null;
                }

                var response = new GetPointCloudResponse()
                {
                    MimeType = resp.mimeType.ToString(),
                    PointCloud = ByteString.CopyFrom(resp.bytes.Span)
                };
                logger.LogMethodInvocationSuccess();
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }


    }
}
