using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf.WellKnownTypes;
using Microsoft.Extensions.Logging;
using Viam.Api;
using Viam.Api.Resources;
using Viam.Common.V1;
using Viam.Core.Clients;
using Viam.Core.Logging;
using Viam.Core.Utils;
using Viam.Service.Motion.V1;

namespace Viam.Core.Resources.Services.MotionService
{
    /// <summary>
    /// A client for a motion service on a machine.
    /// </summary>
    public class MotionServiceClient(ViamResourceName resourceName, ViamChannel channel, ILogger<MotionServiceClient> logger)
        : ServiceBase<MotionServiceClient, Viam.Service.Motion.V1.MotionService.MotionServiceClient>(resourceName,
              new Viam.Service.Motion.V1.MotionService.MotionServiceClient(channel), logger),
          IMotionServiceClient, IServiceClient<IMotionServiceClient>
    {
        /// <summary>
        /// The motion service API, <c>rdk:service:motion</c>.
        /// </summary>
        public static SubType SubType = SubType.Motion;

        /// <inheritdoc />
        public override DateTime? LastReconfigured => null;

        /// <inheritdoc />
        public override async ValueTask<Struct> GetStatus(TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                var res = await Client.GetStatusAsync(new GetStatusRequest() { Name = Name },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res.Result);
                return res.Result;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <summary>
        /// Get a client for the motion service with the given name on a machine.
        /// </summary>
        public static async Task<IMotionServiceClient> FromMachine(IMachineClient client,
            string name,
            TimeSpan? timeout = null,
            CancellationToken token = default)
        {
            var resourceName = new ViamResourceName(SubType, name);
            return await client.GetComponent<IMotionServiceClient>(resourceName, timeout, token);
        }

        /// <summary>
        /// Get the motion service with the given name from a modular resource's dependencies.
        /// </summary>
        public static IMotionServiceClient FromDependencies(Dependencies dependencies, string name)
        {
            var resourceName = new ViamResourceName(SubType, name);
            if (!dependencies.TryGetValue(resourceName, out var resource))
            {
                throw new ArgumentException($"Dependency {resourceName} not found");
            }

            if (resource is not IMotionServiceClient client)
            {
                throw new ArgumentException($"Dependency {resourceName} is not a {nameof(IMotionServiceClient)}");
            }

            return client;
        }

        /// <inheritdoc />
        public async ValueTask<Struct?> DoCommand(Struct command,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, command]);
                var res = await Client.DoCommandAsync(new DoCommandRequest() { Name = Name, Command = command },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res?.Result);
                return res?.Result;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc />
        public async Task<bool> Move(string componentName,
            PoseInFrame destination,
            WorldState? worldState = null,
            Constraints? constraints = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, componentName, destination]);
                var res = await Client.MoveAsync(new MoveRequest()
                        {
                            Name = Name,
                            ComponentName = componentName,
                            Destination = destination,
                            WorldState = worldState,
                            Constraints = constraints,
                            Extra = extra
                        },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res.Success);
                return res.Success;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc />
        public async Task<string> MoveOnMap(string componentName,
            Pose destination,
            string slamServiceName,
            MotionConfiguration? configuration = null,
            Geometry[]? obstacles = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, componentName, destination, slamServiceName]);
                var request = new MoveOnMapRequest()
                {
                    Name = Name,
                    ComponentName = componentName,
                    Destination = destination,
                    SlamServiceName = slamServiceName,
                    MotionConfiguration = configuration,
                    Extra = extra
                };
                if (obstacles != null)
                    request.Obstacles.AddRange(obstacles);

                var res = await Client.MoveOnMapAsync(request,
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res.ExecutionId);
                return res.ExecutionId;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc />
        public async Task<string> MoveOnGlobe(string componentName,
            GeoPoint destination,
            string movementSensorName,
            GeoGeometry[]? obstacles = null,
            double? heading = null,
            MotionConfiguration? configuration = null,
            GeoGeometry[]? boundingRegions = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, componentName, destination, movementSensorName]);
                var request = new MoveOnGlobeRequest()
                {
                    Name = Name,
                    ComponentName = componentName,
                    Destination = destination,
                    MovementSensorName = movementSensorName,
                    MotionConfiguration = configuration,
                    Extra = extra
                };
                if (heading.HasValue)
                    request.Heading = heading.Value;
                if (obstacles != null)
                    request.Obstacles.AddRange(obstacles);
                if (boundingRegions != null)
                    request.BoundingRegions.AddRange(boundingRegions);

                var res = await Client.MoveOnGlobeAsync(request,
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res.ExecutionId);
                return res.ExecutionId;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc />
        [Obsolete("Deprecated in the API in favor of the robot service's GetPose")]
        public async Task<PoseInFrame> GetPose(string componentName,
            string destinationFrame,
            Transform[]? supplementalTransforms = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, componentName, destinationFrame]);
                var request = new GetPoseRequest()
                {
                    Name = Name,
                    ComponentName = componentName,
                    DestinationFrame = destinationFrame,
                    Extra = extra
                };
                if (supplementalTransforms != null)
                    request.SupplementalTransforms.AddRange(supplementalTransforms);

                var res = await Client.GetPoseAsync(request,
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res.Pose);
                return res.Pose;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc />
        public async Task StopPlan(string componentName,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, componentName]);
                await Client.StopPlanAsync(
                        new StopPlanRequest() { Name = Name, ComponentName = componentName, Extra = extra },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess();
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc />
        public async Task<PlanStatusWithID[]> ListPlanStatuses(bool onlyActivePlans = false,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, onlyActivePlans]);
                var res = await Client.ListPlanStatusesAsync(
                        new ListPlanStatusesRequest() { Name = Name, OnlyActivePlans = onlyActivePlans, Extra = extra },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res.PlanStatusesWithIds);
                return res.PlanStatusesWithIds.ToArray();
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc />
        public async Task<GetPlanResponse> GetPlan(string componentName,
            bool lastPlanOnly = false,
            string? executionId = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, componentName, lastPlanOnly, executionId]);
                var request = new GetPlanRequest()
                {
                    Name = Name,
                    ComponentName = componentName,
                    LastPlanOnly = lastPlanOnly,
                    Extra = extra
                };
                if (executionId != null)
                    request.ExecutionId = executionId;

                var res = await Client.GetPlanAsync(request,
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res);
                return res;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }
    }
}
