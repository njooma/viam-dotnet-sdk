using Grpc.Core;
using Microsoft.Extensions.Logging;
using System;
using System.Threading.Tasks;
using Viam.Common.V1;
using Viam.Component.Audioin.V1;
using Viam.Api.Resources;
using Viam.Core.Logging;
using Viam.Core.Utils;

namespace Viam.Core.Resources.Components.AudioIn
{
    internal class AudioInService(ILogger<AudioInService> logger)
        : Component.Audioin.V1.AudioInService.AudioInServiceBase, IComponentServiceBase
    {
        public static Service ServiceName => Service.AudioInService;
        public static SubType SubType { get; } = SubType.AudioIn;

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
                var resource = (IAudioIn)context.UserState["resource"];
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

        public override async Task GetAudio(GetAudioRequest request, IServerStreamWriter<GetAudioResponse> responseStream,
            ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IAudioIn)context.UserState["resource"];
                var audio = resource.GetAudio(request.Codec, request.DurationSeconds, request.PreviousTimestampNanoseconds,
                    request.Extra, context.GetTimeout(), context.CancellationToken);
                await foreach (var response in audio.WithCancellation(context.CancellationToken).ConfigureAwait(false))
                {
                    response.RequestId = request.RequestId;
                    await responseStream.WriteAsync(response, context.CancellationToken).ConfigureAwait(false);
                }
                logger.LogMethodInvocationSuccess();
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<GetPropertiesResponse> GetProperties(GetPropertiesRequest request, ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IAudioIn)context.UserState["resource"];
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
                var resource = (IAudioIn)context.UserState["resource"];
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
