using Grpc.Core;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Viam.Common.V1;
using Viam.Component.Arm.V1;
using Viam.Api.Resources;
using Viam.Core.Logging;
using Viam.Core.Utils;
using ArmGetPropertiesRequest = Viam.Component.Arm.V1.GetPropertiesRequest;
using ArmGetPropertiesResponse = Viam.Component.Arm.V1.GetPropertiesResponse;

namespace Viam.Core.Resources.Components.Arm
{
    internal class ArmService(ILogger<ArmService> logger) : Component.Arm.V1.ArmService.ArmServiceBase, IComponentServiceBase
    {
        public static Service ServiceName => Service.ArmService;
        public static SubType SubType { get; } = SubType.Arm;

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
                var resource = (IArm)context.UserState["resource"];
                var res = await resource.DoCommand(request.Command,
                        context.GetTimeout(),
                        context.CancellationToken)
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

        public override async Task<GetEndPositionResponse> GetEndPosition(GetEndPositionRequest request,
            ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IArm)context.UserState["resource"];
                var pose = await resource
                    .GetEndPosition(request.Extra,
                        context.GetTimeout(),
                        context.CancellationToken)
                    .ConfigureAwait(false);
                var response = new GetEndPositionResponse() { Pose = pose };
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
                var resource = (IArm)context.UserState["resource"];
                var geometries = await resource
                    .GetGeometries(request.Extra,
                        context.GetTimeout(),
                        context.CancellationToken)
                    .ConfigureAwait(false);
                var response = new GetGeometriesResponse() { Geometries = { geometries } };
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<GetJointPositionsResponse> GetJointPositions(GetJointPositionsRequest request,
            ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IArm)context.UserState["resource"];
                var jointPositions = await resource
                    .GetJointPositions(request.Extra,
                        context.GetTimeout(),
                        context.CancellationToken)
                    .ConfigureAwait(false);
                var response = new GetJointPositionsResponse() { Positions = jointPositions };
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<GetKinematicsResponse> GetKinematics(GetKinematicsRequest request,
            ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IArm)context.UserState["resource"];
                var kinematics = await resource.GetKinematics(request.IncludeCollisionMeshes,
                    request.IncludeVisualMeshes, request.Extra, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false);
                var response = kinematics.ToProto();
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<IsMovingResponse> IsMoving(IsMovingRequest request, ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IArm)context.UserState["resource"];
                var isMoving = await resource.IsMoving(context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false);
                var response = new IsMovingResponse() { IsMoving = isMoving };
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<MoveToJointPositionsResponse> MoveToJointPositions(
            MoveToJointPositionsRequest request, ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IArm)context.UserState["resource"];
                await resource.MoveToJointPositions(request.Positions, request.Extra,
                    context.GetTimeout(), context.CancellationToken).ConfigureAwait(false);
                var response = new MoveToJointPositionsResponse();
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<MoveToPositionResponse> MoveToPosition(MoveToPositionRequest request,
            ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IArm)context.UserState["resource"];
                await resource.MoveToPosition(request.To, request.Extra,
                    context.GetTimeout(), context.CancellationToken).ConfigureAwait(false);
                var response = new MoveToPositionResponse();
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<StopResponse> Stop(StopRequest request, ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IArm)context.UserState["resource"];
                await resource.Stop(request.Extra, context.GetTimeout(),
                    context.CancellationToken).ConfigureAwait(false);
                var response = new StopResponse();
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }
        public override async Task<MoveThroughJointPositionsResponse> MoveThroughJointPositions(MoveThroughJointPositionsRequest request, ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IArm)context.UserState["resource"];
                await resource.MoveThroughJointPositions(request.Positions.ToArray(), request.Options, request.Extra,
                        context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false);
                var response = new MoveThroughJointPositionsResponse();
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task MoveThroughJointPositionsStreamed(
            IAsyncStreamReader<MoveThroughJointPositionsStreamedRequest> requestStream,
            IServerStreamWriter<MoveThroughJointPositionsStreamedResponse> responseStream,
            ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart();
                // The stream opens with exactly one init, which carries the sticky extra arguments. The name sits at
                // the top level of the request rather than inside the init.
                if (!await requestStream.MoveNext(context.CancellationToken).ConfigureAwait(false))
                    throw new ArgumentException("stream closed before init message");
                var first = requestStream.Current;
                if (first.MessageCase != MoveThroughJointPositionsStreamedRequest.MessageOneofCase.Init)
                    throw new ArgumentException("first message must be init");

                var resource = (IArm)context.UserState["resource"];
                var updates = resource.MoveThroughJointPositionsStreamed(
                    ReadBatches(requestStream, context.CancellationToken), first.Init.Extra, context.GetTimeout(),
                    context.CancellationToken);
                await foreach (var update in updates.WithCancellation(context.CancellationToken).ConfigureAwait(false))
                    await responseStream.WriteAsync(update, context.CancellationToken).ConfigureAwait(false);
                logger.LogMethodInvocationSuccess();
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <summary>
        /// Turn the rest of the request stream into the batches the arm consumes, validating each point as it
        /// arrives, so every arm gets the same contract enforcement. An empty batch is skipped; a second init, or any
        /// message that is not a batch, ends the stream with an error.
        /// </summary>
        private static async IAsyncEnumerable<IReadOnlyList<TrajectoryPoint>> ReadBatches(
            IAsyncStreamReader<MoveThroughJointPositionsStreamedRequest> requestStream,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            var validator = new TrajectoryStreamValidator();
            await foreach (var request in requestStream.ReadAll(cancellationToken).ConfigureAwait(false))
            {
                if (request.MessageCase == MoveThroughJointPositionsStreamedRequest.MessageOneofCase.Init)
                    throw new ArgumentException("init may only appear as the first message");
                if (request.MessageCase != MoveThroughJointPositionsStreamedRequest.MessageOneofCase.Batch)
                    throw new ArgumentException("expected a trajectory batch");
                foreach (var point in request.Batch.Points)
                    validator.Check(point);
                if (request.Batch.Points.Count > 0)
                    yield return request.Batch.Points.ToArray();
            }
        }

        public override async Task<Get3DModelsResponse> Get3DModels(Get3DModelsRequest request, ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IArm)context.UserState["resource"];
                var models = await resource.Get3DModels(request.Extra, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false);
                var response = new Get3DModelsResponse();
                response.Models.Add(models);
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<SetManualModeResponse> SetManualMode(SetManualModeRequest request, ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IArm)context.UserState["resource"];
                await resource.SetManualMode(request.ManualMode, request.EnabledFor, request.Extra, context.GetTimeout(),
                        context.CancellationToken)
                    .ConfigureAwait(false);
                var response = new SetManualModeResponse();
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<GetManualModeResponse> GetManualMode(GetManualModeRequest request, ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IArm)context.UserState["resource"];
                var manualMode = await resource.GetManualMode(request.Extra, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false);
                var response = new GetManualModeResponse() { ManualMode = manualMode };
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<ArmGetPropertiesResponse> GetProperties(ArmGetPropertiesRequest request, ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IArm)context.UserState["resource"];
                var (manualMode, cartesianCommands) = await resource.GetProperties(request.Extra, context.GetTimeout(),
                        context.CancellationToken)
                    .ConfigureAwait(false);
                var response = new ArmGetPropertiesResponse()
                {
                    SupportManualMode = manualMode,
                    SupportCartesianCommands = cartesianCommands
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
    }
}