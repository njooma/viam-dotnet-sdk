using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Viam.Api.Resources;

namespace Viam.Core.Resources
{
    public abstract class ResourceBase(ViamResourceName resourceName, ILogger logger) : IResourceBase
    {
        private bool _disposed;
        private int _disposedGuard;
        private protected ILogger Logger = logger;
        public ViamResourceName ResourceName { get; } = resourceName;

        public abstract DateTime? LastReconfigured { get; }

        public abstract ValueTask<global::Google.Protobuf.WellKnownTypes.Struct> GetStatus(TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        public string Name => ResourceName.Name;

        public virtual ValueTask DisposeAsync()
        {
            Logger.LogTrace("Resource is disposing");
            if (Interlocked.CompareExchange(ref _disposedGuard, 1, 0) == 1)
                return ValueTask.CompletedTask;
            _disposed = true;
            GC.SuppressFinalize(this);
            Logger.LogTrace("Resource is disposed");
            return ValueTask.CompletedTask;
        }

        private protected void ThrowIfDisposed()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
        }
    }

    public interface IResourceBase : IAsyncDisposable
    {
        public ViamResourceName ResourceName { get; }

        /// <summary>
        /// Get the current status of the resource. Resources that have no status to report return an empty struct.
        /// </summary>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        public ValueTask<global::Google.Protobuf.WellKnownTypes.Struct> GetStatus(TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.FromResult(new global::Google.Protobuf.WellKnownTypes.Struct());
    }
}