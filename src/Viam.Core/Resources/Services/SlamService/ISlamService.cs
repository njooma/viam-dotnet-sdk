using System;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf.WellKnownTypes;
using Viam.Common.V1;
using GetPropertiesResponse = Viam.Service.Slam.V1.GetPropertiesResponse;

namespace Viam.Core.Resources.Services.SlamService
{
    /// <summary>
    /// A SLAM (simultaneous localization and mapping) service: builds a map of the machine's surroundings and
    /// locates the machine in it.
    /// </summary>
    public interface ISlamService : IServiceBase
    {
        /// <summary>
        /// Send an arbitrary command to the service.
        /// </summary>
        /// <param name="command">The command to run.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The result of the command.</returns>
        ValueTask<Struct?> DoCommand(Struct command,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get the current position of the machine in the SLAM map.
        /// </summary>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The current position.</returns>
        Task<Pose> GetPosition(TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get the point cloud map.
        /// </summary>
        /// <remarks>The map is streamed in chunks; clients return the chunks concatenated.</remarks>
        /// <param name="returnEditedMap">Return the edited map, if the map package has one and the service supports it.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The complete point cloud, in standard PCD format.</returns>
        Task<byte[]> GetPointCloudMap(bool returnEditedMap = false,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get the internal state of the SLAM algorithm, which it needs to continue mapping or localizing.
        /// </summary>
        /// <remarks>The state is streamed in chunks; clients return the chunks concatenated.</remarks>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The complete internal state.</returns>
        Task<byte[]> GetInternalState(TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get information about the current SLAM session, such as its mapping mode and sensors.
        /// </summary>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The properties.</returns>
        Task<GetPropertiesResponse> GetProperties(TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// A client for a SLAM service on a machine.
    /// </summary>
    public interface ISlamServiceClient : ISlamService;
}
