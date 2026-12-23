using Grpc.Core;
using Microsoft.Extensions.Logging;
using System;
using System.Threading.Tasks;
using Viam.Common.V1;
using Viam.Component.Switch.V1;
using Viam.Api.Resources;
using Viam.Core.Logging;
using Viam.Core.Utils;

namespace Viam.Core.Resources.Components.Switch
{
    internal class SwitchService(ILogger<SwitchService> logger)
        : Component.Switch.V1.SwitchService.SwitchServiceBase, IComponentServiceBase
    {
        public static Service ServiceName => Service.SwitchService;
        public static SubType SubType { get; } = SubType.Switch;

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
                var resource = (ISwitch)context.UserState["resource"];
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

        public override async Task<GetPositionResponse> GetPosition(GetPositionRequest request, ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (ISwitch)context.UserState["resource"];
                var position = await resource.GetPosition(request.Extra, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false);
                var response = new GetPositionResponse() { Position = position };
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<SetPositionResponse> SetPosition(SetPositionRequest request, ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (ISwitch)context.UserState["resource"];
                await resource.SetPosition(request.Position, request.Extra, context.GetTimeout(),
                        context.CancellationToken)
                    .ConfigureAwait(false);
                var response = new SetPositionResponse();
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<GetNumberOfPositionsResponse> GetNumberOfPositions(GetNumberOfPositionsRequest request, ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (ISwitch)context.UserState["resource"];
                var (count, labels) = await resource.GetNumberOfPositions(request.Extra, context.GetTimeout(),
                        context.CancellationToken)
                    .ConfigureAwait(false);
                var response = new GetNumberOfPositionsResponse() { NumberOfPositions = count };
                response.Labels.AddRange(labels);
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
