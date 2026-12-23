using System;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf.WellKnownTypes;
using Viam.Common.V1;
using Viam.Service.Motion.V1;

namespace Viam.Core.Resources.Services.MotionService
{
    /// <summary>
    /// The motion service coordinates motion planning across all of the components of a machine.
    /// </summary>
    public interface IMotionService : IServiceBase
    {
        /// <summary>
        /// Send or receive model-specific commands.
        /// </summary>
        ValueTask<Struct?> DoCommand(Struct command,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Plan and execute a movement of a component (or frame) to a destination.
        /// </summary>
        /// <param name="componentName">The name of the component or frame to move.</param>
        /// <param name="destination">Where to move the component to.</param>
        /// <param name="worldState">Obstacles and transforms to take into account when planning.</param>
        /// <param name="constraints">Constraints to apply to how the component moves.</param>
        /// <param name="extra">Extra options to pass to the underlying RPC call.</param>
        /// <param name="timeout">An optional timeout for the call.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>Whether the move succeeded.</returns>
        Task<bool> Move(string componentName,
            PoseInFrame destination,
            WorldState? worldState = null,
            Constraints? constraints = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Move a base component to a destination pose on a SLAM map. The call returns once the plan starts executing.
        /// </summary>
        /// <param name="componentName">The name of the base to move.</param>
        /// <param name="destination">The destination pose on the SLAM map.</param>
        /// <param name="slamServiceName">The name of the SLAM service that provides the map.</param>
        /// <param name="configuration">Optional obstacle detection, polling, and speed settings.</param>
        /// <param name="obstacles">Obstacles, in the SLAM frame, to avoid in addition to those on the map.</param>
        /// <param name="extra">Extra options to pass to the underlying RPC call.</param>
        /// <param name="timeout">An optional timeout for the call.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The execution ID of the plan.</returns>
        Task<string> MoveOnMap(string componentName,
            Pose destination,
            string slamServiceName,
            MotionConfiguration? configuration = null,
            Geometry[]? obstacles = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Move a base component to a destination GPS point. The call returns once the plan starts executing.
        /// </summary>
        /// <param name="componentName">The name of the base to move.</param>
        /// <param name="destination">The destination GPS point.</param>
        /// <param name="movementSensorName">The name of the movement sensor that reports the base's position.</param>
        /// <param name="obstacles">Geographic obstacles to avoid.</param>
        /// <param name="heading">The compass heading, in degrees, to reach the destination with.</param>
        /// <param name="configuration">Optional obstacle detection, polling, and speed settings.</param>
        /// <param name="boundingRegions">Regions the base must stay within.</param>
        /// <param name="extra">Extra options to pass to the underlying RPC call.</param>
        /// <param name="timeout">An optional timeout for the call.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The execution ID of the plan.</returns>
        Task<string> MoveOnGlobe(string componentName,
            GeoPoint destination,
            string movementSensorName,
            GeoGeometry[]? obstacles = null,
            double? heading = null,
            MotionConfiguration? configuration = null,
            GeoGeometry[]? boundingRegions = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get the pose of a component (or frame) relative to a destination frame.
        /// </summary>
        /// <param name="componentName">The name of the component or frame.</param>
        /// <param name="destinationFrame">The frame to express the pose in.</param>
        /// <param name="supplementalTransforms">Transforms to add to the frame system for this call.</param>
        /// <param name="extra">Extra options to pass to the underlying RPC call.</param>
        /// <param name="timeout">An optional timeout for the call.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        [Obsolete("Deprecated in the API in favor of the robot service's GetPose")]
        Task<PoseInFrame> GetPose(string componentName,
            string destinationFrame,
            Transform[]? supplementalTransforms = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Stop the component's currently executing plan, if any.
        /// </summary>
        /// <param name="componentName">The name of the component whose plan to stop.</param>
        /// <param name="extra">Extra options to pass to the underlying RPC call.</param>
        /// <param name="timeout">An optional timeout for the call.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        Task StopPlan(string componentName,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// List the statuses of plans that are executing, or that changed state in the last 24 hours.
        /// </summary>
        /// <param name="onlyActivePlans">Only list plans that are still executing.</param>
        /// <param name="extra">Extra options to pass to the underlying RPC call.</param>
        /// <param name="timeout">An optional timeout for the call.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        Task<PlanStatusWithID[]> ListPlanStatuses(bool onlyActivePlans = false,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get a component's plan, its status history and its replan history.
        /// </summary>
        /// <param name="componentName">The name of the component the plan is for.</param>
        /// <param name="lastPlanOnly">Only return the last plan of the execution, without the replan history.</param>
        /// <param name="executionId">The execution to get the plan of. Defaults to the most recent execution.</param>
        /// <param name="extra">Extra options to pass to the underlying RPC call.</param>
        /// <param name="timeout">An optional timeout for the call.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        Task<GetPlanResponse> GetPlan(string componentName,
            bool lastPlanOnly = false,
            string? executionId = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// A client for a motion service on a machine.
    /// </summary>
    public interface IMotionServiceClient : IMotionService;
}
