using Microsoft.Extensions.Logging;
using Viam.Client.Dialing;
using Viam.Core;
using Viam.Core.Clients;

namespace Viam.Client.Clients
{
    public sealed class ViamClient : ViamClientBase
    {
        private readonly DialOptions _dialOptions;

        internal ViamClient(DialOptions dialOptions, ViamChannel channel)
            : base(dialOptions.LoggerFactory, channel)
        {
            _dialOptions = dialOptions;
        }

        /// <summary>
        /// Connect to Viam with the given <paramref name="options"/>, which must include an API key
        /// (<see cref="DialOptions.WithApiCredentials"/>) or an access token (<see cref="DialOptions.WithAccessToken"/>).
        /// </summary>
        /// <param name="options">The <see cref="DialOptions"/> to use when creating the client</param>
        /// <param name="cancellationToken">Cancels connecting.</param>
        /// <returns>An instance of a <see cref="ViamClient"/></returns>
        /// <exception cref="ArgumentException">The options have no credentials, or have a robot secret.</exception>
        public static async ValueTask<IViamClient> CreateFromDialOptions(DialOptions options,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(options);
            if (options.Credentials == null)
                throw new ArgumentException("Credentials are required to connect to Viam", nameof(options));
            if (options.Credentials.Type == "robot-secret")
                throw new ArgumentException("A robot secret can't be used to connect to Viam", nameof(options));

            var dialer = new Dialer(options.LoggerFactory);
            var channel = options.DisableWebRtc
                ? await dialer.DialGrpcDirectAsync(options.ToGrpcDialOptions(), cancellationToken)
                : await dialer.DialWebRtcDirectAsync(options.ToWebRtcDialOptions(), cancellationToken);
            var client = new ViamClient(options, channel);
            return client;
        }

        /// <summary>
        /// The options for dialing the machine at <paramref name="address"/>: this client's credentials, logging,
        /// connection timeout and machine client options.
        /// </summary>
        internal DialOptions CreateMachineDialOptions(string address)
        {
            var options = DialOptions.FromAddress(address)
                .WithLogging(_dialOptions.LoggerFactory)
                .WithConnectTimeout(_dialOptions.ConnectTimeout)
                .WithMachineClientOptions(_dialOptions.MachineClientOptions);
            return _dialOptions.Credentials switch
            {
                null => options,
                { Type: "api-key" } credentials => options.WithApiCredentials(credentials.Payload,
                    credentials.AuthEntity),
                // Machines are dialed over WebRTC, and the native WebRTC dialer can only exchange a secret for a token.
                { IsAccessToken: true } => throw new NotSupportedException(
                    "Can't connect to a machine over WebRTC with an access token. Use an API key, or dial the machine " +
                    "directly with MachineClient.CreateFromDialOptions, WithAccessToken and SetDisableWebRtc."),
                { } credentials => throw new NotSupportedException(
                    $"Cannot connect to a machine with '{credentials.Type}' credentials")
            };
        }

        /// <inheritdoc />
        protected override ValueTask<IMachineClient> DialMachine(string address, CancellationToken cancellationToken) =>
            MachineClient.CreateFromDialOptions(CreateMachineDialOptions(address), cancellationToken);
    }
}
