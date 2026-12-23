using Google.Protobuf.WellKnownTypes;
using Viam.App.V1;
using Viam.Api.Resources;
using Viam.Core.Resources;
using Viam.Core.Resources.Components;
using Model = Viam.Api.Resources.Model;

namespace Viam.ModularResources
{
    public interface IModularResource : IResourceBase, IAsyncDisposable
    {
        public string Name => ResourceName.Name;
    }

    public interface IModularResourceService : IModularResource, IComponentServiceBase
    {
        public static abstract Model Model { get; }

        /// <summary>
        /// Validate a configuration for this model before any resource is created, and return the names of the
        /// resources it depends on. Throw (for example a <see cref="ValidationException"/>) if the configuration is
        /// invalid. Implement it as a <c>public static</c> method on the resource class to override the default,
        /// which accepts any configuration and declares no dependencies.
        /// </summary>
        public static virtual string[] ValidateConfig(ComponentConfig config) => [];
    }

    public abstract class ModularResource<T>(ILogger<T> logger, ViamResourceName resourceName)
        : IModularResource, IAsyncReconfigurable
    {
        protected ILogger<T> Logger = logger;
        public ViamResourceName ResourceName { get; } = resourceName;
        public string ComponentName => ResourceName.Name;

        public virtual ValueTask Reconfigure(ComponentConfig config, Dependencies dependencies) => ValueTask.CompletedTask;

        public virtual ValueTask<Struct?> DoCommand(Struct command,
            TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<Struct?>(new Struct());

        public virtual ValueTask StopResource() => ValueTask.CompletedTask;
        public virtual ValueTask<global::Google.Protobuf.WellKnownTypes.Struct> GetStatus(TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.FromResult(new global::Google.Protobuf.WellKnownTypes.Struct());

        public virtual ValueTask DisposeAsync()
        {
            GC.SuppressFinalize(this);
            return ValueTask.CompletedTask;
        }
    }
}