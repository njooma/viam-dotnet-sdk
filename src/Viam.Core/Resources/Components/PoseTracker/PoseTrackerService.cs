using Grpc.Core;
using Microsoft.Extensions.Logging;
using System;
using System.Linq;
using System.Threading.Tasks;
using Viam.Common.V1;
using Viam.Component.Posetracker.V1;
using Viam.Api.Resources;
using Viam.Core.Logging;
using Viam.Core.Utils;

namespace Viam.Core.Resources.Components.PoseTracker
{
    internal class PoseTrackerService(ILogger<PoseTrackerService> logger)
        : Component.Posetracker.V1.PoseTrackerService.PoseTrackerServiceBase, IComponentServiceBase
    {
        public static Service ServiceName => Service.PoseTrackerService;
        public static SubType SubType { get; } = SubType.PoseTracker;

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
                var resource = (IPoseTracker)context.UserState["resource"];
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

        public override async Task<GetPosesResponse> GetPoses(GetPosesRequest request, ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IPoseTracker)context.UserState["resource"];
                var poses = await resource.GetPoses(request.BodyNames.ToArray(), request.Extra, context.GetTimeout(),
                        context.CancellationToken)
                    .ConfigureAwait(false);
                var response = new GetPosesResponse();
                response.BodyPoses.Add(poses);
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
                var resource = (IPoseTracker)context.UserState["resource"];
                var res = await resource.GetGeometries(request.Extra, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false);
                var response = new GetGeometriesResponse() { Geometries = { res } };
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
