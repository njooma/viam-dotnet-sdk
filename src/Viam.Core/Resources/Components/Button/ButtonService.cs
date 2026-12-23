using Grpc.Core;
using Microsoft.Extensions.Logging;
using System;
using System.Threading.Tasks;
using Viam.Common.V1;
using Viam.Component.Button.V1;
using Viam.Api.Resources;
using Viam.Core.Logging;
using Viam.Core.Utils;

namespace Viam.Core.Resources.Components.Button
{
    internal class ButtonService(ILogger<ButtonService> logger)
        : Component.Button.V1.ButtonService.ButtonServiceBase, IComponentServiceBase
    {
        public static Service ServiceName => Service.ButtonService;
        public static SubType SubType { get; } = SubType.Button;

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
                var resource = (IButton)context.UserState["resource"];
                var res = await resource.DoCommand(request.Command, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false);
                var response = new DoCommandResponse() { Result = res };
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<PushResponse> Push(PushRequest request, ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IButton)context.UserState["resource"];
                await resource.Push(request.Extra, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false);
                var response = new PushResponse();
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
