using System;
using System.Threading.Tasks;
using Google.Protobuf;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using Viam.Api.Resources;
using Viam.Common.V1;
using Viam.Core.Logging;
using Viam.Core.Resources.Components;
using Viam.Core.Utils;
using Viam.Service.Slam.V1;
using GetPropertiesRequest = Viam.Service.Slam.V1.GetPropertiesRequest;
using GetPropertiesResponse = Viam.Service.Slam.V1.GetPropertiesResponse;
using GetStatusRequest = Viam.Common.V1.GetStatusRequest;
using GetStatusResponse = Viam.Common.V1.GetStatusResponse;

namespace Viam.Core.Resources.Services.SlamService
{
    /// <summary>
    /// Serves the SLAM service gRPC API for SLAM resources implemented in a module.
    /// </summary>
    /// <remarks>
    /// Named <c>SlamGrpcService</c>, like the other services, because the enclosing namespace is called
    /// <c>SlamService</c>.
    /// </remarks>
    internal class SlamGrpcService(ILogger<SlamGrpcService> logger)
        : SLAMService.SLAMServiceBase, IComponentServiceBase
    {
        /// <summary>
        /// The size of each chunk the point cloud map and internal state are streamed in: 1 MiB, well below gRPC's
        /// default 4 MiB message limit.
        /// </summary>
        internal const int ChunkSize = 1 << 20;

        public static Resources.Service ServiceName => Resources.Service.SlamService;
        public static SubType SubType { get; } = SlamServiceClient.SubType;

        private static ISlamService Resource(ServerCallContext context) => (ISlamService)context.UserState["resource"];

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

        private async Task StreamChunks<TRequest, TResponse>(TRequest request,
            IServerStreamWriter<TResponse> responseStream,
            Func<Task<byte[]>> call, Func<ByteString, TResponse> toResponse)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var bytes = await call().ConfigureAwait(false);
                var chunks = 0;
                for (var offset = 0; offset < bytes.Length; offset += ChunkSize, chunks++)
                {
                    var chunk = ByteString.CopyFrom(bytes, offset, Math.Min(ChunkSize, bytes.Length - offset));
                    await responseStream.WriteAsync(toResponse(chunk)).ConfigureAwait(false);
                }
                logger.LogMethodInvocationSuccess(results: [bytes.Length, chunks]);
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override Task<GetStatusResponse> GetStatus(GetStatusRequest request, ServerCallContext context) =>
            Invoke(request, async () => new GetStatusResponse
            {
                Result = await ((IResourceBase)context.UserState["resource"])
                    .GetStatus(context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override Task<DoCommandResponse> DoCommand(DoCommandRequest request, ServerCallContext context) =>
            Invoke(request, async () => new DoCommandResponse
            {
                Result = await Resource(context)
                    .DoCommand(request.Command, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override Task<GetPositionResponse> GetPosition(GetPositionRequest request, ServerCallContext context) =>
            Invoke(request, async () => new GetPositionResponse
            {
                Pose = await Resource(context)
                    .GetPosition(context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override Task GetPointCloudMap(GetPointCloudMapRequest request,
            IServerStreamWriter<GetPointCloudMapResponse> responseStream, ServerCallContext context) =>
            StreamChunks(request, responseStream,
                () => Resource(context).GetPointCloudMap(request.ReturnEditedMap, context.GetTimeout(),
                    context.CancellationToken),
                chunk => new GetPointCloudMapResponse { PointCloudPcdChunk = chunk });

        public override Task GetInternalState(GetInternalStateRequest request,
            IServerStreamWriter<GetInternalStateResponse> responseStream, ServerCallContext context) =>
            StreamChunks(request, responseStream,
                () => Resource(context).GetInternalState(context.GetTimeout(), context.CancellationToken),
                chunk => new GetInternalStateResponse { InternalStateChunk = chunk });

        public override Task<GetPropertiesResponse> GetProperties(GetPropertiesRequest request,
            ServerCallContext context) =>
            Invoke(request, () => Resource(context).GetProperties(context.GetTimeout(), context.CancellationToken));
    }
}
