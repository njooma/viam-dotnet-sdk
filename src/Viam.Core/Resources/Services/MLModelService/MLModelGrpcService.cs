using System;
using System.Threading.Tasks;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using Viam.Api.Resources;
using Viam.Core.Logging;
using Viam.Core.Resources.Components;
using Viam.Core.Utils;
using Viam.Service.Mlmodel.V1;

namespace Viam.Core.Resources.Services.MLModelService
{
    /// <summary>
    /// Serves the ML model service gRPC API for ML model resources implemented in a module.
    /// </summary>
    /// <remarks>
    /// Named <c>MLModelGrpcService</c> because the enclosing namespace is already called <c>MLModelService</c>.
    /// </remarks>
    internal class MLModelGrpcService(ILogger<MLModelGrpcService> logger)
        : Viam.Service.Mlmodel.V1.MLModelService.MLModelServiceBase, IComponentServiceBase
    {
        public static Resources.Service ServiceName => Resources.Service.MLModelService;
        public static SubType SubType { get; } = MLModelServiceClient.SubType;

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

        public override async Task<InferResponse> Infer(InferRequest request, ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IMLModelService)context.UserState["resource"];
                var outputs = await resource.Infer(request.InputTensors.ToTensors(), request.Extra,
                        context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false);
                var response = new InferResponse() { OutputTensors = outputs.ToFlatTensors() };
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<MetadataResponse> Metadata(MetadataRequest request, ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IMLModelService)context.UserState["resource"];
                var metadata = await resource.Metadata(request.Extra, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false);
                var response = new MetadataResponse() { Metadata = metadata };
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
