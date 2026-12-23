using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Viam.Common.V1;

namespace Viam.Core.Resources.Components.AudioOut
{
    /// <summary>
    /// A device that plays audio, such as a speaker.
    /// </summary>
    public interface IAudioOut : IComponentBase
    {
        /// <summary>
        /// Play the given audio data.
        /// </summary>
        /// <param name="data">The audio bytes to play.</param>
        /// <param name="info">The codec, sample rate and channel count of <paramref name="data"/>, if known.</param>
        /// <param name="extra">Extra options to pass to the underlying RPC call.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        ValueTask Play(ByteString data,
            AudioInfo? info = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Stream audio chunks to the device for playback. The device plays the chunks as they arrive, until
        /// <paramref name="chunks"/> ends.
        /// </summary>
        /// <param name="info">The codec, sample rate and channel count of every chunk.</param>
        /// <param name="chunks">The audio to play, in order.</param>
        /// <param name="extra">Extra options to pass to the underlying RPC call.</param>
        /// <param name="timeout">The timeout for the whole stream, if any.</param>
        /// <param name="cancellationToken">Stops playback.</param>
        ValueTask PlayStream(AudioInfo info,
            IAsyncEnumerable<ByteString> chunks,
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
    /// A client for a remote <see cref="IAudioOut"/>.
    /// </summary>
    public interface IAudioOutClient : IAudioOut;
}
