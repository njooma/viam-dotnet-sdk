using Microsoft.Extensions.Logging;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Viam.Common.V1;
using Viam.Component.Audioout.V1;
using Viam.Core.Clients;
using Viam.Core.Logging;
using Viam.Core.Utils;
using Viam.Api;
using Viam.Api.Resources;

namespace Viam.Core.Resources.Components.AudioOut
{
    /// <summary>
    /// A client for an audio output on a machine.
    /// </summary>
    public class AudioOutClient(ViamResourceName resourceName, ViamChannel channel, ILogger<AudioOutClient> logger) :
        ComponentBase<AudioOutClient, Component.Audioout.V1.AudioOutService.AudioOutServiceClient>(resourceName,
            new Component.Audioout.V1.AudioOutService.AudioOutServiceClient(channel), logger),
        IAudioOutClient, IComponentClient<IAudioOutClient>
    {
        /// <summary>
        /// The audio output API, <c>rdk:component:audio_out</c>.
        /// </summary>
        public static SubType SubType = SubType.FromRdkComponent("audio_out");

        /// <summary>
        /// Get the audio output named <paramref name="name"/> from a machine.
        /// </summary>
        public static async Task<IAudioOutClient> FromMachine(IMachineClient client, string name,
            TimeSpan? timeout = null, CancellationToken token = default)
        {
            var resourceName = new ViamResourceName(SubType, name);
            return await client.GetComponent<IAudioOutClient>(resourceName, timeout, token);
        }

        /// <summary>
        /// Get the audio output named <paramref name="name"/> from a module resource's dependencies.
        /// </summary>
        public static IAudioOutClient FromDependencies(Dependencies dependencies, string name)
        {
            var resourceName = new ViamResourceName(SubType, name);
            if (!dependencies.TryGetValue(resourceName, out var resource))
            {
                throw new ArgumentException($"Dependency {resourceName} not found");
            }
            if (resource is not IAudioOutClient client)
            {
                throw new ArgumentException($"Dependency {resourceName} is not a {nameof(IAudioOutClient)}");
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

        public async ValueTask Play(ByteString data,
            AudioInfo? info = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, data.Length, info]);
                await Client.PlayAsync(new PlayRequest() { Name = Name, AudioData = data, AudioInfo = info, Extra = extra },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess();
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public async ValueTask PlayStream(AudioInfo info,
            IAsyncEnumerable<ByteString> chunks,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, info]);
                using var call = Client.PlayStream(deadline: timeout.ToDeadline(), cancellationToken: cancellationToken);
                await call.RequestStream.WriteAsync(new PlayStreamRequest()
                {
                    Init = new PlayStreamInit() { Name = Name, AudioInfo = info, Extra = extra }
                }).ConfigureAwait(false);
                await foreach (var chunk in chunks.WithCancellation(cancellationToken).ConfigureAwait(false))
                {
                    await call.RequestStream.WriteAsync(new PlayStreamRequest()
                    {
                        AudioChunk = new PlayStreamChunk() { AudioData = chunk }
                    }).ConfigureAwait(false);
                }
                await call.RequestStream.CompleteAsync().ConfigureAwait(false);
                await call.ResponseAsync.ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess();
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
