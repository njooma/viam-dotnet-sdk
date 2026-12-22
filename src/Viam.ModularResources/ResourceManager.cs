using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using Viam.Api.Resources;
using ComponentConfig = Viam.App.V1.ComponentConfig;
using Viam.Core;
using Viam.Core.Resources;
using Viam.Core.Resources.Components;

namespace Viam.ModularResources
{
    /// <summary>
    /// Tracks the models a module can create and the resources it has created.
    /// </summary>
    /// <remarks>
    /// Resources are keyed by their full name (API and name), because names are only unique within an API: a module
    /// can serve both a sensor and a motor called <c>foo</c>. Models are keyed by API and model for the same reason.
    /// </remarks>
    public class ResourceManager : IAsyncDisposable
    {
        private readonly ILogger<ResourceManager> _logger;
        private readonly IServiceProvider _services;
        private readonly ConcurrentDictionary<ViamResourceName, IModularResource> _resources = new();
        private readonly ConcurrentDictionary<SubTypeModel, ResourceInfo> _registeredResources = new();

        public ResourceManager(ILogger<ResourceManager> logger, IServiceProvider services)
        {
            _logger = logger;
            _services = services;
        }

        /// <summary>
        /// The models this module can create, keyed by API and model.
        /// </summary>
        public IReadOnlyDictionary<SubTypeModel, ResourceInfo> RegisteredResources => _registeredResources;

        /// <summary>
        /// The resources this module has created.
        /// </summary>
        public IReadOnlyCollection<IModularResource> Resources => _resources.Values.ToArray();

        public IModularResource? GetResource(ViamResourceName resourceName) =>
            _resources.TryGetValue(resourceName, out var resource) ? resource : null;

        public IModularResource GetRequiredResource(ViamResourceName resourceName) =>
            GetResource(resourceName) ?? throw new ResourceNotFoundException(resourceName.ToString());

        /// <summary>
        /// Find the resource a call to a resource's gRPC service refers to.
        /// </summary>
        /// <param name="serviceName">The full gRPC service name, e.g. <c>viam.component.arm.v1.ArmService</c>.</param>
        /// <param name="name">The resource name from the request: either a short name or a full resource name.</param>
        /// <param name="resource">The resource, if found.</param>
        /// <returns>
        /// False when no registered model is served by <paramref name="serviceName"/> (the call isn't for a resource
        /// this module serves); otherwise true, with <paramref name="resource"/> set to the resource or null.
        /// </returns>
        public bool TryResolveForService(string serviceName, string name, out IModularResource? resource)
        {
            resource = null;
            var subTypes = _registeredResources.Values
                .Where(r => r.ServiceName.Name == serviceName)
                .Select(r => r.SubType)
                .Distinct()
                .ToArray();
            if (subTypes.Length == 0)
                return false;

            if (name.Contains(':') && ViamResourceName.TryParse(name, out var fullName))
            {
                resource = subTypes.Contains(fullName.SubType) ? GetResource(fullName) : null;
                return true;
            }

            foreach (var subType in subTypes)
            {
                resource = GetResource(new ViamResourceName(subType, name));
                if (resource != null)
                    break;
            }

            return true;
        }

        /// <summary>
        /// Create the resource for a configuration and start tracking it. If a resource with the same name already
        /// exists it is returned instead.
        /// </summary>
        /// <exception cref="ResourceCreatorRegistrationNotFoundException">No such model is registered for the API.</exception>
        public IModularResource CreateResource(ViamResourceName resourceName, Model model)
        {
            var info = GetRegistration(resourceName.SubType, model);
            return _resources.GetOrAdd(resourceName, name =>
            {
                _logger.LogDebug("Creating new instance of {ResourceName} with {ResourceType} {ResourceModel}",
                    name, info.Type, info.Model);
                var resource = (IModularResource)ActivatorUtilities.CreateInstance(_services, info.Type, name);
                _logger.LogDebug("Created new instance of {ResourceName} with RuntimeType {ResourceType}", name,
                    resource.GetType());
                return resource;
            });
        }

        /// <summary>
        /// Validate a configuration with the model's validator, without creating the resource.
        /// </summary>
        /// <returns>The names of the resources the configured resource depends on.</returns>
        /// <exception cref="ResourceCreatorRegistrationNotFoundException">No such model is registered for the API.</exception>
        public string[] ValidateConfig(SubType subType, Model model, ComponentConfig config) =>
            GetRegistration(subType, model).Validator(config);

        public async Task<bool> RemoveResource(ViamResourceName resourceName)
        {
            if (!_resources.TryRemove(resourceName, out var resource))
            {
                _logger.LogWarning("Failed to remove resource {ResourceName}: not found", resourceName);
                return false;
            }

            await resource.DisposeAsync().ConfigureAwait(false);
            _logger.LogInformation("Removed resource {ResourceName}", resourceName);
            return true;
        }

        /// <summary>
        /// Remove a resource by the name viam-server sends, which is normally a full resource name. A short name is
        /// accepted when it identifies exactly one resource.
        /// </summary>
        public Task<bool> RemoveResource(string name)
        {
            if (string.IsNullOrEmpty(name))
                throw new ArgumentException("Name cannot be null or empty", nameof(name));

            if (name.Contains(':') && ViamResourceName.TryParse(name, out var fullName))
                return RemoveResource(fullName);

            var matches = _resources.Keys.Where(k => k.Name == name).ToArray();
            switch (matches.Length)
            {
                case 1:
                    return RemoveResource(matches[0]);
                case 0:
                    _logger.LogWarning("Failed to remove resource {ResourceName}: not found", name);
                    return Task.FromResult(false);
                default:
                    throw new ArgumentException(
                        $"Resource name '{name}' is ambiguous ({string.Join(", ", matches)}); use the full resource name",
                        nameof(name));
            }
        }

        public void RegisterType<TInterface,
            [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicConstructors)] TImpl>()
            where TInterface : IResourceBase
            where TImpl : IModularResourceService
        {
            var resourceInfo = new ResourceInfo(TImpl.SubType, TImpl.Model,
                Core.Resources.Service.Lookup<TInterface>(), typeof(TImpl), TImpl.ValidateConfig);
            _logger.LogDebug("Registering resource {ResourceInfo}", resourceInfo);
            if (!_registeredResources.TryAdd(new SubTypeModel(TImpl.SubType, TImpl.Model), resourceInfo))
                throw new InvalidOperationException(
                    $"Model {TImpl.Model} is already registered for {TImpl.SubType}");
        }

        private ResourceInfo GetRegistration(SubType subType, Model model)
        {
            if (_registeredResources.TryGetValue(new SubTypeModel(subType, model), out var info))
                return info;

            throw new ResourceCreatorRegistrationNotFoundException(subType, model);
        }

        public async ValueTask DisposeAsync()
        {
            foreach (var name in _resources.Keys.ToArray())
            {
                if (_resources.TryRemove(name, out var resource))
                {
                    try
                    {
                        await resource.DisposeAsync().ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Failed to dispose resource {ResourceName}", name);
                    }
                }
            }

            GC.SuppressFinalize(this);
        }

        public readonly record struct ResourceInfo(
            SubType SubType,
            Model Model,
            Core.Resources.Service ServiceName,
            [property: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
            [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
            Type Type,
            Func<ComponentConfig, string[]> Validator)
        {
            public override string ToString() => $"{Model} - {SubType} - {ServiceName} - {Type.Name}";
        }
    }
}
