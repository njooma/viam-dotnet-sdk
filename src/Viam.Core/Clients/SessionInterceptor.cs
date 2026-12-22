using System;
using System.Threading.Tasks;
using Grpc.Core;
using Grpc.Core.Interceptors;

namespace Viam.Core.Clients
{
    /// <summary>
    /// Attaches the current session id to calls of heartbeat-monitored methods, and resets the session when the
    /// machine reports that it expired.
    /// </summary>
    internal sealed class SessionInterceptor(SessionManager sessions) : Interceptor
    {
        public override TResponse BlockingUnaryCall<TRequest, TResponse>(TRequest request,
            ClientInterceptorContext<TRequest, TResponse> context,
            BlockingUnaryCallContinuation<TRequest, TResponse> continuation)
        {
            if (!sessions.RequiresSession(context.Method.FullName))
                return continuation(request, context);

            var sessionId = sessions.GetSessionIdAsync(context.Options.CancellationToken).AsTask()
                .GetAwaiter().GetResult();
            try
            {
                return continuation(request, WithSession(context, sessionId));
            }
            catch (RpcException ex) when (IsSessionExpired(ex))
            {
                sessions.ResetAsync().AsTask().GetAwaiter().GetResult();
                throw;
            }
        }

        public override AsyncUnaryCall<TResponse> AsyncUnaryCall<TRequest, TResponse>(TRequest request,
            ClientInterceptorContext<TRequest, TResponse> context,
            AsyncUnaryCallContinuation<TRequest, TResponse> continuation)
        {
            if (!sessions.RequiresSession(context.Method.FullName))
                return continuation(request, context);

            var call = StartAsync();
            return new AsyncUnaryCall<TResponse>(
                ResponseAsync(),
                HeadersAsync(),
                () => call.IsCompletedSuccessfully ? call.Result.GetStatus() : FailedStatus(call),
                () => call.IsCompletedSuccessfully ? call.Result.GetTrailers() : [],
                () => call.ContinueWith(t =>
                {
                    if (t.IsCompletedSuccessfully)
                        t.Result.Dispose();
                }, TaskScheduler.Default));

            async Task<AsyncUnaryCall<TResponse>> StartAsync()
            {
                var sessionId = await sessions.GetSessionIdAsync(context.Options.CancellationToken)
                    .ConfigureAwait(false);
                return continuation(request, WithSession(context, sessionId));
            }

            async Task<TResponse> ResponseAsync()
            {
                try
                {
                    return await (await call.ConfigureAwait(false)).ResponseAsync.ConfigureAwait(false);
                }
                catch (RpcException ex) when (IsSessionExpired(ex))
                {
                    await sessions.ResetAsync().ConfigureAwait(false);
                    throw;
                }
            }

            async Task<Metadata> HeadersAsync() =>
                await (await call.ConfigureAwait(false)).ResponseHeadersAsync.ConfigureAwait(false);
        }

        private static Status FailedStatus(Task task) =>
            task.Exception?.InnerException is RpcException rpc
                ? rpc.Status
                : new Status(StatusCode.Unknown, task.Exception?.InnerException?.Message ?? "Call did not start");

        internal static bool IsSessionExpired(RpcException ex) =>
            ex.StatusCode == StatusCode.InvalidArgument && ex.Status.Detail == SessionManager.SessionExpiredMessage;

        private static ClientInterceptorContext<TRequest, TResponse> WithSession<TRequest, TResponse>(
            ClientInterceptorContext<TRequest, TResponse> context, string? sessionId)
            where TRequest : class
            where TResponse : class
        {
            if (string.IsNullOrEmpty(sessionId))
                return context;

            var headers = context.Options.Headers ?? new Metadata();
            if (headers.Get(SessionManager.SessionMetadataKey) == null)
                headers.Add(SessionManager.SessionMetadataKey, sessionId);
            return new ClientInterceptorContext<TRequest, TResponse>(context.Method, context.Host,
                context.Options.WithHeaders(headers));
        }
    }
}
