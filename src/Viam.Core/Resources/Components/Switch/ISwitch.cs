using System;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf.WellKnownTypes;

namespace Viam.Core.Resources.Components.Switch
{
    /// <summary>
    /// A device with two or more finite states (or positions) that can be set and retrieved.
    /// </summary>
    public interface ISwitch : IComponentBase
    {
        /// <summary>
        /// Get the current position of the switch.
        /// </summary>
        /// <returns>The current position, within the range of available positions.</returns>
        ValueTask<uint> GetPosition(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Set the position of the switch.
        /// </summary>
        /// <param name="position">The position, within the range of available positions.</param>
        /// <param name="extra">Extra options to pass to the underlying RPC call.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        ValueTask SetPosition(uint position,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get the number of positions the switch has, and their labels.
        /// </summary>
        ValueTask<(uint NumberOfPositions, string[] Labels)> GetNumberOfPositions(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// A client for a remote <see cref="ISwitch"/>.
    /// </summary>
    public interface ISwitchClient : ISwitch;
}
