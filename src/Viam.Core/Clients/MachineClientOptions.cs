using System;

namespace Viam.Core.Clients
{
    /// <summary>
    /// Connection management options for a machine client. Defaults match the Python SDK's
    /// <c>RobotClient.Options</c>.
    /// </summary>
    public sealed record MachineClientOptions
    {
        /// <summary>
        /// Default options: sessions enabled, connection checked every 10 seconds, reconnect attempted every second, no
        /// periodic refresh.
        /// </summary>
        public static MachineClientOptions Default { get; } = new();

        /// <summary>
        /// When true, no session is held with the machine. Without a session the machine cannot tell when this client
        /// disconnects, so components it was actuating keep running.
        /// </summary>
        public bool DisableSessions { get; init; }

        /// <summary>
        /// How often to check that the machine is still reachable. Zero or negative disables the check (unless
        /// <see cref="AttemptReconnectInterval"/> is positive, in which case that interval is used).
        /// </summary>
        public TimeSpan CheckConnectionInterval { get; init; } = TimeSpan.FromSeconds(10);

        /// <summary>
        /// How long to wait between reconnection attempts after the connection is lost. Zero or negative disables
        /// reconnection.
        /// </summary>
        public TimeSpan AttemptReconnectInterval { get; init; } = TimeSpan.FromSeconds(1);

        /// <summary>
        /// How many times to try to reconnect each time the connection is found to be lost. If all attempts fail the
        /// client stays disconnected and tries again at the next connection check.
        /// </summary>
        public int MaxReconnectAttempts { get; init; } = 3;

        /// <summary>
        /// The timeout for each connection check.
        /// </summary>
        public TimeSpan CheckConnectionTimeout { get; init; } = TimeSpan.FromSeconds(5);

        /// <summary>
        /// How often to refresh the list of the machine's resources, so that resources added to or removed from the
        /// machine are picked up. Zero (the default) or negative disables periodic refreshes; the list is still
        /// refreshed on connect, on reconnect and when an unknown resource is requested.
        /// </summary>
        public TimeSpan RefreshInterval { get; init; } = TimeSpan.Zero;
    }
}
