using System.Text;
using Viam.Core.Grpc;

namespace Viam.Core.Test.Grpc
{
    public class AccessTokenProviderTests
    {
        private sealed class ManualTimeProvider(DateTimeOffset now) : TimeProvider
        {
            public DateTimeOffset Now { get; set; } = now;
            public override DateTimeOffset GetUtcNow() => Now;
        }

        private static string Jwt(DateTimeOffset? expiry)
        {
            static string B64(string s) => Convert.ToBase64String(Encoding.UTF8.GetBytes(s))
                .TrimEnd('=').Replace('+', '-').Replace('/', '_');
            var payload = expiry.HasValue ? $"{{\"sub\":\"x\",\"exp\":{expiry.Value.ToUnixTimeSeconds()}}}" : "{\"sub\":\"x\"}";
            return $"{B64("{\"alg\":\"none\"}")}.{B64(payload)}.sig";
        }

        [Test]
        public async Task AuthenticatesOnceAndCachesToken()
        {
            var calls = 0;
            var provider = new AccessTokenProvider(_ => { calls++; return Task.FromResult(Jwt(null)); });

            var first = await provider.GetTokenAsync();
            var second = await provider.GetTokenAsync();

            Assert.That(second, Is.EqualTo(first));
            Assert.That(calls, Is.EqualTo(1));
        }

        [Test]
        public async Task ConcurrentCallersShareOneAuthentication()
        {
            var calls = 0;
            var gate = new TaskCompletionSource();
            var provider = new AccessTokenProvider(async _ =>
            {
                Interlocked.Increment(ref calls);
                await gate.Task;
                return Jwt(null);
            });

            var tasks = Enumerable.Range(0, 10).Select(_ => provider.GetTokenAsync().AsTask()).ToArray();
            gate.SetResult();
            await Task.WhenAll(tasks);

            Assert.That(calls, Is.EqualTo(1));
        }

        [Test]
        public async Task RefreshesTokenBeforeExpiry()
        {
            var clock = new ManualTimeProvider(DateTimeOffset.UnixEpoch.AddYears(50));
            var calls = 0;
            var provider = new AccessTokenProvider(_ =>
            {
                calls++;
                return Task.FromResult(Jwt(clock.Now.AddMinutes(10)));
            }, clock);

            await provider.GetTokenAsync();
            clock.Now = clock.Now.AddMinutes(5);
            await provider.GetTokenAsync();
            Assert.That(calls, Is.EqualTo(1));

            // Within the refresh margin of the expiry.
            clock.Now = clock.Now.AddMinutes(5) - AccessTokenProvider.RefreshMargin;
            await provider.GetTokenAsync();
            Assert.That(calls, Is.EqualTo(2));
        }

        [Test]
        public async Task InvalidateForcesReauthentication()
        {
            var calls = 0;
            var provider = new AccessTokenProvider(_ => { calls++; return Task.FromResult(Jwt(null)); });

            await provider.GetTokenAsync();
            provider.Invalidate();
            await provider.GetTokenAsync();

            Assert.That(calls, Is.EqualTo(2));
        }

        [Test]
        public void ParsesJwtExpiry()
        {
            var expiry = DateTimeOffset.FromUnixTimeSeconds(2_000_000_000);
            Assert.That(AccessTokenProvider.TryGetExpiry(Jwt(expiry)), Is.EqualTo(expiry));
            Assert.That(AccessTokenProvider.TryGetExpiry(Jwt(null)), Is.Null);
            Assert.That(AccessTokenProvider.TryGetExpiry("not-a-jwt"), Is.Null);
            Assert.That(AccessTokenProvider.TryGetExpiry("a.!!!.c"), Is.Null);
        }

        [Test]
        public void DetectsAuthServiceCalls()
        {
            Assert.That(GrpcDialer.IsAuthServiceCall("https://host:8080/proto.rpc.v1.AuthService"), Is.True);
            Assert.That(GrpcDialer.IsAuthServiceCall("https://host:8080/viam.robot.v1.RobotService"), Is.False);
        }
    }
}
