namespace Viam.Core.Grpc
{
    /// <summary>
    /// Credentials used to authenticate with a machine or with Viam.
    /// </summary>
    /// <param name="Type">The credential type, such as <c>api-key</c> or <c>robot-secret</c>.</param>
    /// <param name="Payload">The secret.</param>
    /// <param name="AuthEntity">
    /// The entity to authenticate as. When empty, the address being dialed is used.
    /// </param>
    public record Credentials(string Type, string Payload, string AuthEntity)
    {
        /// <summary>
        /// The <see cref="Type"/> of credentials that are an existing access token rather than a secret to exchange for
        /// one.
        /// </summary>
        public const string AccessTokenType = "access-token";

        /// <summary>
        /// Whether these credentials are an access token, sent as-is in the authorization header without calling the
        /// auth service.
        /// </summary>
        public bool IsAccessToken => Type == AccessTokenType;

        public Credentials ToSignalingCredentials(string authEntity) => new(Type, Payload, authEntity);
        public override string ToString() => $"{Type}:{AuthEntity}:<redacted>";
    }

    public record ApiCredentials(string apiKey, string apiKeyId) : Credentials("api-key", apiKey, apiKeyId)
    {
        public override string ToString() => $"{Type}:{AuthEntity}:<redacted>";
    }

    /// <summary>
    /// An existing access token (for example one obtained from the Viam CLI or an OAuth flow). It is sent as a bearer
    /// token on every call, without calling the auth service, so it must still be valid for as long as the connection
    /// is used.
    /// </summary>
    /// <param name="AccessToken">The access token.</param>
    public record AccessTokenCredentials(string AccessToken) : Credentials(AccessTokenType, AccessToken, "")
    {
        public override string ToString() => $"{Type}:<redacted>";
    }
}
