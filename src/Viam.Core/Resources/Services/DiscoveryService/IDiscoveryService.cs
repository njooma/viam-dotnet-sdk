using System;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf.WellKnownTypes;
using Viam.App.V1;

namespace Viam.Core.Resources.Services.DiscoveryService
{
    /// <summary>
    /// The discovery service finds resources that a machine could use and returns their configurations.
    /// </summary>
    public interface IDiscoveryService : IServiceBase
    {
        /// <summary>
        /// Send or receive model-specific commands.
        /// </summary>
        ValueTask<Struct?> DoCommand(Struct command,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Discover resources and get configurations that can be added to a machine to use them.
        /// </summary>
        /// <param name="extra">Extra options to pass to the underlying RPC call.</param>
        /// <param name="timeout">An optional timeout for the call.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The configurations of the discovered resources.</returns>
        Task<ComponentConfig[]> DiscoverResources(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// A client for a discovery service on a machine.
    /// </summary>
    public interface IDiscoveryServiceClient : IDiscoveryService;
}
