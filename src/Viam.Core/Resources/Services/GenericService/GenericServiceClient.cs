using System;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf.WellKnownTypes;
using Microsoft.Extensions.Logging;
using Viam.Api;
using Viam.Api.Resources;
using Viam.Common.V1;
using Viam.Core.Clients;
using Viam.Core.Logging;
using Viam.Core.Utils;

namespace Viam.Core.Resources.Services.GenericService
{
    /// <summary>
    /// A client for a generic service on a machine.
    /// </summary>
    public class GenericServiceClient(ViamResourceName resourceName, ViamChannel channel, ILogger<GenericServiceClient> logger) :
        ServiceBase<GenericServiceClient, Viam.Service.Generic.V1.GenericService.GenericServiceClient>(resourceName, new Viam.Service.Generic.V1.GenericService.GenericServiceClient(channel), logger),
        IGenericServiceClient, IServiceClient<IGenericServiceClient>
    {
        /// <summary>
        /// The generic service API, <c>rdk:service:generic</c>.
        /// </summary>
        public static SubType SubType = SubType.FromRdkService("generic");

        public override DateTime? LastReconfigured { get; }

        public override async ValueTask<global::Google.Protobuf.WellKnownTypes.Struct> GetStatus(TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                var res = await Client.GetStatusAsync(new global::Viam.Common.V1.GetStatusRequest() { Name = Name },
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
        /// Get the client for a generic service on a machine.
        /// </summary>
        public static async Task<IGenericServiceClient> FromMachine(
            IMachineClient client,
            string name,
            TimeSpan? timeout = null,
            CancellationToken token = default)
        {
            var resourceName = new ViamResourceName(SubType, name);
            return await client.GetComponent<IGenericServiceClient>(resourceName, timeout, token);
        }

        /// <summary>
        /// Get a generic service from a module resource's dependencies.
        /// </summary>
        public static IGenericServiceClient FromDependencies(Dependencies dependencies, string name)
        {
            var resourceName = new ViamResourceName(SubType, name);
            if (!dependencies.TryGetValue(resourceName, out var resource))
            {
                throw new ArgumentException($"Dependency {resourceName} not found");
            }
            if (resource is not IGenericServiceClient client)
            {
                throw new ArgumentException($"Dependency {resourceName} is not a {nameof(IGenericServiceClient)}");
            }
            return client;
        }

        public async ValueTask<Struct?> DoCommand(Struct command,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, command]);
                var res = await Client.DoCommandAsync(
                        new DoCommandRequest() { Name = Name, Command = command },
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
    }
}
