using Viam.Core.Utils;

namespace Viam.Core.Test.Utils
{
    public class ServerCallContextExtensionsTests
    {
        [Test]
        public void NoDeadlineMeansNoTimeout()
        {
            Assert.That(ServerCallContextExtensions.GetTimeout(DateTime.MaxValue, DateTime.UtcNow), Is.Null);
        }

        [Test]
        public void ReturnsRemainingTime()
        {
            var now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            Assert.That(ServerCallContextExtensions.GetTimeout(now.AddSeconds(5), now), Is.EqualTo(TimeSpan.FromSeconds(5)));
        }

        [Test]
        public void ExpiredDeadlineIsZero()
        {
            var now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            Assert.That(ServerCallContextExtensions.GetTimeout(now.AddSeconds(-5), now), Is.EqualTo(TimeSpan.Zero));
        }
    }
}
