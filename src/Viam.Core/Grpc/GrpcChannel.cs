using System.Threading.Tasks;
using Grpc.Core;
using Grpc.Core.Interceptors;

namespace Viam.Core.Grpc
{
    public class GrpcChannel : ViamChannel
    {
        private readonly global::Grpc.Net.Client.GrpcChannel _channel;
        private readonly AccessTokenProvider? _tokenProvider;

        public GrpcChannel(global::Grpc.Net.Client.GrpcChannel channel, string remote)
            : this(channel, remote, null)
        {
        }

        internal GrpcChannel(global::Grpc.Net.Client.GrpcChannel channel, string remote,
            AccessTokenProvider? tokenProvider)
            : base(remote)
        {
            _channel = channel;
            _tokenProvider = tokenProvider;
        }

        protected override CallInvoker GetCallInvoker()
        {
            var invoker = _channel.CreateCallInvoker();
            return _tokenProvider == null
                ? invoker
                : invoker.Intercept(new InvalidateTokenOnUnauthenticatedInterceptor(_tokenProvider));
        }

        public override void Dispose() => _channel.Dispose();
    }

    /// <summary>
    /// Drops the cached access token when the server rejects a call as unauthenticated (for example because the
    /// token was revoked or expired early), so that the next call re-authenticates.
    /// </summary>
    internal sealed class InvalidateTokenOnUnauthenticatedInterceptor(AccessTokenProvider tokenProvider) : Interceptor
    {
        public override AsyncUnaryCall<TResponse> AsyncUnaryCall<TRequest, TResponse>(TRequest request,
            ClientInterceptorContext<TRequest, TResponse> context,
            AsyncUnaryCallContinuation<TRequest, TResponse> continuation)
        {
            var call = continuation(request, context);
            return new AsyncUnaryCall<TResponse>(Observe(call.ResponseAsync), call.ResponseHeadersAsync,
                call.GetStatus, call.GetTrailers, call.Dispose);
        }

        private async Task<TResponse> Observe<TResponse>(Task<TResponse> response)
        {
            try
            {
                return await response.ConfigureAwait(false);
            }
            catch (RpcException ex) when (ex.StatusCode == StatusCode.Unauthenticated)
            {
                tokenProvider.Invalidate();
                throw;
            }
        }
    }
}
