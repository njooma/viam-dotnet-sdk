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
        /// Create an AppClient from the given <paramref name="options"/>
        /// </summary>
        /// <param name="options">The <see cref="DialOptions"/> to use when creating the client</param>
        /// <returns>An instance of a <see cref="ViamClient"/></returns>
        public static async ValueTask<IViamClient> CreateFromDialOptions(DialOptions options)
        {
            var dialer = new Dialer(options.LoggerFactory);
            var channel = options.DisableWebRtc
                ? await dialer.DialGrpcDirectAsync(options.ToGrpcDialOptions())
                : await dialer.DialWebRtcDirectAsync(options.ToWebRtcDialOptions());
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
                { } credentials => throw new NotSupportedException(
                    $"Cannot connect to a machine with '{credentials.Type}' credentials")
            };
        }

        /// <inheritdoc />
        protected override ValueTask<IMachineClient> DialMachine(string address, CancellationToken cancellationToken) =>
            MachineClient.CreateFromDialOptions(CreateMachineDialOptions(address), cancellationToken);
    }
}
