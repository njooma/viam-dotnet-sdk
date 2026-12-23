using System;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf.WellKnownTypes;
using Viam.Api;
using Viam.Common.V1;

namespace Viam.Core.Resources.Components.Gripper
{
    public interface IGripper : IComponentBase
    {
        ValueTask Open(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Close the gripper until it grabs something or closes fully.
        /// </summary>
        /// <returns>Whether the gripper grabbed something.</returns>
        ValueTask<bool> Grab(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get whether the gripper is holding something.
        /// </summary>
        /// <returns>Whether it is holding something, and any other information the gripper reports (e.g. a
        /// confidence or pressure).</returns>
        ValueTask<(bool IsHoldingSomething, Struct? Meta)> IsHoldingSomething(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        ValueTask Stop(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        ValueTask<bool> IsMoving(TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get the current input values of the gripper, as used by the motion planner.
        /// </summary>
        ValueTask<double[]> GetCurrentInputs(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Move the gripper to the given input values, as used by the motion planner.
        /// </summary>
        ValueTask GoToInputs(double[] values,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get the kinematics of the gripper. Grippers that don't provide kinematics throw
        /// <see cref="NotSupportedException"/>.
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
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException($"gripper {ResourceName.Name} does not support GetKinematics");

        /// <summary>
        /// Get the kinematic model of the gripper: its links, joints with their limits, output frames and properties.
        /// </summary>
        /// <exception cref="NotSupportedException">The gripper provides only a kinematics file, not a model.</exception>
        async ValueTask<KinematicModel> GetKinematicModel(bool includeCollisionMeshes = false,
            bool includeVisualMeshes = false,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) =>
            (await GetKinematics(includeCollisionMeshes, includeVisualMeshes, extra, timeout, cancellationToken)
                .ConfigureAwait(false)).RequireModel(ResourceName.Name);

        /// <summary>
        /// Get the geometries of the gripper in its current configuration, in its own reference frame.
        /// </summary>
        ValueTask<Geometry[]> GetGeometries(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);
    }

    public interface IGripperClient : IGripper;
}