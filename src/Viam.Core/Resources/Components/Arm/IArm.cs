using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf.WellKnownTypes;
using Viam.Common.V1;
using Viam.Component.Arm.V1;

namespace Viam.Core.Resources.Components.Arm
{
    public interface IArm : IComponentBase
    {
        ValueTask<Pose> GetEndPosition(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        ValueTask MoveToPosition(Pose pose,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Move each joint of the arm to the given position.
        /// </summary>
        /// <param name="jointPositions">The joint positions: degrees for rotational joints, mm for translational ones.</param>
        /// <param name="extra">Extra options to pass to the underlying RPC call.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        ValueTask MoveToJointPositions(JointPositions jointPositions,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Move the arm through the given joint positions in order, obeying the limits in <paramref name="options"/>.
        /// </summary>
        /// <param name="positions">The waypoints to move through, in order.</param>
        /// <param name="options">Velocity and acceleration ceilings for the whole trajectory; null requests no limits.</param>
        /// <param name="extra">Extra options to pass to the underlying RPC call.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        ValueTask MoveThroughJointPositions(JointPositions[] positions,
            MoveOptions? options = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Move the arm through a time-parameterized stream of joint waypoints, observing its updates as it executes
        /// them.
        /// </summary>
        /// <remarks>
        /// Each list <paramref name="batches"/> yields is sent as one batch. The first point must have time zero and
        /// start from rest, and point times must strictly increase across the whole stream. A fault while the arm
        /// executes the trajectory ends the returned enumeration with an exception. Abandoning the enumeration aborts
        /// the motion.
        /// </remarks>
        /// <param name="batches">The trajectory, in batches of points.</param>
        /// <param name="extra">Extra options to pass to the underlying RPC call.</param>
        /// <param name="timeout">The timeout for the whole stream, if any.</param>
        /// <param name="cancellationToken">Aborts the motion.</param>
        /// <returns>The arm's updates, as they arrive.</returns>
        IAsyncEnumerable<MoveThroughJointPositionsStreamedResponse> MoveThroughJointPositionsStreamed(
            IAsyncEnumerable<IReadOnlyList<TrajectoryPoint>> batches,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        ValueTask<JointPositions> GetJointPositions(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        ValueTask Stop(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        ValueTask<bool> IsMoving(TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get the kinematics of the arm.
        /// </summary>
        /// <param name="includeCollisionMeshes">Include collision mesh bytes. Otherwise meshes carry only their path.</param>
        /// <param name="includeVisualMeshes">Include visual mesh bytes.</param>
        /// <param name="extra">Extra options to pass to the underlying RPC call.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        ValueTask<Kinematics> GetKinematics(bool includeCollisionMeshes = false,
            bool includeVisualMeshes = false,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get the kinematic model of the arm: its links, joints with their limits, output frames and properties.
        /// </summary>
        /// <exception cref="NotSupportedException">The arm provides only a kinematics file, not a model.</exception>
        async ValueTask<KinematicModel> GetKinematicModel(bool includeCollisionMeshes = false,
            bool includeVisualMeshes = false,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) =>
            (await GetKinematics(includeCollisionMeshes, includeVisualMeshes, extra, timeout, cancellationToken)
                .ConfigureAwait(false)).RequireModel(ResourceName.Name);

        ValueTask<Geometry[]> GetGeometries(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get the 3D models of the arm, keyed by name. An arm with no models returns an empty dictionary.
        /// </summary>
        ValueTask<IDictionary<string, Mesh>> Get3DModels(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Enter or exit manual mode, for an arm that supports it.
        /// </summary>
        /// <param name="manualMode">Whether to enter (true) or exit (false) manual mode.</param>
        /// <param name="enabledFor">How long to stay in manual mode, in seconds. 0 means no time limit.</param>
        /// <param name="extra">Extra options to pass to the underlying RPC call.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        ValueTask SetManualMode(bool manualMode,
            int enabledFor = 0,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get whether the arm is in manual mode.
        /// </summary>
        ValueTask<bool> GetManualMode(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get which optional features the arm supports.
        /// </summary>
        /// <returns>
        /// Whether the arm supports software-enabled manual mode, and whether it supports direct cartesian commands
        /// (<see cref="MoveToPosition"/>).
        /// </returns>
        ValueTask<(bool SupportsManualMode, bool SupportsCartesianCommands)> GetProperties(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);
    }

    public interface IArmClient : IArm;
}
