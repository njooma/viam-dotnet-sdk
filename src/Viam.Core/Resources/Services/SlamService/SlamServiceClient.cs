using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using Viam.Api;
using Viam.Api.Resources;
using Viam.Common.V1;
using Viam.Core.Clients;
using Viam.Core.Logging;
using Viam.Core.Utils;
using Viam.Service.Slam.V1;
using GetPropertiesRequest = Viam.Service.Slam.V1.GetPropertiesRequest;
using GetPropertiesResponse = Viam.Service.Slam.V1.GetPropertiesResponse;
using GetStatusRequest = Viam.Common.V1.GetStatusRequest;

namespace Viam.Core.Resources.Services.SlamService
{
    /// <summary>
    /// A client for a SLAM service on a machine.
    /// </summary>
    public class SlamServiceClient(ViamResourceName resourceName, ViamChannel channel,
        ILogger<SlamServiceClient> logger)
        : ServiceBase<SlamServiceClient, SLAMService.SLAMServiceClient>(
              resourceName, new SLAMService.SLAMServiceClient(channel), logger),
          ISlamServiceClient, IServiceClient<ISlamServiceClient>
    {
        /// <summary>
        /// The API of the SLAM service: <c>rdk:service:slam</c>.
        /// </summary>
        public static SubType SubType = SubType.FromRdkService("slam");

        /// <inheritdoc/>
        public override DateTime? LastReconfigured => null;

        /// <inheritdoc/>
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
        /// Get the client for the SLAM service with the given name from a machine.
        /// </summary>
        /// <param name="client">The machine client.</param>
        /// <param name="name">The name of the SLAM service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="token">Cancels the call.</param>
        public static async Task<ISlamServiceClient> FromMachine(
            IMachineClient client,
            string name,
            TimeSpan? timeout = null,
            CancellationToken token = default)
        {
            var resourceName = new ViamResourceName(SubType, name);
            return await client.GetComponent<ISlamServiceClient>(resourceName, timeout, token);
        }

        /// <summary>
        /// Get the SLAM service with the given name from a modular resource's dependencies.
        /// </summary>
        /// <param name="dependencies">The dependencies.</param>
        /// <param name="name">The name of the SLAM service.</param>
        public static ISlamServiceClient FromDependencies(Dependencies dependencies, string name)
        {
            var resourceName = new ViamResourceName(SubType, name);
            if (!dependencies.TryGetValue(resourceName, out var resource))
            {
                throw new ArgumentException($"Dependency {resourceName} not found");
            }
            if (resource is not ISlamServiceClient client)
            {
                throw new ArgumentException($"Dependency {resourceName} is not a {nameof(ISlamServiceClient)}");
            }
            return client;
        }

        /// <inheritdoc/>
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

        /// <inheritdoc/>
        public async Task<Pose> GetPosition(TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                var res = await Client.GetPositionAsync(new GetPositionRequest { Name = Name },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res);
                return res.Pose;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc/>
        public async Task<byte[]> GetPointCloudMap(bool returnEditedMap = false,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, returnEditedMap]);
                using var call = Client.GetPointCloudMap(
                    new GetPointCloudMapRequest { Name = Name, ReturnEditedMap = returnEditedMap },
                    deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken);
                var map = await Concatenate(call.ResponseStream, r => r.PointCloudPcdChunk, cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: [map.Length]);
                return map;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc/>
        public async Task<byte[]> GetInternalState(TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                using var call = Client.GetInternalState(new GetInternalStateRequest { Name = Name },
                    deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken);
                var state = await Concatenate(call.ResponseStream, r => r.InternalStateChunk, cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: [state.Length]);
                return state;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc/>
        public async Task<GetPropertiesResponse> GetProperties(TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                var res = await Client.GetPropertiesAsync(new GetPropertiesRequest { Name = Name },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res);
                return res;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        private static async Task<byte[]> Concatenate<T>(IAsyncStreamReader<T> stream, Func<T, ByteString> chunk,
            CancellationToken cancellationToken)
        {
            using var buffer = new MemoryStream();
            while (await stream.MoveNext(cancellationToken).ConfigureAwait(false))
            {
                buffer.Write(chunk(stream.Current).Span);
            }
            return buffer.ToArray();
        }
    }
}
