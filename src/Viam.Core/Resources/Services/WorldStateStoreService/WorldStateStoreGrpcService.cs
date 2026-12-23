using System;
using System.Threading.Tasks;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using Viam.Api.Resources;
using Viam.Common.V1;
using Viam.Core.Logging;
using Viam.Core.Resources.Components;
using Viam.Core.Utils;
using Viam.Service.Worldstatestore.V1;

namespace Viam.Core.Resources.Services.WorldStateStoreService
{
    /// <summary>
    /// Serves the world state store service gRPC API for world state stores implemented in a module.
    /// </summary>
    /// <remarks>
    /// Named <c>WorldStateStoreGrpcService</c> because the enclosing namespace is already called
    /// <c>WorldStateStoreService</c>.
    /// </remarks>
    internal class WorldStateStoreGrpcService(ILogger<WorldStateStoreGrpcService> logger)
        : Viam.Service.Worldstatestore.V1.WorldStateStoreService.WorldStateStoreServiceBase, IComponentServiceBase
    {
        public static Resources.Service ServiceName => Resources.Service.WorldStateStoreService;
        public static SubType SubType { get; } = WorldStateStoreServiceClient.SubType;

        private static IWorldStateStoreService Resource(ServerCallContext context) =>
            (IWorldStateStoreService)context.UserState["resource"];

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

        public override Task<ListUUIDsResponse> ListUUIDs(ListUUIDsRequest request, ServerCallContext context) =>
            Invoke(request, async () => new ListUUIDsResponse
            {
                Uuids =
                {
                    await Resource(context)
                        .ListUUIDs(request.Extra, context.GetTimeout(), context.CancellationToken)
                        .ConfigureAwait(false)
                }
            });

        public override Task<GetTransformResponse> GetTransform(GetTransformRequest request,
            ServerCallContext context) =>
            Invoke(request, async () => new GetTransformResponse
            {
                Transform = await Resource(context)
                    .GetTransform(request.Uuid, request.Extra, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override async Task StreamTransformChanges(StreamTransformChangesRequest request,
            IServerStreamWriter<StreamTransformChangesResponse> responseStream, ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var changes = Resource(context)
                    .StreamTransformChanges(request.Extra, context.GetTimeout(), context.CancellationToken)
                    .WithCancellation(context.CancellationToken)
                    .ConfigureAwait(false);
                await foreach (var change in changes)
                {
                    await responseStream.WriteAsync(change).ConfigureAwait(false);
                }

                logger.LogMethodInvocationSuccess();
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }
    }
}
