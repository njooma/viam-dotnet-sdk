using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf.WellKnownTypes;
using Viam.Common.V1;
using Viam.Component.Audioin.V1;

namespace Viam.Core.Resources.Components.AudioIn
{
    /// <summary>
    /// A device that captures audio, such as a microphone.
    /// </summary>
    public interface IAudioIn : IComponentBase
    {
        /// <summary>
        /// Stream audio from the device.
        /// </summary>
        /// <param name="codec">The codec of the returned audio, e.g. <c>pcm16</c>.</param>
        /// <param name="durationSeconds">How long to stream for. 0 streams until cancelled.</param>
        /// <param name="previousTimestampNs">
        /// The end timestamp, in nanoseconds, of the last chunk received, to continue a recording without gaps. 0 starts
        /// recording from the current time.
        /// </param>
        /// <param name="extra">Extra options to pass to the underlying RPC call.</param>
        /// <param name="timeout">The timeout for the whole stream, if any.</param>
        /// <param name="cancellationToken">Stops the stream.</param>
        /// <returns>The audio chunks, as they are captured.</returns>
        IAsyncEnumerable<GetAudioResponse> GetAudio(string codec,
            float durationSeconds,
            long previousTimestampNs = 0,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get the audio device's properties: its supported codecs, sample rate and channel count.
        /// </summary>
        ValueTask<GetPropertiesResponse> GetProperties(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get the geometries of the device in its current configuration, in its own reference frame.
        /// </summary>
        ValueTask<Geometry[]> GetGeometries(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// A client for a remote <see cref="IAudioIn"/>.
    /// </summary>
    public interface IAudioInClient : IAudioIn;
}
