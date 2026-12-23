using System.Runtime.CompilerServices;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Viam.Api.Resources;
using Viam.Common.V1;
using Viam.Component.Audioin.V1;
using Viam.Component.Audioout.V1;
using Viam.Core.Resources.Components.AudioIn;
using Viam.Core.Resources.Components.AudioOut;
using Model = Viam.Api.Resources.Model;

namespace Viam.ModularResources.Test.Components
{
    public class AudioInTests
    {
        private static AudioInClient Client() =>
            ComponentModuleFixture.Client<AudioInClient>(AudioInClient.SubType, (n, c, l) => new(n, c, l));

        [Test]
        public async Task GetAudioStreamsEveryChunk()
        {
            var responses = new List<GetAudioResponse>();
            await foreach (var response in Client().GetAudio("pcm16", 3, previousTimestampNs: 100))
                responses.Add(response);

            Assert.That(responses.Select(r => r.Audio.Sequence), Is.EqualTo(new[] { 0, 1, 2 }));
            Assert.That(responses.Select(r => r.Audio.StartTimestampNanoseconds), Is.EqualTo(new long[] { 100, 101, 102 }));
            Assert.That(responses.Select(r => r.Audio.AudioInfo.Codec), Is.All.EqualTo("pcm16"));
            // The server stamps every response with the request's ID.
            Assert.That(responses.Select(r => r.RequestId).Distinct().Single(), Is.Not.Empty);
        }

        [Test]
        public async Task GetAudioCanBeAbandoned()
        {
            await foreach (var response in Client().GetAudio("pcm16", durationSeconds: 0))
            {
                Assert.That(response.Audio.Sequence, Is.EqualTo(0));
                break; // 0 streams forever, so this only ends because the client cancels the call.
            }
        }

        [Test]
        public async Task GetProperties()
        {
            var properties = await Client().GetProperties();
            Assert.That(properties.SupportedCodecs, Is.EqualTo(new[] { "pcm16", "mp3" }));
            Assert.That(properties.SampleRateHz, Is.EqualTo(44100));
            Assert.That(properties.NumChannels, Is.EqualTo(2));
        }

        [Test]
        public async Task GetGeometries() =>
            Assert.That((await Client().GetGeometries()).Single().Label, Is.EqualTo("audio_in"));

        [Test]
        public Task DoCommandAndGetStatus() =>
            ComponentModuleFixture.AssertDoCommandAndGetStatus(Client(), nameof(FakeAudioIn));
    }

    public class AudioOutTests
    {
        private static AudioOutClient Client() =>
            ComponentModuleFixture.Client<AudioOutClient>(AudioOutClient.SubType, (n, c, l) => new(n, c, l));

        private static readonly AudioInfo Info = new() { Codec = "pcm16", SampleRateHz = 22050, NumChannels = 1 };

        [Test]
        public async Task Play()
        {
            await Client().Play(ByteString.CopyFrom(1, 2, 3), Info);
            Assert.That(FakeAudioOut.Played, Is.EqualTo(new byte[] { 1, 2, 3 }));
            Assert.That(FakeAudioOut.PlayedInfo, Is.EqualTo(Info));

            await Client().Play(ByteString.CopyFrom(4));
            Assert.That(FakeAudioOut.PlayedInfo, Is.Null);
        }

        [Test]
        public async Task PlayStreamPlaysEveryChunkInOrder()
        {
            await Client().PlayStream(Info, Chunks(),
                new Struct { Fields = { ["volume"] = Value.ForNumber(5) } });

            Assert.That(FakeAudioOut.Streamed, Is.EqualTo(new byte[] { 1, 2, 3, 4 }));
            Assert.That(FakeAudioOut.StreamedInfo, Is.EqualTo(Info));
            Assert.That(FakeAudioOut.StreamedExtra!.Fields["volume"].NumberValue, Is.EqualTo(5));

            static async IAsyncEnumerable<ByteString> Chunks()
            {
                yield return ByteString.CopyFrom(1, 2);
                await Task.Yield();
                yield return ByteString.CopyFrom(3);
                yield return ByteString.CopyFrom(4);
            }
        }

        [Test]
        public async Task PlayStreamRejectsAStreamThatDoesNotStartWithInit()
        {
            var raw = new AudioOutService.AudioOutServiceClient(ComponentModuleFixture.Channel);

            using var noInit = raw.PlayStream();
            await noInit.RequestStream.WriteAsync(new PlayStreamRequest { AudioChunk = new PlayStreamChunk() });
            await noInit.RequestStream.CompleteAsync();
            var ex = Assert.ThrowsAsync<RpcException>(async () => await noInit.ResponseAsync);
            Assert.That(ex!.StatusCode, Is.EqualTo(StatusCode.InvalidArgument));

            using var noInfo = raw.PlayStream();
            await noInfo.RequestStream.WriteAsync(new PlayStreamRequest
            {
                Init = new PlayStreamInit { Name = ComponentModuleFixture.ResourceName }
            });
            await noInfo.RequestStream.CompleteAsync();
            ex = Assert.ThrowsAsync<RpcException>(async () => await noInfo.ResponseAsync);
            Assert.That(ex!.StatusCode, Is.EqualTo(StatusCode.InvalidArgument));
            Assert.That(ex.Status.Detail, Does.Contain("audio_info"));
        }

        [Test]
        public async Task GetProperties() =>
            Assert.That((await Client().GetProperties()).SupportedCodecs, Is.EqualTo(new[] { "pcm16" }));

        [Test]
        public async Task GetGeometries() =>
            Assert.That((await Client().GetGeometries()).Single().Label, Is.EqualTo("audio_out"));

        [Test]
        public Task DoCommandAndGetStatus() =>
            ComponentModuleFixture.AssertDoCommandAndGetStatus(Client(), nameof(FakeAudioOut));
    }

    internal sealed class FakeAudioIn(ViamResourceName resourceName)
        : FakeComponent(resourceName), IAudioIn, IModularResourceService
    {
        public static Model Model { get; } = new("test", "audio_in", "fake");
        public static SubType SubType { get; } = AudioInClient.SubType;

        /// <summary>
        /// Streams one chunk per second of <paramref name="durationSeconds"/>, or forever when it is 0.
        /// </summary>
        public async IAsyncEnumerable<GetAudioResponse> GetAudio(string codec, float durationSeconds,
            long previousTimestampNs = 0, Struct? extra = null, TimeSpan? timeout = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            for (var i = 0; durationSeconds == 0 || i < durationSeconds; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return new GetAudioResponse
                {
                    Audio = new AudioChunk
                    {
                        AudioData = ByteString.CopyFrom((byte)i),
                        AudioInfo = new AudioInfo { Codec = codec },
                        Sequence = i,
                        StartTimestampNanoseconds = previousTimestampNs + i,
                    }
                };
                await Task.Yield();
            }
        }

        public ValueTask<GetPropertiesResponse> GetProperties(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(new GetPropertiesResponse
            {
                SupportedCodecs = { "pcm16", "mp3" },
                SampleRateHz = 44100,
                NumChannels = 2
            });

        public ValueTask<Geometry[]> GetGeometries(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.FromResult(Geometries("audio_in"));
    }

    internal sealed class FakeAudioOut(ViamResourceName resourceName)
        : FakeComponent(resourceName), IAudioOut, IModularResourceService
    {
        public static Model Model { get; } = new("test", "audio_out", "fake");
        public static SubType SubType { get; } = AudioOutClient.SubType;

        public static byte[]? Played { get; private set; }
        public static AudioInfo? PlayedInfo { get; private set; }
        public static byte[]? Streamed { get; private set; }
        public static AudioInfo? StreamedInfo { get; private set; }
        public static Struct? StreamedExtra { get; private set; }

        public ValueTask Play(ByteString data, AudioInfo? info = null, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            Played = data.ToByteArray();
            PlayedInfo = info;
            return ValueTask.CompletedTask;
        }

        public async ValueTask PlayStream(AudioInfo info, IAsyncEnumerable<ByteString> chunks, Struct? extra = null,
            TimeSpan? timeout = null, CancellationToken cancellationToken = default)
        {
            var played = new List<byte>();
            await foreach (var chunk in chunks.WithCancellation(cancellationToken))
                played.AddRange(chunk);
            Streamed = played.ToArray();
            StreamedInfo = info;
            StreamedExtra = extra;
        }

        public ValueTask<GetPropertiesResponse> GetProperties(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(new GetPropertiesResponse { SupportedCodecs = { "pcm16" } });

        public ValueTask<Geometry[]> GetGeometries(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.FromResult(Geometries("audio_out"));
    }
}
