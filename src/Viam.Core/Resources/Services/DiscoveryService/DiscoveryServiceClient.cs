using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf.WellKnownTypes;
using Microsoft.Extensions.Logging;
using Viam.Api;
using Viam.Api.Resources;
using Viam.App.V1;
using Viam.Core.Clients;
using Viam.Core.Logging;
using Viam.Core.Utils;
using Viam.Service.Discovery.V1;
using DoCommandRequest = Viam.Common.V1.DoCommandRequest;
using GetStatusRequest = Viam.Common.V1.GetStatusRequest;

namespace Viam.Core.Resources.Services.DiscoveryService
{
    /// <summary>
    /// A client for a discovery service on a machine.
    /// </summary>
    public class DiscoveryServiceClient(
        ViamResourceName resourceName,
        ViamChannel channel,
        ILogger<DiscoveryServiceClient> logger)
        : ServiceBase<DiscoveryServiceClient, Viam.Service.Discovery.V1.DiscoveryService.DiscoveryServiceClient>(
              resourceName, new Viam.Service.Discovery.V1.DiscoveryService.DiscoveryServiceClient(channel), logger),
          IDiscoveryServiceClient, IServiceClient<IDiscoveryServiceClient>
    {
        /// <summary>
        /// The discovery service API, <c>rdk:service:discovery</c>.
        /// </summary>
        public static SubType SubType = SubType.Discovery;

        /// <inheritdoc />
        public override DateTime? LastReconfigured => null;

        /// <inheritdoc />
        public override async ValueTask<Struct> GetStatus(TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                var res = await Client.GetStatusAsync(new GetStatusRequest() { Name = Name },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res.Result);
                return res.Result;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <summary>
        /// Get a client for the discovery service with the given name on a machine.
        /// </summary>
        public static async Task<IDiscoveryServiceClient> FromMachine(IMachineClient client,
            string name,
            TimeSpan? timeout = null,
            CancellationToken token = default)
        {
            var resourceName = new ViamResourceName(SubType, name);
            return await client.GetComponent<IDiscoveryServiceClient>(resourceName, timeout, token);
        }

        /// <summary>
        /// Get the discovery service with the given name from a modular resource's dependencies.
        /// </summary>
        public static IDiscoveryServiceClient FromDependencies(Dependencies dependencies, string name)
        {
            var resourceName = new ViamResourceName(SubType, name);
            if (!dependencies.TryGetValue(resourceName, out var resource))
            {
                throw new ArgumentException($"Dependency {resourceName} not found");
            }

            if (resource is not IDiscoveryServiceClient client)
            {
                throw new ArgumentException($"Dependency {resourceName} is not a {nameof(IDiscoveryServiceClient)}");
            }

            return client;
        }

        /// <inheritdoc />
        public async ValueTask<Struct?> DoCommand(Struct command,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, command]);
                var res = await Client.DoCommandAsync(new DoCommandRequest() { Name = Name, Command = command },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res?.Result);
                return res?.Result;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc />
        public async Task<ComponentConfig[]> DiscoverResources(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                var res = await Client.DiscoverResourcesAsync(
                        new DiscoverResourcesRequest() { Name = Name, Extra = extra },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res.Discoveries);
                return res.Discoveries.ToArray();
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }
    }
}
