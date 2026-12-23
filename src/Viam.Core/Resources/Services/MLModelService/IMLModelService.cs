using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf.WellKnownTypes;
using Viam.Service.Mlmodel.V1;

namespace Viam.Core.Resources.Services.MLModelService
{
    /// <summary>
    /// The ML model service runs a machine learning model on input tensors and describes the model it runs.
    /// </summary>
    public interface IMLModelService : IServiceBase
    {
        /// <summary>
        /// Run the model on the input tensors and return its output tensors.
        /// </summary>
        /// <param name="inputTensors">The input tensors, keyed by the names the model's metadata gives them.</param>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The output tensors, keyed by the names the model's metadata gives them.</returns>
        Task<IReadOnlyDictionary<string, Tensor>> Infer(IReadOnlyDictionary<string, Tensor> inputTensors,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get the model's metadata: its name, type and description, and the names, types and shapes of its input
        /// and output tensors.
        /// </summary>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        Task<Metadata> Metadata(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// A client for an ML model service on a machine.
    /// </summary>
    public interface IMLModelServiceClient : IMLModelService;
}
