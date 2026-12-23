using System;
using System.Threading.Tasks;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using Viam.Api.Resources;
using Viam.Common.V1;
using Viam.Core.Logging;
using Viam.Core.Resources.Components;
using Viam.Core.Utils;
using Viam.Service.Discovery.V1;

namespace Viam.Core.Resources.Services.DiscoveryService
{
    /// <summary>
    /// Serves the discovery service gRPC API for discovery services implemented in a module.
    /// </summary>
    /// <remarks>
    /// Named <c>DiscoveryGrpcService</c> because the enclosing namespace is already called <c>DiscoveryService</c>.
    /// </remarks>
    internal class DiscoveryGrpcService(ILogger<DiscoveryGrpcService> logger)
        : Viam.Service.Discovery.V1.DiscoveryService.DiscoveryServiceBase, IComponentServiceBase
    {
        public static Resources.Service ServiceName => Resources.Service.DiscoveryService;
        public static SubType SubType { get; } = DiscoveryServiceClient.SubType;

        private static IDiscoveryService Resource(ServerCallContext context) =>
            (IDiscoveryService)context.UserState["resource"];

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

        public override Task<DiscoverResourcesResponse> DiscoverResources(DiscoverResourcesRequest request,
            ServerCallContext context) =>
            Invoke(request, async () => new DiscoverResourcesResponse
            {
                Discoveries =
                {
                    await Resource(context)
                        .DiscoverResources(request.Extra, context.GetTimeout(), context.CancellationToken)
                        .ConfigureAwait(false)
                }
            });
    }
}
