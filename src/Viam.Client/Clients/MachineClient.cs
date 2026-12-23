using Microsoft.Extensions.Logging;
using Viam.Client.Dialing;
using Viam.Core;
using Viam.Core.Clients;

namespace Viam.Client.Clients
{
    /// <summary>
    /// A client for interacting with Viam Smart Machines
    /// </summary>
    public sealed class MachineClient : MachineClientBase
    {
        private MachineClient(ILoggerFactory loggerFactory, ViamChannel channel, MachineClientOptions options,
            Func<CancellationToken, ValueTask<ViamChannel>>? redial)
            : base(loggerFactory, channel, options, redial)
        {
        }

        /// <summary>
        /// Connect to a machine. The client holds a session with the machine and reconnects automatically if the
        /// connection is lost, as configured by <see cref="DialOptions.MachineClientOptions"/>.
        /// </summary>
        /// <remarks>
        /// The initial connection (dialing and listing the machine's resources) is attempted up to
        /// <see cref="DialOptions.InitialConnectionAttempts"/> times, each with a timeout of
        /// <see cref="DialOptions.InitialConnectionAttemptTimeout"/>, and the last failure is thrown if none succeed.
        /// Attempts are spaced by <see cref="MachineClientOptions.AttemptReconnectInterval"/>, so that unlimited
        /// attempts against a machine that refuses connections don't spin.
        /// </remarks>
        public static async ValueTask<IMachineClient> CreateFromDialOptions(DialOptions options,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(options);
            var logger = options.LoggerFactory.CreateLogger<MachineClient>();
            var dialer = new Dialer(options.LoggerFactory);
            var maxAttempts = options.InitialConnectionAttempts;
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    return await ConnectAsync(dialer, options, options.InitialConnectionAttemptTimeout,
                        cancellationToken).ConfigureAwait(false);
                }
                // Options that can never work aren't worth retrying.
                catch (Exception ex) when (ex is not NotSupportedException
                                           && !cancellationToken.IsCancellationRequested
                                           && (maxAttempts <= 0 || attempt < maxAttempts))
                {
                    logger.LogWarning(ex,
                        "Failed to connect to {Address} (attempt {Attempt} of {Attempts}); trying again",
                        options.MachineAddress, attempt, maxAttempts <= 0 ? "unlimited" : maxAttempts);
                }

                var delay = options.MachineClientOptions.AttemptReconnectInterval;
                if (delay > TimeSpan.Zero)
                    await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            }
        }

        private static async ValueTask<IMachineClient> ConnectAsync(Dialer dialer, DialOptions options,
            TimeSpan timeout, CancellationToken cancellationToken)
        {
            var channel = await DialAsync(dialer, options, timeout, cancellationToken).ConfigureAwait(false);
            // Reconnections use the regular connect timeout rather than the initial attempt timeout.
            var client = new MachineClient(options.LoggerFactory, channel, options.MachineClientOptions,
                ct => DialAsync(dialer, options, options.ConnectTimeout, ct));
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                cts.CancelAfter(timeout);
                await client.RefreshAsync(timeout, cts.Token).ConfigureAwait(false);
                return client;
            }
            catch
            {
                await client.DisposeAsync().ConfigureAwait(false);
                throw;
            }
        }

        private static ValueTask<ViamChannel> DialAsync(Dialer dialer, DialOptions options, TimeSpan timeout,
            CancellationToken cancellationToken) =>
            options.DisableWebRtc
                ? dialer.DialGrpcDirectAsync(options.ToGrpcDialOptions(timeout), cancellationToken)
                : dialer.DialWebRtcDirectAsync(options.ToWebRtcDialOptions(timeout), cancellationToken);

        /// <summary>
        /// Create a client over an existing channel. The client holds a session (unless disabled in
        /// <paramref name="options"/>) but cannot reconnect, since it does not know how to re-open the channel.
        /// </summary>
        public static async ValueTask<IMachineClient> WithChannel(ILoggerFactory loggerFactory, ViamChannel channel,
            MachineClientOptions? options = null, CancellationToken ct = default)
        {
            var client = new MachineClient(loggerFactory, channel, options ?? MachineClientOptions.Default, redial: null);
            await client.RefreshAsync(token: ct);
            return client;
        }
    }
}
