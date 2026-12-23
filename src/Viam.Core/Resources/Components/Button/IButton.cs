using System;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf.WellKnownTypes;

namespace Viam.Core.Resources.Components.Button
{
    /// <summary>
    /// A device that can be pushed.
    /// </summary>
    public interface IButton : IComponentBase
    {
        /// <summary>
        /// Push the button.
        /// </summary>
        /// <param name="extra">Extra options to pass to the underlying RPC call.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        ValueTask Push(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// A client for a remote <see cref="IButton"/>.
    /// </summary>
    public interface IButtonClient : IButton;
}
