using Grpc.Core;
using Viam.App.V1;
using Viam.Common.V1;
using Viam.Core.App;

namespace Viam.Core.Test.App
{
    public class AppClientLogTests
    {
        /// <summary>
        /// Answers TailRobotPartLogs with the given batches of logs, and records the request.
        /// </summary>
        private sealed class TailingCallInvoker(params LogEntry[][] batches) : CallInvoker
        {
            public TailRobotPartLogsRequest? Request { get; private set; }
            public bool Disposed { get; private set; }

            public override AsyncServerStreamingCall<TResponse> AsyncServerStreamingCall<TRequest, TResponse>(
                Method<TRequest, TResponse> method, string? host, CallOptions options, TRequest request)
            {
                Assert.That(method.FullName, Is.EqualTo("/viam.app.v1.AppService/TailRobotPartLogs"));
                Request = (TailRobotPartLogsRequest)(object)request!;
                var responses = batches.Select(b => (TResponse)(object)new TailRobotPartLogsResponse { Logs = { b } });
                return new AsyncServerStreamingCall<TResponse>(new Reader<TResponse>(responses),
                    Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => [], () => Disposed = true);
            }

            public override AsyncUnaryCall<TResponse> AsyncUnaryCall<TRequest, TResponse>(
                Method<TRequest, TResponse> method, string? host, CallOptions options, TRequest request) =>
                throw new NotSupportedException();

            public override TResponse BlockingUnaryCall<TRequest, TResponse>(Method<TRequest, TResponse> method,
                string? host, CallOptions options, TRequest request) => throw new NotSupportedException();

            public override AsyncClientStreamingCall<TRequest, TResponse> AsyncClientStreamingCall<TRequest, TResponse>(
                Method<TRequest, TResponse> method, string? host, CallOptions options) => throw new NotSupportedException();

            public override AsyncDuplexStreamingCall<TRequest, TResponse> AsyncDuplexStreamingCall<TRequest, TResponse>(
                Method<TRequest, TResponse> method, string? host, CallOptions options) => throw new NotSupportedException();

            private sealed class Reader<T>(IEnumerable<T> responses) : IAsyncStreamReader<T>
            {
                private readonly IEnumerator<T> _responses = responses.GetEnumerator();
                public T Current => _responses.Current;
                public Task<bool> MoveNext(CancellationToken cancellationToken) => Task.FromResult(_responses.MoveNext());
            }
        }

        private static LogEntry Log(string message) => new() { Message = message };

        [Test]
        public async Task TailRobotPartLogsYieldsEachBatch()
        {
            var invoker = new TailingCallInvoker([Log("a"), Log("b")], [Log("c")]);
            var client = new AppClient(new AppService.AppServiceClient(invoker));

            var batches = new List<string[]>();
            await foreach (var batch in client.TailRobotPartLogs("part-1", errorsOnly: false, filter: "motor"))
                batches.Add(batch.Select(l => l.Message).ToArray());

            Assert.That(batches, Is.EqualTo(new[] { new[] { "a", "b" }, new[] { "c" } }));
            Assert.That(invoker.Request!.Id, Is.EqualTo("part-1"));
            Assert.That(invoker.Request.ErrorsOnly, Is.False);
            Assert.That(invoker.Request.Filter, Is.EqualTo("motor"));
            Assert.That(invoker.Disposed, Is.True);
        }

        [Test]
        public async Task TailRobotPartLogsStopsAtAnEmptyBatch()
        {
            var invoker = new TailingCallInvoker([Log("a")], [], [Log("never")]);
            var client = new AppClient(new AppService.AppServiceClient(invoker));

            var messages = new List<string>();
            await foreach (var batch in client.TailRobotPartLogs("part-1"))
                messages.AddRange(batch.Select(l => l.Message));

            Assert.That(messages, Is.EqualTo(new[] { "a" }));
            // By default, only errors are streamed and no filter is sent.
            Assert.That(invoker.Request!.ErrorsOnly, Is.True);
            Assert.That(invoker.Request.HasFilter, Is.False);
            Assert.That(invoker.Disposed, Is.True);
        }
    }
}
