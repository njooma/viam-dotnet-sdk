using Grpc.Core;
using Grpc.Core.Interceptors;
using Viam.Core;

namespace Viam.ModularResources.GrpcServices
{
    /// <summary>
    /// Converts exceptions thrown by module and resource handlers into gRPC statuses that carry the exception's
    /// message, instead of the generic "Exception was thrown by handler" <see cref="StatusCode.Unknown"/> status, so
    /// the error is visible to viam-server and the caller.
    /// </summary>
    internal sealed class ExceptionToStatusInterceptor(ILogger<ExceptionToStatusInterceptor> logger) : Interceptor
    {
        public override async Task<TResponse> UnaryServerHandler<TRequest, TResponse>(TRequest request,
            ServerCallContext context, UnaryServerMethod<TRequest, TResponse> continuation)
        {
            try
            {
                return await continuation(request, context);
            }
            catch (Exception ex) when (ex is not RpcException)
            {
                throw Translate(ex, context);
            }
        }

        public override async Task ServerStreamingServerHandler<TRequest, TResponse>(TRequest request,
            IServerStreamWriter<TResponse> responseStream, ServerCallContext context,
            ServerStreamingServerMethod<TRequest, TResponse> continuation)
        {
            try
            {
                await continuation(request, responseStream, context);
            }
            catch (Exception ex) when (ex is not RpcException)
            {
                throw Translate(ex, context);
            }
        }

        public override async Task<TResponse> ClientStreamingServerHandler<TRequest, TResponse>(
            IAsyncStreamReader<TRequest> requestStream, ServerCallContext context,
            ClientStreamingServerMethod<TRequest, TResponse> continuation)
        {
            try
            {
                return await continuation(requestStream, context);
            }
            catch (Exception ex) when (ex is not RpcException)
            {
                throw Translate(ex, context);
            }
        }

        public override async Task DuplexStreamingServerHandler<TRequest, TResponse>(
            IAsyncStreamReader<TRequest> requestStream, IServerStreamWriter<TResponse> responseStream,
            ServerCallContext context, DuplexStreamingServerMethod<TRequest, TResponse> continuation)
        {
            try
            {
                await continuation(requestStream, responseStream, context);
            }
            catch (Exception ex) when (ex is not RpcException)
            {
                throw Translate(ex, context);
            }
        }

        private RpcException Translate(Exception ex, ServerCallContext context)
        {
            var code = ToStatusCode(ex, context.CancellationToken.IsCancellationRequested);
            if (code is StatusCode.Cancelled)
                logger.LogDebug(ex, "{Method} was cancelled", context.Method);
            else
                logger.LogError(ex, "{Method} failed", context.Method);
            return new RpcException(new Status(code, ex.Message, ex));
        }

        internal static StatusCode ToStatusCode(Exception ex, bool callCancelled) => ex switch
        {
            OperationCanceledException when callCancelled => StatusCode.Cancelled,
            TimeoutException => StatusCode.DeadlineExceeded,
            NotImplementedException or NotSupportedException => StatusCode.Unimplemented,
            ArgumentException or ValidationException or FormatException => StatusCode.InvalidArgument,
            ResourceNotFoundException or ComponentNotFoundException or ResourceCreatorRegistrationNotFoundException
                or MissingDependencyException or KeyNotFoundException => StatusCode.NotFound,
            ResourceAlreadyRegisteredException => StatusCode.AlreadyExists,
            ObjectDisposedException => StatusCode.Unavailable,
            InvalidOperationException => StatusCode.FailedPrecondition,
            _ => StatusCode.Unknown
        };
    }
}
