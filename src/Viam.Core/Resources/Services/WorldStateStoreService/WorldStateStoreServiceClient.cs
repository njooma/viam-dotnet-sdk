using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Microsoft.Extensions.Logging;
using Viam.Api;
using Viam.Api.Resources;
using Viam.Common.V1;
using Viam.Core.Clients;
using Viam.Core.Logging;
using Viam.Core.Utils;
using Viam.Service.Worldstatestore.V1;

namespace Viam.Core.Resources.Services.WorldStateStoreService
{
    /// <summary>
    /// A client for a world state store service on a machine.
    /// </summary>
    public class WorldStateStoreServiceClient(
        ViamResourceName resourceName,
        ViamChannel channel,
        ILogger<WorldStateStoreServiceClient> logger)
        : ServiceBase<WorldStateStoreServiceClient,
              Viam.Service.Worldstatestore.V1.WorldStateStoreService.WorldStateStoreServiceClient>(resourceName,
              new Viam.Service.Worldstatestore.V1.WorldStateStoreService.WorldStateStoreServiceClient(channel), logger),
          IWorldStateStoreServiceClient, IServiceClient<IWorldStateStoreServiceClient>
    {
        /// <summary>
        /// The world state store service API, <c>rdk:service:world_state_store</c>.
        /// </summary>
        public static SubType SubType = SubType.WorldStateStore;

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
        /// Get a client for the world state store service with the given name on a machine.
        /// </summary>
        public static async Task<IWorldStateStoreServiceClient> FromMachine(IMachineClient client,
            string name,
            TimeSpan? timeout = null,
            CancellationToken token = default)
        {
            var resourceName = new ViamResourceName(SubType, name);
            return await client.GetComponent<IWorldStateStoreServiceClient>(resourceName, timeout, token);
        }

        /// <summary>
        /// Get the world state store service with the given name from a modular resource's dependencies.
        /// </summary>
        public static IWorldStateStoreServiceClient FromDependencies(Dependencies dependencies, string name)
        {
            var resourceName = new ViamResourceName(SubType, name);
            if (!dependencies.TryGetValue(resourceName, out var resource))
            {
                throw new ArgumentException($"Dependency {resourceName} not found");
            }

            if (resource is not IWorldStateStoreServiceClient client)
            {
                throw new ArgumentException(
                    $"Dependency {resourceName} is not a {nameof(IWorldStateStoreServiceClient)}");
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
        public async Task<ByteString[]> ListUUIDs(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                var res = await Client.ListUUIDsAsync(new ListUUIDsRequest() { Name = Name, Extra = extra },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res.Uuids.Count);
                return res.Uuids.ToArray();
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc />
        public async Task<Transform> GetTransform(ByteString uuid,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, uuid]);
                var res = await Client.GetTransformAsync(
                        new GetTransformRequest() { Name = Name, Uuid = uuid, Extra = extra },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res.Transform);
                return res.Transform;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc />
        public async IAsyncEnumerable<StreamTransformChangesResponse> StreamTransformChanges(Struct? extra = null,
            TimeSpan? timeout = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            Logger.LogMethodInvocationStart(parameters: [Name]);
            global::Grpc.Core.AsyncServerStreamingCall<StreamTransformChangesResponse> call;
            try
            {
                call = Client.StreamTransformChanges(
                    new StreamTransformChangesRequest() { Name = Name, Extra = extra },
                    deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken);
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }

            using (call)
            {
                // A yield cannot sit inside a try with a catch, so only the read is wrapped.
                while (true)
                {
                    bool hasNext;
                    try
                    {
                        hasNext = await call.ResponseStream.MoveNext(cancellationToken).ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        Logger.LogMethodInvocationFailure(ex);
                        throw;
                    }

                    if (!hasNext)
                        break;

                    yield return call.ResponseStream.Current;
                }
            }

            Logger.LogMethodInvocationSuccess();
        }
    }
}
