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
        public static async ValueTask<IMachineClient> CreateFromDialOptions(DialOptions options,
            CancellationToken cancellationToken = default)
        {
            var dialer = new Dialer(options.LoggerFactory);
            var channel = await DialAsync(dialer, options, cancellationToken);
            var client = new MachineClient(options.LoggerFactory, channel, options.MachineClientOptions,
                ct => DialAsync(dialer, options, ct));
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                cts.CancelAfter(options.ConnectTimeout);
                await client.RefreshAsync(options.ConnectTimeout, cts.Token);
                return client;
            }
            catch
            {
                await client.DisposeAsync();
                throw;
            }
        }

        private static ValueTask<ViamChannel> DialAsync(Dialer dialer, DialOptions options,
            CancellationToken cancellationToken) =>
            options.DisableWebRtc
                ? dialer.DialGrpcDirectAsync(options.ToGrpcDialOptions(), cancellationToken)
                : dialer.DialWebRtcDirectAsync(options.ToWebRtcDialOptions(), cancellationToken);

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
