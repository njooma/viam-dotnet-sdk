using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf.WellKnownTypes;
using Viam.Common.V1;

namespace Viam.Core.Resources.Components.PoseTracker
{
    /// <summary>
    /// A device that tracks the poses of one or more bodies.
    /// </summary>
    public interface IPoseTracker : IComponentBase
    {
        /// <summary>
        /// Get the poses of the tracked bodies.
        /// </summary>
        /// <param name="bodyNames">The bodies to get poses for. Null or empty returns every available pose.</param>
        /// <param name="extra">Extra options to pass to the underlying RPC call.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The pose of each body, keyed by body name.</returns>
        ValueTask<IDictionary<string, PoseInFrame>> GetPoses(string[]? bodyNames = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get the geometries of the pose tracker in its current configuration, in its own reference frame.
        /// </summary>
        ValueTask<Geometry[]> GetGeometries(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// A client for a remote <see cref="IPoseTracker"/>.
    /// </summary>
    public interface IPoseTrackerClient : IPoseTracker;
}
