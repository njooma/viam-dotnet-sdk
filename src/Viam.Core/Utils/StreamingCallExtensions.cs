using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using Viam.Core.Logging;

namespace Viam.Core.Utils
{
    internal static class StreamingCallExtensions
    {
        /// <summary>
        /// Read every response of a server-streaming call, logging the invocation the way unary client methods do.
        /// The call is disposed, which cancels it on the server, when the enumeration ends or is abandoned.
        /// </summary>
        /// <param name="call">The call to read.</param>
        /// <param name="logger">The client's logger.</param>
        /// <param name="method">The client method the call belongs to, for the log messages.</param>
        /// <param name="cancellationToken">Stops reading.</param>
        internal static async IAsyncEnumerable<T> ReadAllLogged<T>(this AsyncServerStreamingCall<T> call,
            ILogger logger,
            string method,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            using (call)
            {
                while (true)
                {
                    try
                    {
                        if (!await call.ResponseStream.MoveNext(cancellationToken).ConfigureAwait(false))
                            break;
                    }
                    catch (Exception ex)
                    {
                        logger.LogMethodInvocationFailure(ex, method);
                        throw;
                    }

                    yield return call.ResponseStream.Current;
                }
            }

            logger.LogMethodInvocationSuccess(method);
        }

        /// <summary>
        /// Read the remaining messages of a request stream, on the server side of a client- or bidi-streaming call.
        /// </summary>
        internal static async IAsyncEnumerable<T> ReadAll<T>(this IAsyncStreamReader<T> reader,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            while (await reader.MoveNext(cancellationToken).ConfigureAwait(false))
                yield return reader.Current;
        }
    }
}
