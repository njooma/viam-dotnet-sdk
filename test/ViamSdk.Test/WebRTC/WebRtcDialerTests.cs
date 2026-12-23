using System.Diagnostics;
using System.Runtime.InteropServices;

using Microsoft.Extensions.Logging.Abstractions;

using Viam.Client.WebRTC;
using Viam.Core.Grpc;

namespace Viam.Core.Test.WebRTC
{
    public class WebRtcDialerTests
    {
        private static readonly IntPtr Runtime = new(42);

        private sealed class FakeRustUtils : IRustUtils
        {
            public Func<string> OnDial { get; set; } = () => Path.Combine(Path.GetTempPath(), "viam-test-proxy.sock");
            public Func<IntPtr> OnInit { get; set; } = () => Runtime;
            public int FreeCount;
            public readonly TaskCompletionSource Freed = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public IntPtr InitRustRuntime() => OnInit();

            public int FreeRustRuntime(IntPtr runtime)
            {
                Assert.That(runtime, Is.EqualTo(Runtime));
                Interlocked.Increment(ref FreeCount);
                Freed.TrySetResult();
                return 0;
            }

            public NativeDialOptions? Options { get; private set; }

            public string Dial(string uri, string? entity, string? type, string? payload, bool allowInsecure,
                float timeout, IntPtr runtime, NativeDialOptions options)
            {
                Options = options;
                return OnDial();
            }
        }

        private static WebRtcDialOptions Options() =>
            new(WebRtcDialer.DefaultSignalingAddress,
                "my-bot.abc.viam.cloud",
                new GrpcDialOptions(WebRtcDialer.DefaultSignalingAddress, false, null, 443),
                false,
                false,
                new ApiCredentials("key", "key-id"),
                TimeSpan.FromSeconds(30),
                null,
                null,
                null);

        private static WebRtcDialer Dialer(IRustUtils rustUtils) =>
            new(NullLogger<WebRtcDialer>.Instance, NullLoggerFactory.Instance, rustUtils);

        [Test]
        public async Task CancellingStopsWaitingAndFreesTheRuntimeOnceTheDialReturns()
        {
            using var release = new ManualResetEventSlim();
            var rust = new FakeRustUtils
            {
                OnDial = () =>
                {
                    release.Wait();
                    return "/tmp/proxy.sock";
                }
            };
            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

            var stopwatch = Stopwatch.StartNew();
            Assert.That(async () => await Dialer(rust).DialDirectAsync(Options(), cts.Token),
                Throws.InstanceOf<OperationCanceledException>());
            Assert.That(stopwatch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(5)));

            // The runtime is still in use by the blocked native call, so it can't be freed yet.
            await Task.Delay(100);
            Assert.That(rust.FreeCount, Is.Zero);

            release.Set();
            await rust.Freed.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.That(rust.FreeCount, Is.EqualTo(1));
        }

        [Test]
        public void ANativeDialFailureFreesTheRuntimeAndKeepsTheMessage()
        {
            var rust = new FakeRustUtils
            {
                OnDial = () => throw new WebRtcDialException("Failed to dial my-bot.abc.viam.cloud over WebRTC.")
            };

            var ex = Assert.ThrowsAsync<WebRtcDialException>(async () =>
                await Dialer(rust).DialDirectAsync(Options()));
            Assert.That(ex!.Message, Does.Contain("my-bot.abc.viam.cloud"));
            Assert.That(rust.FreeCount, Is.EqualTo(1));
        }

        [Test]
        public void AMissingNativeLibraryExplainsHowToDialWithoutWebRtc()
        {
            var rust = new FakeRustUtils { OnInit = () => throw new DllNotFoundException("libviam_rust_utils") };

            var ex = Assert.ThrowsAsync<PlatformNotSupportedException>(async () =>
                await Dialer(rust).DialDirectAsync(Options()));
            Assert.That(ex!.Message, Does.Contain("SetDisableWebRtc"));
        }

        [Test]
        public async Task DisposingTheChannelFreesTheRuntimeOnce()
        {
            var rust = new FakeRustUtils();
            var channel = await Dialer(rust).DialDirectAsync(Options());
            Assert.That(rust.FreeCount, Is.Zero);

            channel.Dispose();
            channel.Dispose();
            Assert.That(rust.FreeCount, Is.EqualTo(1));
        }

        [TestCase("linux", Architecture.X64, "linux-x64")]
        [TestCase("linux-musl", Architecture.Arm64, "linux-musl-arm64")]
        [TestCase("linux", Architecture.Arm, "linux-arm")]
        [TestCase("win", Architecture.Arm64, "win-arm64")]
        [TestCase("osx", Architecture.Arm64, "osx-arm64")]
        public void ComputesThePortableRuntimeIdentifier(string os, Architecture architecture, string expected)
        {
            Assert.That(ViamRustUtils.GetPortableRuntimeIdentifier(os, architecture), Is.EqualTo(expected));
        }

        [Test]
        public void LooksInTheRuntimesFolderThenNextToTheApp()
        {
            var paths = ViamRustUtils.GetCandidatePaths(["/app", "/app"], "libviam_rust_utils.so",
                "ubuntu.24.04-x64", "linux-x64").ToArray();

            Assert.That(paths, Is.EqualTo(new[]
            {
                Path.Combine("/app", "runtimes", "ubuntu.24.04-x64", "native", "libviam_rust_utils.so"),
                Path.Combine("/app", "runtimes", "linux-x64", "native", "libviam_rust_utils.so"),
                Path.Combine("/app", "libviam_rust_utils.so"),
            }));
        }

        [Test]
        public void LoadsTheBundledNativeLibrary()
        {
            var rid = ViamRustUtils.GetPortableRuntimeIdentifier();
            var fileName = ViamRustUtils.GetLibraryFileName();
            Assume.That(fileName, Is.Not.Null);
            Assume.That(
                File.Exists(Path.Combine(AppContext.BaseDirectory, "runtimes", rid!, "native", fileName!)),
                $"No bundled libviam_rust_utils for {rid}");

            var runtime = ViamRustUtils.InitRustRuntime();
            Assert.That(runtime, Is.Not.EqualTo(IntPtr.Zero));
            try
            {
                // Nothing is listening here, so the dial fails, but only after every native entry point the dialer
                // uses (the options handle and its setters, the dial and freeing its result) has been bound.
                Assert.Throws<WebRtcDialException>(() => ViamRustUtils.Dial("127.0.0.1:1", null, null, null, true, 2,
                    runtime, new NativeDialOptions(ForceRelay: true, TurnUri: "turn:turn.viam.com:443")));
            }
            finally
            {
                ViamRustUtils.FreeRustRuntime(runtime);
            }
        }

        [Test]
        public async Task PassesTheIceOptionsToTheNativeDialer()
        {
            var rust = new FakeRustUtils();
            var options = Options() with { ForceRelay = true, TurnUri = "turn:turn.viam.com:443" };

            try
            {
                using var channel = await Dialer(rust).DialDirectAsync(options);
            }
            catch (WebRtcDialException)
            {
                // There's no proxy at the fake's path, which doesn't matter here.
            }

            Assert.That(rust.Options, Is.EqualTo(new NativeDialOptions(true, false, "turn:turn.viam.com:443")));
        }

        [Test]
        public void ForcingRelayAndP2PTogetherIsRejectedBeforeDialing()
        {
            var rust = new FakeRustUtils { OnInit = () => throw new AssertionException("Should not start a runtime") };
            var options = Options() with { ForceRelay = true, ForceP2P = true };

            Assert.ThrowsAsync<ArgumentException>(async () => await Dialer(rust).DialDirectAsync(options));
        }
    }
}
