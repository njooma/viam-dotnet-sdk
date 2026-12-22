using System;
using Grpc.Core;

namespace Viam.Core.Utils
{
    internal static class ServerCallContextExtensions
    {
        /// <summary>
        /// The time remaining before the caller's deadline, or null when the caller set no deadline.
        /// </summary>
        /// <remarks>
        /// gRPC reports "no deadline" as <see cref="DateTime.MaxValue"/>; subtracting the current time from it would
        /// hand resources a timeout of roughly 8,000 years, which overflows when turned back into a deadline.
        /// </remarks>
        public static TimeSpan? GetTimeout(this ServerCallContext context) => GetTimeout(context.Deadline, DateTime.UtcNow);

        internal static TimeSpan? GetTimeout(DateTime deadline, DateTime utcNow)
        {
            if (deadline == DateTime.MaxValue)
                return null;
            var remaining = deadline.ToUniversalTime() - utcNow;
            return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
        }
    }
}
