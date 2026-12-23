using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf.WellKnownTypes;
using Microsoft.Extensions.Logging;
using Viam.Api;
using Viam.Api.Resources;
using Viam.Core.Clients;
using Viam.Core.Logging;
using Viam.Core.Utils;
using Viam.Service.Mlmodel.V1;
using ModelMetadata = Viam.Service.Mlmodel.V1.Metadata;

namespace Viam.Core.Resources.Services.MLModelService
{
    /// <summary>
    /// A client for an ML model service on a machine.
    /// </summary>
    public class MLModelServiceClient(ViamResourceName resourceName, ViamChannel channel, ILogger<MLModelServiceClient> logger) :
        ServiceBase<MLModelServiceClient, Viam.Service.Mlmodel.V1.MLModelService.MLModelServiceClient>(resourceName, new Viam.Service.Mlmodel.V1.MLModelService.MLModelServiceClient(channel), logger),
        IMLModelServiceClient, IServiceClient<IMLModelServiceClient>
    {
        /// <summary>
        /// The ML model service API, <c>rdk:service:mlmodel</c>.
        /// </summary>
        public static SubType SubType = SubType.FromRdkService("mlmodel");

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
        /// Get the client for an ML model service on a machine.
        /// </summary>
        public static async Task<IMLModelServiceClient> FromMachine(
            IMachineClient client,
            string name,
            TimeSpan? timeout = null,
            CancellationToken token = default)
        {
            var resourceName = new ViamResourceName(SubType, name);
            return await client.GetComponent<IMLModelServiceClient>(resourceName, timeout, token);
        }

        /// <summary>
        /// Get an ML model service from a module resource's dependencies.
        /// </summary>
        public static IMLModelServiceClient FromDependencies(Dependencies dependencies, string name)
        {
            var resourceName = new ViamResourceName(SubType, name);
            if (!dependencies.TryGetValue(resourceName, out var resource))
            {
                throw new ArgumentException($"Dependency {resourceName} not found");
            }
            if (resource is not IMLModelServiceClient client)
            {
                throw new ArgumentException($"Dependency {resourceName} is not a {nameof(IMLModelServiceClient)}");
            }
            return client;
        }

        public async Task<IReadOnlyDictionary<string, Tensor>> Infer(IReadOnlyDictionary<string, Tensor> inputTensors,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                var res = await Client.InferAsync(
                        new InferRequest() { Name = Name, InputTensors = inputTensors.ToFlatTensors(), Extra = extra },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res);
                return res.OutputTensors.ToTensors();
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public async Task<ModelMetadata> Metadata(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                var res = await Client.MetadataAsync(
                        new MetadataRequest() { Name = Name, Extra = extra },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res.Metadata);
                return res.Metadata;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }
    }
}
