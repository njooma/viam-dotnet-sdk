using System;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Viam.Core.Grpc
{
    /// <summary>
    /// Obtains and caches the access token used to authenticate calls to a machine or to app.viam.com.
    /// The token is fetched once and reused until shortly before it expires (or until a call is rejected as
    /// unauthenticated), rather than authenticating on every call.
    /// </summary>
    internal sealed class AccessTokenProvider(Func<CancellationToken, Task<string>> authenticate, TimeProvider? timeProvider = null)
    {
        /// <summary>
        /// Refresh the token this long before it expires so that in-flight calls don't race the expiry.
        /// </summary>
        internal static readonly TimeSpan RefreshMargin = TimeSpan.FromSeconds(30);

        private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;
        private readonly SemaphoreSlim _lock = new(1, 1);
        private string? _token;
        private DateTimeOffset? _expiresAt;

        public async ValueTask<string> GetTokenAsync(CancellationToken cancellationToken = default)
        {
            var token = _token;
            if (token != null && !IsExpiring(_expiresAt))
                return token;

            await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                // Another caller may have refreshed the token while we waited.
                if (_token != null && !IsExpiring(_expiresAt))
                    return _token;

                var newToken = await authenticate(cancellationToken).ConfigureAwait(false);
                _expiresAt = TryGetExpiry(newToken);
                _token = newToken;
                return newToken;
            }
            finally
            {
                _lock.Release();
            }
        }

        /// <summary>
        /// Discard the cached token, for example after the server rejected it, so the next call re-authenticates.
        /// </summary>
        public void Invalidate(string? rejectedToken = null)
        {
            if (rejectedToken == null || rejectedToken == _token)
            {
                _token = null;
                _expiresAt = null;
            }
        }

        private bool IsExpiring(DateTimeOffset? expiresAt) =>
            expiresAt.HasValue && _timeProvider.GetUtcNow() >= expiresAt.Value - RefreshMargin;

        /// <summary>
        /// Read the <c>exp</c> claim of a JWT access token. Returns null when the token is not a JWT or carries no
        /// expiry, in which case it is cached until a call is rejected.
        /// </summary>
        internal static DateTimeOffset? TryGetExpiry(string token)
        {
            var parts = token.Split('.');
            if (parts.Length < 2)
                return null;

            try
            {
                var payload = parts[1].Replace('-', '+').Replace('_', '/');
                payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
                var json = Encoding.UTF8.GetString(Convert.FromBase64String(payload));
                using var document = JsonDocument.Parse(json);
                if (document.RootElement.ValueKind == JsonValueKind.Object
                    && document.RootElement.TryGetProperty("exp", out var exp)
                    && exp.TryGetInt64(out var seconds))
                {
                    return DateTimeOffset.FromUnixTimeSeconds(seconds);
                }
            }
            catch (FormatException)
            {
            }
            catch (JsonException)
            {
            }
            catch (ArgumentOutOfRangeException)
            {
            }

            return null;
        }
    }
}
