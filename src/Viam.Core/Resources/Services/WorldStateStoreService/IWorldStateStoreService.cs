using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Viam.Common.V1;
using Viam.Service.Worldstatestore.V1;

namespace Viam.Core.Resources.Services.WorldStateStoreService
{
    /// <summary>
    /// The world state store service stores and streams the transforms that make up a machine's world state, for
    /// example for visualization.
    /// </summary>
    public interface IWorldStateStoreService : IServiceBase
    {
        /// <summary>
        /// Send or receive model-specific commands.
        /// </summary>
        ValueTask<Struct?> DoCommand(Struct command,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// List the UUIDs of all the transforms in the store.
        /// </summary>
        /// <param name="extra">Extra options to pass to the underlying RPC call.</param>
        /// <param name="timeout">An optional timeout for the call.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        Task<ByteString[]> ListUUIDs(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get the transform with the given UUID.
        /// </summary>
        /// <param name="uuid">The UUID of the transform, as returned by <see cref="ListUUIDs"/>.</param>
        /// <param name="extra">Extra options to pass to the underlying RPC call.</param>
        /// <param name="timeout">An optional timeout for the call.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        Task<Transform> GetTransform(ByteString uuid,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Stream the transforms that are added, removed or updated in the store. The stream runs until it is
        /// cancelled, it times out, or the service ends it.
        /// </summary>
        /// <param name="extra">Extra options to pass to the underlying RPC call.</param>
        /// <param name="timeout">An optional timeout for the whole stream.</param>
        /// <param name="cancellationToken">Cancels the stream.</param>
        IAsyncEnumerable<StreamTransformChangesResponse> StreamTransformChanges(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// A client for a world state store service on a machine.
    /// </summary>
    public interface IWorldStateStoreServiceClient : IWorldStateStoreService;
}
