using Grpc.Core;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf;
using Viam.Common.V1;
using Viam.Component.Audioout.V1;
using Viam.Api.Resources;
using Viam.Core.Logging;
using Viam.Core.Utils;

namespace Viam.Core.Resources.Components.AudioOut
{
    internal class AudioOutService(ILogger<AudioOutService> logger)
        : Component.Audioout.V1.AudioOutService.AudioOutServiceBase, IComponentServiceBase
    {
        public static Service ServiceName => Service.AudioOutService;
        public static SubType SubType { get; } = SubType.AudioOut;

        public override async Task<global::Viam.Common.V1.GetStatusResponse> GetStatus(
            global::Viam.Common.V1.GetStatusRequest request, ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IResourceBase)context.UserState["resource"];
                var status = await resource.GetStatus(context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false);
                var response = new global::Viam.Common.V1.GetStatusResponse() { Result = status };
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<DoCommandResponse> DoCommand(DoCommandRequest request, ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IAudioOut)context.UserState["resource"];
                var res = await resource.DoCommand(request.Command, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false);
                var response = new DoCommandResponse() { Result = res };
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<PlayResponse> Play(PlayRequest request, ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IAudioOut)context.UserState["resource"];
                await resource.Play(request.AudioData, request.AudioInfo, request.Extra, context.GetTimeout(),
                        context.CancellationToken)
                    .ConfigureAwait(false);
                var response = new PlayResponse();
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<PlayStreamResponse> PlayStream(IAsyncStreamReader<PlayStreamRequest> requestStream,
            ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart();
                if (!await requestStream.MoveNext(context.CancellationToken).ConfigureAwait(false))
                    throw new ArgumentException("PlayStream: stream closed before init message");
                var first = requestStream.Current;
                if (first.PayloadCase != PlayStreamRequest.PayloadOneofCase.Init)
                    throw new ArgumentException("PlayStream: first message must be PlayStreamInit");
                var init = first.Init;
                if (init.AudioInfo == null)
                    throw new ArgumentException("PlayStream: audio_info is required on PlayStreamInit");

                var resource = (IAudioOut)context.UserState["resource"];
                await resource.PlayStream(init.AudioInfo, ReadChunks(requestStream, context.CancellationToken), init.Extra,
                        context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false);
                var response = new PlayStreamResponse();
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        private static async IAsyncEnumerable<ByteString> ReadChunks(IAsyncStreamReader<PlayStreamRequest> requestStream,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await foreach (var message in requestStream.ReadAll(cancellationToken).ConfigureAwait(false))
            {
                if (message.PayloadCase == PlayStreamRequest.PayloadOneofCase.AudioChunk)
                    yield return message.AudioChunk.AudioData;
            }
        }

        public override async Task<GetPropertiesResponse> GetProperties(GetPropertiesRequest request, ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IAudioOut)context.UserState["resource"];
                var response = await resource.GetProperties(request.Extra, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false);

                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<GetGeometriesResponse> GetGeometries(GetGeometriesRequest request,
            ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IAudioOut)context.UserState["resource"];
                var res = await resource.GetGeometries(request.Extra, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false);
                var response = new GetGeometriesResponse() { Geometries = { res } };
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }
    }
}
