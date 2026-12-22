using Grpc.Core;
using Viam.Api;
using Viam.Api.Resources;
using Viam.Core;
using Viam.Core.Clients;
using Viam.Core.Grpc;
using Viam.Core.Resources;
using Viam.Module.V1;
using Viam.Robot.V1;
using grpcRobotService = Viam.Module.V1.ModuleService;

namespace Viam.ModularResources.GrpcServices
{
    public class ModuleService(
        IServiceProvider services,
        ILoggerFactory loggerFactory,
        IMachineClientAccessor machineClientAccessor,
        ModuleArguments? arguments = null)
        : grpcRobotService.ModuleServiceBase
    {
        private static readonly SemaphoreSlim ParentAddressLock = new(1);
        private static Uri? _parentAddress;
        private readonly ILogger<ModuleService> _logger = loggerFactory.CreateLogger<ModuleService>();
        private MachineClientBase? _client;

        public override async Task<AddResourceResponse> AddResource(AddResourceRequest request,
            ServerCallContext context)
        {
            var config = request.Config;
            var (resourceName, model) = ParseConfig(config);
            _logger.LogDebug("Adding resource {ResourceName} {Model} with dependencies: {Dependencies}.",
                resourceName, model,
                request.Dependencies.Count == 0 ? "n/a" : string.Join(",", request.Dependencies));

            var resourceManager = services.GetRequiredService<ResourceManager>();
            if (resourceManager.GetResource(resourceName) != null)
                throw new RpcException(new global::Grpc.Core.Status(StatusCode.AlreadyExists, $"Resource {resourceName} already exists"));

            var resource = resourceManager.CreateResource(resourceName, model);
            try
            {
                var dependencies = await GetDependencies(request.Dependencies);
                await ReconfigureResource(resource, config, dependencies);
            }
            catch
            {
                // Don't keep a half-configured resource around: a later AddResource must start from scratch.
                await resourceManager.RemoveResource(resourceName);
                throw;
            }

            return new AddResourceResponse();
        }

        public override async Task<ReadyResponse> Ready(ReadyRequest request, ServerCallContext context)
        {
            _logger.LogDebug("Calling ready...");
            _logger.LogDebug("Dialing parent...");
            await SetParentAddress(ParseParentAddress(request.ParentAddress, arguments?.TcpMode ?? false))
                .ConfigureAwait(false);
            _logger.LogDebug("Set parent address to {ParentAddress}", _parentAddress);

            // Connect now, as the Python SDK does, so the module's logs start flowing to viam-server immediately
            // rather than after the first resource with dependencies is added.
            await GetMachineClient().ConfigureAwait(false);

            var serviceNameToModels = new Dictionary<(string, SubType), ICollection<Model>>();
            var resourceManager = services.GetRequiredService<ResourceManager>();

            _logger.LogDebug("Getting modular resources...");
            foreach (var resource in resourceManager.RegisteredResources.Values)
            {
                _logger.LogInformation("Found modular service {ServiceName} {SubType}", resource.ServiceName,
                    resource.SubType);
                var models =
                    serviceNameToModels.GetValueOrDefault((resource.ServiceName, resource.SubType), new List<Model>());
                models.Add(resource.Model);
                serviceNameToModels[(resource.ServiceName, resource.SubType)] = models;
            }

            _logger.LogDebug("Preparing handlers...");
            var handlers = new HandlerMap();
            foreach (var ((serviceName, subType), models) in serviceNameToModels)
            {
                _logger.LogTrace("Preparing handler for {Service}", serviceName);
                var rpcSubtype = new ResourceRPCSubtype()
                { Subtype = new ViamResourceName(subType, string.Empty), ProtoService = serviceName };
                var handler = new HandlerDefinition() { Subtype = rpcSubtype };
                handler.Models.AddRange(models.Select(x => x.ToString()));
                handlers.Handlers.Add(handler);
            }

            var resp = new ReadyResponse
            {
                Ready = true,
                Handlermap = handlers
            };

            _logger.LogDebug("Done preparing ready response: {ReadyResponse}", resp);
            return resp;
        }

        public override async Task<ReconfigureResourceResponse> ReconfigureResource(ReconfigureResourceRequest request,
            ServerCallContext context)
        {
            var config = request.Config;
            var (resourceName, model) = ParseConfig(config);
            _logger.LogDebug("Reconfiguring resource {ResourceName} {Model} with dependencies {Dependencies}",
                resourceName, model, string.Join(",", request.Dependencies));

            var resourceManager = services.GetRequiredService<ResourceManager>();
            var resource = resourceManager.GetResource(resourceName) ?? resourceManager.CreateResource(resourceName, model);
            var dependencies = await GetDependencies(request.Dependencies);
            await ReconfigureResource(resource, config, dependencies);

            _logger.LogDebug("Done reconfiguring {ResourceName}", resourceName);
            return new ReconfigureResourceResponse();
        }

        public override async Task<RemoveResourceResponse> RemoveResource(RemoveResourceRequest request,
            ServerCallContext context)
        {
            _logger.LogDebug("Removing resource {ResourceName}", request.Name);
            var resourceManager = services.GetRequiredService<ResourceManager>();
            await resourceManager.RemoveResource(request.Name);
            return new RemoveResourceResponse();
        }

        public override Task<ValidateConfigResponse> ValidateConfig(ValidateConfigRequest request,
            ServerCallContext context)
        {
            var config = request.Config;
            var (resourceName, model) = ParseConfig(config);
            var resourceManager = services.GetRequiredService<ResourceManager>();

            // Validation runs the model's static validator; no resource is created.
            var dependencies = resourceManager.ValidateConfig(resourceName.SubType, model, config);
            var resp = new ValidateConfigResponse();
            resp.Dependencies.AddRange(dependencies);
            return Task.FromResult(resp);
        }

        private static (ViamResourceName ResourceName, Model Model) ParseConfig(App.V1.ComponentConfig config)
        {
            try
            {
                return (new ViamResourceName(SubType.FromString(config.Api), config.Name), Model.FromString(config.Model));
            }
            catch (ArgumentException ex)
            {
                throw new RpcException(new global::Grpc.Core.Status(StatusCode.InvalidArgument, ex.Message));
            }
        }

        private async Task<Dependencies> GetDependencies(IEnumerable<string> dependencyNames)
        {
            Dependencies dependencies = new();
            var names = dependencyNames.ToArray();
            if (names.Length == 0)
                return dependencies;

            var client = await GetMachineClient();
            foreach (var dep in names.Select(GrpcExtensions.ToResourceName))
            {
                _logger.LogDebug("Loading dependency {ResourceName}", dep);
                dependencies.Add(dep, await client.GetComponent(dep));
            }

            return dependencies;
        }

        /// <summary>
        /// Convert the parent address viam-server sends in the Ready request into a dialable URI: a Unix socket
        /// path becomes a <c>file://</c> URI, and a <c>host:port</c> address (TCP mode) becomes <c>http://host:port</c>.
        /// </summary>
        internal static Uri ParseParentAddress(string parentAddress, bool tcpMode)
        {
            if (string.IsNullOrWhiteSpace(parentAddress))
                throw new ArgumentException("Parent address is empty", nameof(parentAddress));

            var isPath = !tcpMode && (Path.IsPathRooted(parentAddress) || parentAddress.Contains('\\'));
            if (isPath)
                return new Uri(Path.GetFullPath(parentAddress));

            var schemeIndex = parentAddress.IndexOf("://", StringComparison.Ordinal);
            var hostPort = schemeIndex >= 0 ? parentAddress[(schemeIndex + 3)..] : parentAddress;
            return new Uri($"http://{hostPort.TrimEnd('/')}");
        }

        private static async ValueTask SetParentAddress(Uri parentAddress)
        {
            await ParentAddressLock.WaitAsync();
            try
            {
                _parentAddress ??= parentAddress;
            }
            finally
            {
                ParentAddressLock.Release();
            }
        }

        private async ValueTask<MachineClientBase> GetMachineClient()
        {
            await ParentAddressLock.WaitAsync();
            try
            {
                if (_client != null)
                    return _client;
                if (_parentAddress == null)
                    throw new Exception("Parent address is null");
                var dialer = new GrpcDialer(loggerFactory.CreateLogger<GrpcDialer>(), loggerFactory);
                var options = new GrpcDialOptions(_parentAddress, true);
                var channel = await dialer.DialDirectAsync(options);
                _logger.LogDebug("Dialed parent, preparing resources...");

                // Try to load the resources from the parent
                _client = new MachineClientBase(loggerFactory, channel);
                machineClientAccessor.TrySet(_client);
                return _client;
            }
            finally
            {
                ParentAddressLock.Release();
            }
        }

        private async ValueTask ReconfigureResource(IModularResource resource, App.V1.ComponentConfig config,
            Dependencies dependencies)
        {
            switch (resource)
            {
                case IAsyncReconfigurable asyncReconfigurable:
                    _logger.LogDebug("Resource {ResourceName} supports reconfiguration", resource.Name);
                    try
                    {
                        await asyncReconfigurable.Reconfigure(config, dependencies);
                    }
                    catch (Exception e)
                    {
                        _logger.LogError(e, "Failed to reconfigure resource {ResourceName}", resource.Name);
                        throw;
                    }

                    break;
                // ReSharper disable once SuspiciousTypeConversion.Global
                case IReconfigurable reconfigurable:
                    _logger.LogDebug("Resource {ResourceName} supports reconfiguration", resource.Name);
                    try
                    {
                        reconfigurable.Reconfigure(config, dependencies);
                    }
                    catch (Exception e)
                    {
                        _logger.LogError(e, "Failed to reconfigure resource {ResourceName}", resource.Name);
                        throw;
                    }

                    break;
                default:
                    throw new Exception($"Resource {resource.Name} does not support reconfiguration");
                    //_logger.LogDebug("Resource {ResourceName} does not support reconfiguration", resource.Name);
            }

            _logger.LogDebug("Reconfigured {ResourceName}", resource.Name);
        }
    }
}