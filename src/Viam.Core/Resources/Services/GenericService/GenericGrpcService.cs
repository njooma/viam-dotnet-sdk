using System;
using System.Threading.Tasks;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using Viam.Api.Resources;
using Viam.Common.V1;
using Viam.Core.Logging;
using Viam.Core.Resources.Components;
using Viam.Core.Utils;

namespace Viam.Core.Resources.Services.GenericService
{
    /// <summary>
    /// Serves the generic service gRPC API for generic services implemented in a module.
    /// </summary>
    /// <remarks>
    /// Named <c>GenericGrpcService</c> because the enclosing namespace is already called <c>GenericService</c>.
    /// </remarks>
    internal class GenericGrpcService(ILogger<GenericGrpcService> logger)
        : Viam.Service.Generic.V1.GenericService.GenericServiceBase, IComponentServiceBase
    {
        public static Resources.Service ServiceName => Resources.Service.GenericServiceService;
        public static SubType SubType { get; } = GenericServiceClient.SubType;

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
                var resource = (IGenericService)context.UserState["resource"];
                var result = await resource.DoCommand(request.Command, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false);
                var response = new DoCommandResponse() { Result = result };
                logger.LogMethodInvocationSuccess(results: response);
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
