using Microsoft.Extensions.Logging;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf.WellKnownTypes;
using Viam.Common.V1;
using Viam.Component.Audioin.V1;
using Viam.Core.Clients;
using Viam.Core.Logging;
using Viam.Core.Utils;
using Viam.Api;
using Viam.Api.Resources;

namespace Viam.Core.Resources.Components.AudioIn
{
    /// <summary>
    /// A client for an audio input on a machine.
    /// </summary>
    public class AudioInClient(ViamResourceName resourceName, ViamChannel channel, ILogger<AudioInClient> logger) :
        ComponentBase<AudioInClient, Component.Audioin.V1.AudioInService.AudioInServiceClient>(resourceName,
            new Component.Audioin.V1.AudioInService.AudioInServiceClient(channel), logger),
        IAudioInClient, IComponentClient<IAudioInClient>
    {
        /// <summary>
        /// The audio input API, <c>rdk:component:audio_in</c>.
        /// </summary>
        public static SubType SubType = SubType.FromRdkComponent("audio_in");

        /// <summary>
        /// Get the audio input named <paramref name="name"/> from a machine.
        /// </summary>
        public static async Task<IAudioInClient> FromMachine(IMachineClient client, string name,
            TimeSpan? timeout = null, CancellationToken token = default)
        {
            var resourceName = new ViamResourceName(SubType, name);
            return await client.GetComponent<IAudioInClient>(resourceName, timeout, token);
        }

        /// <summary>
        /// Get the audio input named <paramref name="name"/> from a module resource's dependencies.
        /// </summary>
        public static IAudioInClient FromDependencies(Dependencies dependencies, string name)
        {
            var resourceName = new ViamResourceName(SubType, name);
            if (!dependencies.TryGetValue(resourceName, out var resource))
            {
                throw new ArgumentException($"Dependency {resourceName} not found");
            }
            if (resource is not IAudioInClient client)
            {
                throw new ArgumentException($"Dependency {resourceName} is not a {nameof(IAudioInClient)}");
            }
            return client;
        }

        public override DateTime? LastReconfigured => null;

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

        public override ValueTask StopResource() => ValueTask.CompletedTask;

        public override async ValueTask<Struct?> DoCommand(Struct command,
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
                Logger.LogMethodInvocationSuccess(results: res.Result);
                return res.Result;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public IAsyncEnumerable<GetAudioResponse> GetAudio(string codec,
            float durationSeconds,
            long previousTimestampNs = 0,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, codec, durationSeconds, previousTimestampNs]);
                var request = new GetAudioRequest()
                {
                    Name = Name,
                    Codec = codec,
                    DurationSeconds = durationSeconds,
                    PreviousTimestampNanoseconds = previousTimestampNs,
                    RequestId = Guid.NewGuid().ToString(),
                    Extra = extra
                };
                var call = Client.GetAudio(request, deadline: timeout.ToDeadline(), cancellationToken: cancellationToken);
                return call.ReadAllLogged(Logger, nameof(GetAudio), cancellationToken);
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public async ValueTask<GetPropertiesResponse> GetProperties(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                var res = await Client.GetPropertiesAsync(new GetPropertiesRequest() { Name = Name, Extra = extra },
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

        public async ValueTask<Geometry[]> GetGeometries(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                var res = await Client.GetGeometriesAsync(
                        new GetGeometriesRequest() { Name = Name, Extra = extra },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                var geometries = res.Geometries.ToArray();
                Logger.LogMethodInvocationSuccess(results: geometries);
                return geometries;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }
    }
}
