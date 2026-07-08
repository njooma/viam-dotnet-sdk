using System;

using Grpc.Core;
using Grpc.Core.Interceptors;

namespace Viam.Core.Grpc
{
    /// <summary>
    /// Client interceptor that stamps every outgoing gRPC call with a <c>viam_client</c> metadata
    /// header identifying the SDK language, the SDK version, and the Viam API version. This is
    /// consumed server-side for telemetry. Value format: <c>dotnet;v{sdk};v{api}</c>
    /// (e.g. <c>dotnet;v0.0.25-dev;v0.1.398</c>).
    /// </summary>
    internal sealed class ViamClientHeaderInterceptor : Interceptor
    {
        internal const string HeaderKey = "viam_client";

        /// <summary>
        /// The header value, computed once. A leading "v" is stripped from each version before the
        /// "v{...}" prefix is applied, so a value that already carries one (the API version does)
        /// isn't doubled.
        /// </summary>
        internal static readonly string HeaderValue =
            $"dotnet;v{StripLeadingV(ApiInfo.SdkVersion)};v{StripLeadingV(ApiInfo.ApiVersion)}";

        public override TResponse BlockingUnaryCall<TRequest, TResponse>(
            TRequest request,
            ClientInterceptorContext<TRequest, TResponse> context,
            BlockingUnaryCallContinuation<TRequest, TResponse> continuation) =>
            continuation(request, WithClientHeader(context));

        public override AsyncUnaryCall<TResponse> AsyncUnaryCall<TRequest, TResponse>(
            TRequest request,
            ClientInterceptorContext<TRequest, TResponse> context,
            AsyncUnaryCallContinuation<TRequest, TResponse> continuation) =>
            continuation(request, WithClientHeader(context));

        public override AsyncServerStreamingCall<TResponse> AsyncServerStreamingCall<TRequest, TResponse>(
            TRequest request,
            ClientInterceptorContext<TRequest, TResponse> context,
            AsyncServerStreamingCallContinuation<TRequest, TResponse> continuation) =>
            continuation(request, WithClientHeader(context));

        public override AsyncClientStreamingCall<TRequest, TResponse> AsyncClientStreamingCall<TRequest, TResponse>(
            ClientInterceptorContext<TRequest, TResponse> context,
            AsyncClientStreamingCallContinuation<TRequest, TResponse> continuation) =>
            continuation(WithClientHeader(context));

        public override AsyncDuplexStreamingCall<TRequest, TResponse> AsyncDuplexStreamingCall<TRequest, TResponse>(
            ClientInterceptorContext<TRequest, TResponse> context,
            AsyncDuplexStreamingCallContinuation<TRequest, TResponse> continuation) =>
            continuation(WithClientHeader(context));

        private static ClientInterceptorContext<TRequest, TResponse> WithClientHeader<TRequest, TResponse>(
            ClientInterceptorContext<TRequest, TResponse> context)
            where TRequest : class
            where TResponse : class
        {
            var headers = context.Options.Headers;
            if (headers == null)
            {
                headers = new Metadata();
                var options = context.Options.WithHeaders(headers);
                context = new ClientInterceptorContext<TRequest, TResponse>(context.Method, context.Host, options);
            }

            // Idempotent: don't duplicate on re-entry or clobber a caller-provided value.
            if (headers.Get(HeaderKey) == null)
            {
                headers.Add(HeaderKey, HeaderValue);
            }

            return context;
        }

        private static string StripLeadingV(string version) =>
            version.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? version.Substring(1) : version;
    }
}
