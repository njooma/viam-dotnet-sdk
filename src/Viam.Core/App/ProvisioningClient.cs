using Grpc.Core;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Viam.Api;
using Viam.Provisioning.V1;
using CloudConfig = Viam.Provisioning.V1.CloudConfig;

namespace Viam.Core.App
{
    /// <summary>
    /// A client for the provisioning API, which viam-agent serves to set up a smart machine: its network and its
    /// cloud credentials.
    /// </summary>
    public sealed class ProvisioningClient(ILogger<ProvisioningClient> logger,
        ProvisioningService.ProvisioningServiceClient client)
    {
        /// <summary>Create a provisioning client that makes its calls with <paramref name="callInvoker"/>.</summary>
        public ProvisioningClient(ILogger<ProvisioningClient> logger, CallInvoker callInvoker)
            : this(logger, new ProvisioningService.ProvisioningServiceClient(callInvoker))
        {
        }

        /// <summary>Get the networks visible to the smart machine.</summary>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask<IReadOnlyList<NetworkInfo>> GetNetworkList(TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var response = await client.GetNetworkListAsync(new GetNetworkListRequest(),
                    deadline: timeout.ToDeadline(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return response.Networks.ToList();
        }

        /// <summary>Get the status of the smart machine.</summary>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask<GetSmartMachineStatusResponse> GetSmartMachineStatus(TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            return await client.GetSmartMachineStatusAsync(new GetSmartMachineStatusRequest(),
                    deadline: timeout.ToDeadline(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        /// <summary>Set the credentials of the network the smart machine should connect to.</summary>
        /// <param name="networkType">The type of the network, for example "wifi".</param>
        /// <param name="ssid">The SSID of the network.</param>
        /// <param name="psk">The passkey of the network.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask SetNetworkCredentials(string networkType,
            string ssid,
            string psk,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            logger.LogDebug("Setting {NetworkType} credentials for network {Ssid}", networkType, ssid);
            await client.SetNetworkCredentialsAsync(
                    new SetNetworkCredentialsRequest { Type = networkType, Ssid = ssid, Psk = psk },
                    deadline: timeout.ToDeadline(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        /// <summary>Set the cloud credentials the smart machine uses to connect to Viam.</summary>
        /// <param name="cloudConfig">The machine's cloud configuration; none if null.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask SetSmartMachineCredentials(CloudConfig? cloudConfig = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            await client.SetSmartMachineCredentialsAsync(new SetSmartMachineCredentialsRequest { Cloud = cloudConfig },
                    deadline: timeout.ToDeadline(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }
    }
}
