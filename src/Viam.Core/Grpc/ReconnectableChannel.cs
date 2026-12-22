using System;
using System.Threading;
using Grpc.Core;
using Grpc.Core.Interceptors;

namespace Viam.Core.Grpc
{
    /// <summary>
    /// A channel whose underlying connection can be replaced after the connection to the machine is lost. Clients
    /// created on this channel keep working after a reconnect because every call is routed to the current connection.
    /// </summary>
    internal sealed class ReconnectableChannel : ViamChannel
    {
        private ViamChannel _inner;
        private CallInvoker _innerInvoker;
        private int _disposed;

        public ReconnectableChannel(ViamChannel inner) : base(inner.Target)
        {
            _inner = inner;
            _innerInvoker = inner.CreateRawCallInvoker();
        }

        public ViamChannel Current => Volatile.Read(ref _inner);

        /// <summary>
        /// An interceptor applied to every call made through this channel (used to attach session metadata).
        /// Must be set before any client is created on the channel.
        /// </summary>
        public Interceptor? Interceptor { get; set; }

        /// <summary>
        /// Route all future calls to <paramref name="newInner"/> and dispose the previous connection.
        /// </summary>
        public void Replace(ViamChannel newInner)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) == 1, this);
            var newInvoker = newInner.CreateRawCallInvoker();
            var old = Interlocked.Exchange(ref _inner, newInner);
            Volatile.Write(ref _innerInvoker, newInvoker);
            if (!ReferenceEquals(old, newInner))
                old.Dispose();
        }

        protected override CallInvoker GetCallInvoker() =>
            Interceptor == null ? new DelegatingCallInvoker(this) : new DelegatingCallInvoker(this).Intercept(Interceptor);

        /// <summary>
        /// A call invoker that routes to the current connection without <see cref="Interceptor"/>.
        /// </summary>
        public CallInvoker CreateUninterceptedCallInvoker() =>
            new DelegatingCallInvoker(this).Intercept(new ViamClientHeaderInterceptor());

        public override void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 1)
                return;
            Volatile.Read(ref _inner).Dispose();
        }

        public override string ToString() => Volatile.Read(ref _inner).ToString();

        private sealed class DelegatingCallInvoker(ReconnectableChannel channel) : CallInvoker
        {
            private CallInvoker Inner => Volatile.Read(ref channel._innerInvoker);

            public override TResponse BlockingUnaryCall<TRequest, TResponse>(Method<TRequest, TResponse> method,
                string? host, CallOptions options, TRequest request) =>
                Inner.BlockingUnaryCall(method, host, options, request);

            public override AsyncUnaryCall<TResponse> AsyncUnaryCall<TRequest, TResponse>(
                Method<TRequest, TResponse> method, string? host, CallOptions options, TRequest request) =>
                Inner.AsyncUnaryCall(method, host, options, request);

            public override AsyncServerStreamingCall<TResponse> AsyncServerStreamingCall<TRequest, TResponse>(
                Method<TRequest, TResponse> method, string? host, CallOptions options, TRequest request) =>
                Inner.AsyncServerStreamingCall(method, host, options, request);

            public override AsyncClientStreamingCall<TRequest, TResponse> AsyncClientStreamingCall<TRequest, TResponse>(
                Method<TRequest, TResponse> method, string? host, CallOptions options) =>
                Inner.AsyncClientStreamingCall(method, host, options);

            public override AsyncDuplexStreamingCall<TRequest, TResponse> AsyncDuplexStreamingCall<TRequest, TResponse>(
                Method<TRequest, TResponse> method, string? host, CallOptions options) =>
                Inner.AsyncDuplexStreamingCall(method, host, options);
        }
    }
}
