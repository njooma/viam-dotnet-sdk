using Google.Protobuf;
using Grpc.Core;

namespace Viam.Core.Test.App
{
    /// <summary>
    /// A call invoker that records every request (including each message of a client stream) and the options of every
    /// call, and answers with canned responses: the queued response of the expected type if there is one, otherwise
    /// an empty response. Server-streaming calls answer with the queued stream of the expected type.
    /// </summary>
    internal sealed class FakeCallInvoker : CallInvoker
    {
        private readonly Dictionary<Type, Queue<object>> _responses = [];
        private readonly Dictionary<Type, Queue<object[]>> _streams = [];

        /// <summary>Every request message, in the order sent.</summary>
        public List<IMessage> Requests { get; } = [];

        /// <summary>The full method name and options of every call, in the order made.</summary>
        public List<(string Method, CallOptions Options)> Calls { get; } = [];

        /// <summary>Answer the next call returning <typeparamref name="TResponse"/> with <paramref name="response"/>.</summary>
        public FakeCallInvoker Respond<TResponse>(TResponse response) where TResponse : IMessage
        {
            if (!_responses.TryGetValue(typeof(TResponse), out var queue))
                _responses[typeof(TResponse)] = queue = new Queue<object>();
            queue.Enqueue(response);
            return this;
        }

        /// <summary>Answer the next server-streaming call of <typeparamref name="TResponse"/> with <paramref name="responses"/>.</summary>
        public FakeCallInvoker RespondStream<TResponse>(params TResponse[] responses) where TResponse : IMessage
        {
            if (!_streams.TryGetValue(typeof(TResponse), out var queue))
                _streams[typeof(TResponse)] = queue = new Queue<object[]>();
            queue.Enqueue(responses.Cast<object>().ToArray());
            return this;
        }

        /// <summary>The single request of type <typeparamref name="T"/>.</summary>
        public T Single<T>() where T : IMessage => Requests.OfType<T>().Single();

        private TResponse NextResponse<TResponse>() =>
            _responses.TryGetValue(typeof(TResponse), out var queue) && queue.Count > 0
                ? (TResponse)queue.Dequeue()
                : Activator.CreateInstance<TResponse>();

        public override AsyncUnaryCall<TResponse> AsyncUnaryCall<TRequest, TResponse>(
            Method<TRequest, TResponse> method, string? host, CallOptions options, TRequest request)
        {
            Calls.Add((method.FullName, options));
            Requests.Add((IMessage)request);
            return new AsyncUnaryCall<TResponse>(Task.FromResult(NextResponse<TResponse>()),
                Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => [], () => { });
        }

        public override AsyncServerStreamingCall<TResponse> AsyncServerStreamingCall<TRequest, TResponse>(
            Method<TRequest, TResponse> method, string? host, CallOptions options, TRequest request)
        {
            Calls.Add((method.FullName, options));
            Requests.Add((IMessage)request);
            var responses = _streams.TryGetValue(typeof(TResponse), out var queue) && queue.Count > 0
                ? queue.Dequeue().Cast<TResponse>()
                : [];
            return new AsyncServerStreamingCall<TResponse>(new StreamReader<TResponse>(responses),
                Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => [], () => { });
        }

        public override AsyncClientStreamingCall<TRequest, TResponse> AsyncClientStreamingCall<TRequest, TResponse>(
            Method<TRequest, TResponse> method, string? host, CallOptions options)
        {
            Calls.Add((method.FullName, options));
            var response = NextResponse<TResponse>();
            var writer = new StreamWriter<TRequest>(this);
            var result = writer.Completed.ContinueWith(_ => response, TaskScheduler.Default);
            return new AsyncClientStreamingCall<TRequest, TResponse>(writer, result,
                Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => [], () => { });
        }

        public override TResponse BlockingUnaryCall<TRequest, TResponse>(Method<TRequest, TResponse> method,
            string? host, CallOptions options, TRequest request) => throw new NotSupportedException();

        public override AsyncDuplexStreamingCall<TRequest, TResponse> AsyncDuplexStreamingCall<TRequest, TResponse>(
            Method<TRequest, TResponse> method, string? host, CallOptions options) => throw new NotSupportedException();

        private sealed class StreamReader<T>(IEnumerable<T> items) : IAsyncStreamReader<T>
        {
            private readonly IEnumerator<T> _items = items.GetEnumerator();

            public T Current => _items.Current;

            public Task<bool> MoveNext(CancellationToken cancellationToken) => Task.FromResult(_items.MoveNext());
        }

        private sealed class StreamWriter<T>(FakeCallInvoker invoker) : IClientStreamWriter<T>
        {
            private readonly TaskCompletionSource _completed = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public Task Completed => _completed.Task;

            public WriteOptions? WriteOptions { get; set; }

            public Task WriteAsync(T message)
            {
                if (_completed.Task.IsCompleted)
                    throw new InvalidOperationException("The request stream is already complete");
                invoker.Requests.Add((IMessage)message!);
                return Task.CompletedTask;
            }

            public Task CompleteAsync()
            {
                _completed.TrySetResult();
                return Task.CompletedTask;
            }
        }
    }
}
