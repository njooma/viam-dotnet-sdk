using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf.WellKnownTypes;
using Viam.Common.V1;
using Viam.Api;

namespace Viam.Core.Resources.Components.Gantry
{
    public interface IGantry : IComponentBase
    {
        ValueTask<double[]> GetPosition(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        ValueTask MoveToPosition(double[] positions,
            double[] speeds,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        ValueTask Home(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        ValueTask<double[]> GetLengths(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        ValueTask Stop(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        ValueTask<bool> IsMoving(TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get the kinematics of the gantry. Gantrys that don't provide kinematics throw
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
            throw new NotSupportedException($"gantry {ResourceName.Name} does not support GetKinematics");

        /// <summary>
        /// Get the kinematic model of the gantry: its links, joints with their limits, output frames and properties.
        /// </summary>
        /// <exception cref="NotSupportedException">The gantry provides only a kinematics file, not a model.</exception>
        async ValueTask<KinematicModel> GetKinematicModel(bool includeCollisionMeshes = false,
            bool includeVisualMeshes = false,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) =>
            (await GetKinematics(includeCollisionMeshes, includeVisualMeshes, extra, timeout, cancellationToken)
                .ConfigureAwait(false)).RequireModel(ResourceName.Name);

        ValueTask<Geometry[]> GetGeometries(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);
    }

    public interface IGantryClient : IGantry;
}