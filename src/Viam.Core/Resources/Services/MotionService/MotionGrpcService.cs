using System;
using System.Linq;
using System.Threading.Tasks;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using Viam.Api.Resources;
using Viam.Common.V1;
using Viam.Core.Logging;
using Viam.Core.Resources.Components;
using Viam.Core.Utils;
using Viam.Service.Motion.V1;

namespace Viam.Core.Resources.Services.MotionService
{
    /// <summary>
    /// Serves the motion service gRPC API for motion services implemented in a module.
    /// </summary>
    /// <remarks>
    /// Named <c>MotionGrpcService</c> because the enclosing namespace is already called <c>MotionService</c>.
    /// </remarks>
    internal class MotionGrpcService(ILogger<MotionGrpcService> logger)
        : Viam.Service.Motion.V1.MotionService.MotionServiceBase, IComponentServiceBase
    {
        public static Resources.Service ServiceName => Resources.Service.MotionService;
        public static SubType SubType { get; } = MotionServiceClient.SubType;

        private static IMotionService Resource(ServerCallContext context) =>
            (IMotionService)context.UserState["resource"];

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

        public override Task<MoveResponse> Move(MoveRequest request, ServerCallContext context) =>
            Invoke(request, async () => new MoveResponse
            {
                Success = await Resource(context)
                    .Move(request.ComponentName, request.Destination, request.WorldState, request.Constraints,
                        request.Extra, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override Task<MoveOnMapResponse> MoveOnMap(MoveOnMapRequest request, ServerCallContext context) =>
            Invoke(request, async () => new MoveOnMapResponse
            {
                ExecutionId = await Resource(context)
                    .MoveOnMap(request.ComponentName, request.Destination, request.SlamServiceName,
                        request.MotionConfiguration, request.Obstacles.ToArray(), request.Extra,
                        context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override Task<MoveOnGlobeResponse> MoveOnGlobe(MoveOnGlobeRequest request,
            ServerCallContext context) =>
            Invoke(request, async () => new MoveOnGlobeResponse
            {
                ExecutionId = await Resource(context)
                    .MoveOnGlobe(request.ComponentName, request.Destination, request.MovementSensorName,
                        request.Obstacles.ToArray(), request.HasHeading ? request.Heading : null,
                        request.MotionConfiguration, request.BoundingRegions.ToArray(), request.Extra,
                        context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false)
            });

        [Obsolete("Deprecated in the API in favor of the robot service's GetPose")]
        public override Task<GetPoseResponse> GetPose(GetPoseRequest request, ServerCallContext context) =>
            Invoke(request, async () => new GetPoseResponse
            {
                Pose = await Resource(context)
                    .GetPose(request.ComponentName, request.DestinationFrame, request.SupplementalTransforms.ToArray(),
                        request.Extra, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override Task<StopPlanResponse> StopPlan(StopPlanRequest request, ServerCallContext context) =>
            Invoke(request, async () =>
            {
                await Resource(context)
                    .StopPlan(request.ComponentName, request.Extra, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false);
                return new StopPlanResponse();
            });

        public override Task<ListPlanStatusesResponse> ListPlanStatuses(ListPlanStatusesRequest request,
            ServerCallContext context) =>
            Invoke(request, async () => new ListPlanStatusesResponse
            {
                PlanStatusesWithIds =
                {
                    await Resource(context)
                        .ListPlanStatuses(request.OnlyActivePlans, request.Extra, context.GetTimeout(),
                            context.CancellationToken)
                        .ConfigureAwait(false)
                }
            });

        public override Task<GetPlanResponse> GetPlan(GetPlanRequest request, ServerCallContext context) =>
            Invoke(request, () => Resource(context)
                .GetPlan(request.ComponentName, request.LastPlanOnly,
                    request.HasExecutionId ? request.ExecutionId : null, request.Extra, context.GetTimeout(),
                    context.CancellationToken));
    }
}
