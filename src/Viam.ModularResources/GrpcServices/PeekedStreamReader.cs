using Grpc.Core;

namespace Viam.ModularResources.GrpcServices
{
    /// <summary>
    /// A request stream whose first message has already been read (to find the resource a streaming call is
    /// addressed to). It returns that message first, then the rest of the stream.
    /// </summary>
    internal sealed class PeekedStreamReader<T>(T first, IAsyncStreamReader<T> inner) : IAsyncStreamReader<T>
    {
        private bool _returnedFirst;
        private bool _onFirst;

        public T Current => _onFirst ? first : inner.Current;

        public async Task<bool> MoveNext(CancellationToken cancellationToken)
        {
            if (!_returnedFirst)
            {
                _returnedFirst = true;
                _onFirst = true;
                return true;
            }

            _onFirst = false;
            return await inner.MoveNext(cancellationToken).ConfigureAwait(false);
        }
    }
}
