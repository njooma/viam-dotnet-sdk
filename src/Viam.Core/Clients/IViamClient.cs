using System;
using System.Threading;
using System.Threading.Tasks;
using Viam.Core.App;

namespace Viam.Core.Clients
{
    /// <summary>
    /// A connection to Viam's cloud APIs, from which the app, data, ML training, billing and provisioning clients are
    /// created, and through which machines can be connected to with the same credentials.
    /// </summary>
    public interface IViamClient : IAsyncDisposable
    {
        /// <summary>The client for the fleet management (app) API.</summary>
        public AppClient AppClient { get; }

        /// <summary>The client for the data management API.</summary>
        public DataClient DataClient { get; }

        /// <summary>The client for the ML training API.</summary>
        public MlTrainingClient MlTrainingClient { get; }

        /// <summary>The client for the billing API.</summary>
        public BillingClient BillingClient { get; }

        /// <summary>Create a new client for the fleet management (app) API.</summary>
        public AppClient CreateAppClient();

        /// <summary>Create a new client for the data management API.</summary>
        public DataClient CreateDataClient();

        /// <summary>Create a new client for the data sync API.</summary>
        public DataSyncClient CreateDataSyncClient();

        /// <summary>Create a new client for the ML training API.</summary>
        public MlTrainingClient CreateMlTrainingClient();

        /// <summary>Create a new client for the billing API.</summary>
        public BillingClient CreateBillingClient();

        /// <summary>Create a new client for the provisioning API over this connection.</summary>
        public ProvisioningClient CreateProvisioningClient();

        /// <summary>
        /// Connect to a machine with this client's credentials, by its address or by its ID. If both are given, the
        /// address is used. By ID, the address of the machine's main part is looked up through the app API.
        /// </summary>
        /// <param name="address">The address (FQDN) of the machine.</param>
        /// <param name="id">The ID of the machine.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <exception cref="ArgumentException">Neither an address nor an ID was given.</exception>
        /// <exception cref="InvalidOperationException">The machine has no main part.</exception>
        public ValueTask<IMachineClient> ConnectToMachine(string? address = null, string? id = null,
            CancellationToken cancellationToken = default);
    }
}
