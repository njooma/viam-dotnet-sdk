using Microsoft.Extensions.Logging;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Viam.App.Datasync.V1;
using Viam.App.V1;
using Viam.Core.App;

namespace Viam.Core.Clients
{
    public class ViamClientBase : IViamClient
    {
        private readonly ILoggerFactory _loggerFactory;
        protected readonly ILogger<ViamClientBase> Logger;
        private readonly ViamChannel _channel;
        private int _disposed;

        private readonly Lazy<AppClient> _appClient;
        private readonly Lazy<DataClient> _dataClient;
        private readonly Lazy<MlTrainingClient> _mlTrainingClient;
        private readonly Lazy<BillingClient> _billingClient;

        protected internal ViamClientBase(ILoggerFactory loggerFactory, ViamChannel channel)
        {
            _loggerFactory = loggerFactory;
            _channel = channel;
            Logger = loggerFactory.CreateLogger<ViamClientBase>();
            _appClient = new Lazy<AppClient>(CreateAppClient);
            _dataClient = new Lazy<DataClient>(CreateDataClient);
            _mlTrainingClient = new Lazy<MlTrainingClient>(CreateMlTrainingClient);
            _billingClient = new Lazy<BillingClient>(CreateBillingClient);
        }

        /// <inheritdoc />
        public AppClient AppClient => _appClient.Value;

        /// <inheritdoc />
        public DataClient DataClient => _dataClient.Value;

        /// <inheritdoc />
        public MlTrainingClient MlTrainingClient => _mlTrainingClient.Value;

        /// <inheritdoc />
        public BillingClient BillingClient => _billingClient.Value;

        /// <inheritdoc />
        public AppClient CreateAppClient() => new(new AppService.AppServiceClient(_channel));

        /// <inheritdoc />
        public DataClient CreateDataClient() =>
            new(_loggerFactory.CreateLogger<DataClient>(), _channel.CreateCallInvoker());

        /// <inheritdoc />
        public DataSyncClient CreateDataSyncClient() =>
            new(_loggerFactory.CreateLogger<DataSyncClient>(), new DataSyncService.DataSyncServiceClient(_channel));

        /// <inheritdoc />
        public MlTrainingClient CreateMlTrainingClient() =>
            new(_loggerFactory.CreateLogger<MlTrainingClient>(), _channel.CreateCallInvoker());

        /// <inheritdoc />
        public BillingClient CreateBillingClient() =>
            new(_loggerFactory.CreateLogger<BillingClient>(), _channel.CreateCallInvoker());

        /// <inheritdoc />
        public ProvisioningClient CreateProvisioningClient() =>
            new(_loggerFactory.CreateLogger<ProvisioningClient>(), _channel.CreateCallInvoker());

        /// <inheritdoc />
        public async ValueTask<IMachineClient> ConnectToMachine(string? address = null, string? id = null,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(address))
            {
                if (string.IsNullOrWhiteSpace(id))
                    throw new ArgumentException("Either a machine address or ID must be provided");
                address = await GetMainPartAddress(id, cancellationToken).ConfigureAwait(false);
            }

            Logger.LogDebug("Connecting to machine at {Address}", address);
            return await DialMachine(address, cancellationToken).ConfigureAwait(false);
        }

        private async ValueTask<string> GetMainPartAddress(string machineId, CancellationToken cancellationToken)
        {
            var response = await new AppService.AppServiceClient(_channel)
                .GetRobotPartsAsync(new GetRobotPartsRequest { RobotId = machineId },
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            var mainPart = response.Parts.FirstOrDefault(p => p.MainPart)
                           ?? throw new InvalidOperationException($"Machine {machineId} has no main part");
            return mainPart.Fqdn;
        }

        /// <summary>
        /// Dial the machine at <paramref name="address"/> with this client's credentials. Clients that know how to
        /// dial machines override this; the base implementation cannot.
        /// </summary>
        protected virtual ValueTask<IMachineClient> DialMachine(string address, CancellationToken cancellationToken) =>
            throw new NotSupportedException($"{GetType().Name} cannot dial machines");

        /// <summary>
        /// Close the connection to Viam. The logger factory passed in is owned by the caller and is not disposed.
        /// </summary>
        public ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 1)
                return ValueTask.CompletedTask;

            _channel.Dispose();
            GC.SuppressFinalize(this);
            return ValueTask.CompletedTask;
        }
    }
}
