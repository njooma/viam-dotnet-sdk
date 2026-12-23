using System;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf.WellKnownTypes;

namespace Viam.Core.Resources.Services.GenericService
{
    /// <summary>
    /// The generic service represents any service that can execute arbitrary commands. Implement
    /// <see cref="DoCommand"/> to handle the commands your service supports.
    /// </summary>
    /// <remarks>
    /// This is the generic <em>service</em> (<c>rdk:service:generic</c>), not the generic component
    /// (<c>rdk:component:generic</c>) in <c>Viam.Core.Resources.Components.Generic</c>.
    /// </remarks>
    public interface IGenericService : IServiceBase
    {
        /// <summary>
        /// Send an arbitrary command to the service and return its result.
        /// </summary>
        /// <param name="command">The command to execute.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        ValueTask<Struct?> DoCommand(Struct command,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// A client for a generic service on a machine.
    /// </summary>
    public interface IGenericServiceClient : IGenericService;
}
