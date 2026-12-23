using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;

using Grpc.Core;

using Microsoft.Extensions.Logging;

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

using Viam.Common.V1;
using Viam.Api;
using Viam.Api.Resources;
using Viam.Core.Grpc;
using Viam.Core.Logging;
using Viam.Core.Resources;
using Viam.Core.Utils;
using Viam.Robot.V1;
using GetStatusRequest = Viam.Robot.V1.GetStatusRequest;
using UploadMetadata = Viam.App.Datasync.V1.UploadMetadata;

namespace Viam.Core.Clients
{
    public class MachineClientBase : IMachineClient
    {
        protected readonly ILogger<MachineClientBase> Logger;

        private readonly ReconnectableChannel _channel;
        private readonly ILoggerFactory _loggerFactory;
        private readonly RobotService.RobotServiceClient _robotServiceClient;
        private readonly ConcurrentDictionary<ViamResourceName, Func<IResourceBase>> _resources = new();
        private readonly SemaphoreSlim _refreshLock = new(1, 1);
        private readonly SemaphoreSlim _disposeLock = new(1, 1);
        private readonly SessionManager _sessions;
        private readonly MachineClientOptions _options;
        private readonly Func<CancellationToken, ValueTask<ViamChannel>>? _redial;
        private readonly CancellationTokenSource _lifetimeCts = new();
        private readonly Task? _connectionMonitor;
        private readonly Task? _refreshLoop;
        private volatile bool _isConnected = true;
        private bool _isDisposed;

        /// <summary>
        /// Create a machine client over an existing channel. Sessions are disabled and the client does not reconnect.
        /// </summary>
        protected internal MachineClientBase(ILoggerFactory loggerFactory, ViamChannel channel)
            : this(loggerFactory, channel, new MachineClientOptions { DisableSessions = true }, redial: null)
        {
        }

        /// <summary>
        /// Create a machine client over an existing channel.
        /// </summary>
        /// <param name="loggerFactory">The logger factory used by the client and its resources.</param>
        /// <param name="channel">The connection to the machine.</param>
        /// <param name="options">Session and connection management options.</param>
        /// <param name="redial">
        /// Opens a new connection to the machine. When provided, the client monitors the connection and uses this to
        /// reconnect after the connection is lost.
        /// </param>
        protected internal MachineClientBase(ILoggerFactory loggerFactory, ViamChannel channel,
            MachineClientOptions options, Func<CancellationToken, ValueTask<ViamChannel>>? redial)
        {
            _loggerFactory = loggerFactory ?? throw new ArgumentNullException(nameof(loggerFactory));
            ArgumentNullException.ThrowIfNull(channel);
            _options = options ?? throw new ArgumentNullException(nameof(options));
            _redial = redial;

            Logger = loggerFactory.CreateLogger<MachineClientBase>();
            _channel = new ReconnectableChannel(channel);
            _sessions = new SessionManager(_channel.CreateUninterceptedCallInvoker(),
                loggerFactory.CreateLogger<SessionManager>(), options.DisableSessions);
            _channel.Interceptor = new SessionInterceptor(_sessions);
            _robotServiceClient = new RobotService.RobotServiceClient(_channel);

            if (redial != null && (options.CheckConnectionInterval > TimeSpan.Zero ||
                                   options.AttemptReconnectInterval > TimeSpan.Zero))
            {
                _connectionMonitor = Task.Run(() => MonitorConnectionAsync(_lifetimeCts.Token));
            }

            if (options.RefreshInterval > TimeSpan.Zero)
            {
                var refreshInterval = options.RefreshInterval;
                _refreshLoop = Task.Run(() => RefreshEveryAsync(refreshInterval, _lifetimeCts.Token));
            }
        }

        /// <summary>
        /// Whether the client currently believes it is connected to the machine. Updated by the connection monitor.
        /// </summary>
        public bool IsConnected => _isConnected;

        /// <summary>
        /// The id of the session currently held with the machine, or an empty string when there is none.
        /// </summary>
        public string SessionId => _sessions.SessionId;

        protected async Task RefreshAsync(TimeSpan? timeout = null, CancellationToken token = default, [CallerMemberName] string? caller = null)
        {
            Logger.LogManagerRefreshStart(caller);
            ThrowIfDisposed();

            // Serialize refreshes so concurrent callers can't interleave their updates to the resource map. Readers
            // don't take the lock; the map itself is a concurrent dictionary.
            await _refreshLock.WaitAsync(token).ConfigureAwait(false);
            try
            {
                var resourceNames = await ResourceNamesAsync(timeout, token).ConfigureAwait(false);
                RegisterResources(resourceNames);
            }
            finally
            {
                _refreshLock.Release();
            }

            Logger.LogManagerRefreshFinish(caller);
        }

        public async ValueTask DisposeAsync()
        {
            await _disposeLock.WaitAsync();
            try
            {
                if (_isDisposed) return;
                _isDisposed = true;
                Logger.LogDebug("Disposing of MachineClient");

                await _lifetimeCts.CancelAsync();
                foreach (var background in new[] { _connectionMonitor, _refreshLoop })
                {
                    if (background == null)
                        continue;
                    try
                    {
                        await background.ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                    }
                }

                await _sessions.DisposeAsync();
                _channel.Dispose();
                _lifetimeCts.Dispose();
                GC.SuppressFinalize(this);
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Failed to properly dispose of client");
            }
            finally
            {
                Logger.LogDebug("Client disposed");
                _disposeLock.Release();
            }
        }

        private async Task MonitorConnectionAsync(CancellationToken cancellationToken)
        {
            var checkEvery = _options.CheckConnectionInterval > TimeSpan.Zero
                ? _options.CheckConnectionInterval
                : _options.AttemptReconnectInterval;
            var reconnectEvery = _options.AttemptReconnectInterval;

            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    await Task.Delay(checkEvery, cancellationToken).ConfigureAwait(false);

                    if (_isConnected)
                    {
                        var error = await CheckConnectionAsync(_robotServiceClient, cancellationToken)
                            .ConfigureAwait(false);
                        if (error == null)
                            continue;

                        _isConnected = false;
                        await _sessions.ResetAsync().ConfigureAwait(false);
                        Logger.LogError(error,
                            reconnectEvery > TimeSpan.Zero
                                ? "Lost connection to machine. Attempting to reconnect every {Interval}"
                                : "Lost connection to machine. Reconnection is disabled",
                            reconnectEvery);
                    }

                    if (reconnectEvery <= TimeSpan.Zero)
                        continue;

                    await TryReconnectAsync(reconnectEvery, cancellationToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
            }
        }

        /// <summary>
        /// Refresh the machine's resources every <paramref name="interval"/> until the client is disposed. Failures
        /// are logged and the next refresh is attempted as usual.
        /// </summary>
        private async Task RefreshEveryAsync(TimeSpan interval, CancellationToken cancellationToken)
        {
            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    await Task.Delay(interval, cancellationToken).ConfigureAwait(false);
                    try
                    {
                        await RefreshAsync(token: cancellationToken).ConfigureAwait(false);
                    }
                    catch (ObjectDisposedException)
                    {
                        return;
                    }
                    catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
                    {
                        Logger.LogError(ex, "Failed to refresh the machine's resources");
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
            }
        }

        /// <summary>
        /// The names of the resources the client currently knows about and has a client for.
        /// </summary>
        internal ICollection<ViamResourceName> KnownResourceNames => _resources.Keys;

        /// <summary>
        /// Check the connection with a ResourceNames call, retrying a few times so a single slow or failed call for a
        /// non-networking reason isn't treated as a lost connection. Returns the last error, or null when connected.
        /// </summary>
        private async Task<Exception?> CheckConnectionAsync(RobotService.RobotServiceClient client,
            CancellationToken cancellationToken)
        {
            Exception? error = null;
            for (var attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    await client.ResourceNamesAsync(new ResourceNamesRequest(),
                            deadline: DateTime.UtcNow.Add(_options.CheckConnectionTimeout),
                            cancellationToken: cancellationToken)
                        .ConfigureAwait(false);
                    return null;
                }
                catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
                {
                    error = ex;
                    await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken).ConfigureAwait(false);
                }
            }

            return error;
        }

        private async Task TryReconnectAsync(TimeSpan reconnectEvery, CancellationToken cancellationToken)
        {
            var attempts = Math.Max(1, _options.MaxReconnectAttempts);
            for (var attempt = 1; attempt <= attempts && !cancellationToken.IsCancellationRequested; attempt++)
            {
                ViamChannel? newChannel = null;
                try
                {
                    newChannel = await _redial!(cancellationToken).ConfigureAwait(false);
                    var probe = new RobotService.RobotServiceClient(newChannel);
                    await probe.ResourceNamesAsync(new ResourceNamesRequest(),
                            deadline: DateTime.UtcNow.Add(_options.CheckConnectionTimeout),
                            cancellationToken: cancellationToken)
                        .ConfigureAwait(false);

                    await _sessions.ResetAsync().ConfigureAwait(false);
                    _channel.Replace(newChannel);
                    newChannel = null;
                    _isConnected = true;
                    await RefreshAsync(_options.CheckConnectionTimeout, cancellationToken).ConfigureAwait(false);
                    Logger.LogInformation("Reconnected to machine");
                    return;
                }
                catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
                {
                    newChannel?.Dispose();
                    Logger.LogError(ex, "Failed to reconnect (attempt {Attempt} of {Attempts}), trying again in {Interval}",
                        attempt, attempts, reconnectEvery);
                    await Task.Delay(reconnectEvery, cancellationToken).ConfigureAwait(false);
                }
            }

            Logger.LogError("Could not reconnect to machine after {Attempts} attempts; will retry at the next connection check",
                attempts);
        }

        private void ThrowIfDisposed()
        {
            ObjectDisposedException.ThrowIf(_isDisposed, nameof(MachineClientBase));
        }

        public async Task<T> GetComponent<T>(ViamResourceName resourceName, TimeSpan? timeout = null, CancellationToken token = default) where T : IResourceBase
        {
            var resource = await GetComponent(resourceName, timeout, token).ConfigureAwait(false);
            if (resource is T typed)
                return typed;

            throw new ComponentNotFoundException(resourceName,
                $"Resource {resourceName} is a {resource.GetType().Name}, not a {typeof(T).Name}");
        }

        public async Task<IResourceBase> GetComponent(ViamResourceName resourceName, TimeSpan? timeout = null, CancellationToken token = default)
        {
            Logger.LogMethodInvocationStart();
            ThrowIfDisposed();
            try
            {
                if (!_resources.TryGetValue(resourceName, out var ctor))
                {
                    // Not known yet: the resource may have been added since the last refresh.
                    await RefreshAsync(timeout ?? TimeSpan.FromSeconds(30), token).ConfigureAwait(false);
                    if (!_resources.TryGetValue(resourceName, out ctor))
                    {
                        throw new ComponentNotFoundException(resourceName,
                            ResourceClientRegistry.TryGetFactory(resourceName.SubType, out _)
                                ? null
                                : $"No component with name {resourceName} found. No client is registered for {resourceName.SubType}; register one with {nameof(ResourceClientRegistry)}.{nameof(ResourceClientRegistry.Register)}");
                    }
                }

                var resource = ctor();
                Logger.LogMethodInvocationSuccess(results: resource);
                return resource;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public async Task<Operation[]> GetOperationsAsync(TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            Logger.LogMethodInvocationStart();
            ThrowIfDisposed();
            try
            {
                var result = await _robotServiceClient.GetOperationsAsync(new GetOperationsRequest(),
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                Logger.LogMethodInvocationSuccess(results: result.Operations.Count);
                return result.Operations.ToArray();
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public async Task<Session[]> GetSessionsAsync(TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            Logger.LogMethodInvocationStart();
            ThrowIfDisposed();
            try
            {
                var result = await _robotServiceClient.GetSessionsAsync(new GetSessionsRequest(),
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                Logger.LogMethodInvocationSuccess(results: result.Sessions.Count);
                return result.Sessions.ToArray();
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public async Task<ViamResourceName[]> ResourceNamesAsync(TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            Logger.LogMethodInvocationStart();
            ThrowIfDisposed();
            try
            {
                var result = await _robotServiceClient.ResourceNamesAsync(new ResourceNamesRequest(),
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                Logger.LogMethodInvocationSuccess(results: [result.Resources, result.Resources.Count]);
                return result.Resources.Select(x => new ViamResourceName(x))
                    .ToArray();
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public async Task<ResourceRPCSubtype[]> GetResourceRpcSubTypesAsync(TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            Logger.LogMethodInvocationStart();
            ThrowIfDisposed();
            try
            {
                var result = await _robotServiceClient.ResourceRPCSubtypesAsync(new ResourceRPCSubtypesRequest(),
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                Logger.LogMethodInvocationSuccess(results: result.ResourceRpcSubtypes.Count);
                return result.ResourceRpcSubtypes.ToArray();
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public async Task CancelOperationAsync(string operationId, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            Logger.LogMethodInvocationStart(parameters: operationId);
            ThrowIfDisposed();
            try
            {
                await _robotServiceClient.CancelOperationAsync(new CancelOperationRequest() { Id = operationId },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                Logger.LogMethodInvocationSuccess(results: operationId);
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public async Task BlockForOperationAsync(string operationId, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            Logger.LogMethodInvocationStart(parameters: operationId);
            ThrowIfDisposed();
            try
            {
                await _robotServiceClient
                    .BlockForOperationAsync(new BlockForOperationRequest() { Id = operationId },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                Logger.LogMethodInvocationSuccess(results: operationId);
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public async Task<FrameSystemConfig[]> FrameSystemConfigAsync(Transform[]? supplementalTransforms = null,
            TimeSpan? timeout = null, CancellationToken cancellationToken = default)
        {
            Logger.LogMethodInvocationStart(parameters: supplementalTransforms);
            ThrowIfDisposed();
            try
            {
                var request = new FrameSystemConfigRequest();
                if (supplementalTransforms != null)
                {
                    request.SupplementalTransforms.AddRange(supplementalTransforms);
                }

                var result = await _robotServiceClient.FrameSystemConfigAsync(request,
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                Logger.LogMethodInvocationSuccess(results: result.FrameSystemConfigs.Count);
                return result.FrameSystemConfigs.ToArray();
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public async Task<PoseInFrame> TransformPoseAsync(string destination, PoseInFrame source,
            Transform[]? supplementalTransforms = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            Logger.LogMethodInvocationStart(parameters: [destination, source, supplementalTransforms]);
            ThrowIfDisposed();
            try
            {
                var request = new TransformPoseRequest() { Destination = destination, Source = source };
                if (supplementalTransforms != null)
                {
                    request.SupplementalTransforms.AddRange(supplementalTransforms);
                }

                var result = await _robotServiceClient.TransformPoseAsync(request,
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                Logger.LogMethodInvocationSuccess();
                return result.Pose;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public async Task<ByteString> TransformPcdAsync(string source, string destination, ByteString pointCloudPcd,
            TimeSpan? timeout = null, CancellationToken cancellationToken = default)
        {
            Logger.LogMethodInvocationStart(parameters: [source, destination]);
            ThrowIfDisposed();
            try
            {
                var request = new TransformPCDRequest()
                {
                    Source = source,
                    Destination = destination,
                    PointCloudPcd = pointCloudPcd
                };

                var result = await _robotServiceClient.TransformPCDAsync(request,
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                Logger.LogMethodInvocationSuccess();
                return result.PointCloudPcd;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        [Obsolete("Pending removal from the API")]
        public async Task<Robot.V1.Status[]> GetStatusAsync(ViamResourceName[]? resourceNames = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            Logger.LogMethodInvocationStart(parameters: resourceNames);
            ThrowIfDisposed();
            try
            {
                var request = new GetStatusRequest();
                if (resourceNames != null)
                {
                    request.ResourceNames.AddRange(resourceNames.Select(x => x.ToResourceName()));
                }

                var result = await _robotServiceClient.GetStatusAsync(request,
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                Logger.LogMethodInvocationSuccess(results: result.Status.Count);
                return result.Status.ToArray();
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        [Obsolete("Pending removal from the API")]
        public IAsyncStreamReader<StreamStatusResponse> StreamStatus(Duration every,
            ViamResourceName[]? resourceNames = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            Logger.LogMethodInvocationStart(parameters: [every, resourceNames]);
            ThrowIfDisposed();
            try
            {
                var request = new StreamStatusRequest() { Every = every };
                if (resourceNames != null)
                {
                    request.ResourceNames.AddRange(resourceNames.Select(x => x.ToResourceName()));
                }

                var res = _robotServiceClient.StreamStatus(request)
                    .ResponseStream;

                Logger.LogMethodInvocationSuccess();
                return res;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public async Task StopAllAsync(StopExtraParameters[]? extraParameters = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            Logger.LogMethodInvocationStart(parameters: [extraParameters]);
            ThrowIfDisposed();
            try
            {
                var request = new StopAllRequest();
                if (extraParameters != null)
                {
                    request.Extra.AddRange(extraParameters);
                }

                await _robotServiceClient.StopAllAsync(request,
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                Logger.LogMethodInvocationSuccess();
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public async Task<(string Id, Duration HeartbeatWindow)> StartSessionAsync(string? resumeToken = null,
            TimeSpan? timeout = null, CancellationToken cancellationToken = default)
        {
            Logger.LogMethodInvocationStart(parameters: resumeToken);
            ThrowIfDisposed();
            try
            {
                var result = await _robotServiceClient.StartSessionAsync(
                        new StartSessionRequest() { Resume = resumeToken },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                Logger.LogMethodInvocationSuccess(result.Id);
                return (result.Id, result.HeartbeatWindow);
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public async Task SendSessionHeartbeatAsync(string sessionId, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            Logger.LogMethodInvocationStart(parameters: sessionId);
            ThrowIfDisposed();
            try
            {
                var request = new SendSessionHeartbeatRequest() { Id = sessionId };
                await _robotServiceClient.SendSessionHeartbeatAsync(request,
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                Logger.LogMethodInvocationSuccess(results: sessionId);
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public async Task LogAsync(IEnumerable<LogEntry> logs, CancellationToken ct)
        {
            Logger.LogMethodInvocationStart();
            ThrowIfDisposed();
            try
            {
                var request = new LogRequest();
                request.Logs.AddRange(logs);
                await _robotServiceClient.LogAsync(request, cancellationToken: ct).ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess();
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public async Task<CloudMetadata> GetCloudMetadataAsync(TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            Logger.LogMethodInvocationStart();
            ThrowIfDisposed();
            try
            {
                var result = await _robotServiceClient.GetCloudMetadataAsync(new GetCloudMetadataRequest(),
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                var metadata = new CloudMetadata(result.PrimaryOrgId,
                    result.LocationId,
                    result.MachineId,
                    result.MachinePartId);

                Logger.LogMethodInvocationSuccess(results: metadata);
                return metadata;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public async Task StopAllAsync(IReadOnlyDictionary<ViamResourceName, Struct> extra, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(extra);
            await StopAllAsync(
                    extra.Select(x => new StopExtraParameters { Name = x.Key.ToResourceName(), Params = x.Value })
                        .ToArray(),
                    timeout,
                    cancellationToken)
                .ConfigureAwait(false);
        }

        public async Task LogAsync(string loggerName, string level, DateTimeOffset time, string message,
            string? stack = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
        {
            Logger.LogMethodInvocationStart(parameters: [loggerName, level]);
            ThrowIfDisposed();
            try
            {
                var request = new LogRequest();
                request.Logs.Add(new LogEntry
                {
                    LoggerName = loggerName,
                    Level = level,
                    Time = Timestamp.FromDateTimeOffset(time),
                    Message = message,
                    Stack = stack ?? string.Empty
                });

                await _robotServiceClient.LogAsync(request,
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                Logger.LogMethodInvocationSuccess();
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public async Task<PoseInFrame> GetPoseAsync(string componentName, string destinationFrame = "",
            Transform[]? supplementalTransforms = null, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            Logger.LogMethodInvocationStart(parameters: [componentName, destinationFrame, supplementalTransforms]);
            ThrowIfDisposed();
            try
            {
                var request = new GetPoseRequest
                {
                    ComponentName = componentName,
                    DestinationFrame = destinationFrame,
                    Extra = extra
                };
                if (supplementalTransforms != null)
                {
                    request.SupplementalTransforms.AddRange(supplementalTransforms);
                }

                var result = await _robotServiceClient.GetPoseAsync(request,
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                Logger.LogMethodInvocationSuccess(results: result.Pose);
                return result.Pose;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public async Task<ModuleModel[]> GetModelsFromModulesAsync(TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            Logger.LogMethodInvocationStart();
            ThrowIfDisposed();
            try
            {
                var result = await _robotServiceClient.GetModelsFromModulesAsync(new GetModelsFromModulesRequest(),
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                Logger.LogMethodInvocationSuccess(results: result.Models.Count);
                return result.Models.ToArray();
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public async Task<MachineStatus> GetMachineStatusAsync(TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            Logger.LogMethodInvocationStart();
            ThrowIfDisposed();
            try
            {
                var result = await _robotServiceClient.GetMachineStatusAsync(new GetMachineStatusRequest(),
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                var status = MachineStatus.FromProto(result);
                Logger.LogMethodInvocationSuccess(results: status.State);
                return status;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public async Task<MachineVersion> GetVersionAsync(TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            Logger.LogMethodInvocationStart();
            ThrowIfDisposed();
            try
            {
                var result = await _robotServiceClient.GetVersionAsync(new GetVersionRequest(),
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                var version = MachineVersion.FromProto(result);
                Logger.LogMethodInvocationSuccess(results: version);
                return version;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public async Task ShutdownAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default)
        {
            Logger.LogMethodInvocationStart();
            ThrowIfDisposed();
            try
            {
                await _robotServiceClient.ShutdownAsync(new ShutdownRequest(),
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                Logger.LogInformation("Machine shutdown successful");
                Logger.LogMethodInvocationSuccess();
            }
            catch (RpcException ex) when (ex.StatusCode is StatusCode.Internal or StatusCode.Unknown)
            {
                // The machine can shut down before its response is sent, which surfaces as one of these statuses.
                Logger.LogInformation("Machine shutdown successful");
                Logger.LogMethodInvocationSuccess();
            }
            catch (RpcException ex) when (ex.StatusCode == StatusCode.Unavailable)
            {
                Logger.LogWarning("Server unavailable, likely due to successful machine shutdown");
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
            catch (RpcException ex) when (ex.StatusCode == StatusCode.DeadlineExceeded)
            {
                Logger.LogWarning("Request timed out; machine shutdown may still be successful");
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public async Task RestartModuleAsync(string? moduleId = null, string? moduleName = null,
            TimeSpan? timeout = null, CancellationToken cancellationToken = default)
        {
            var hasId = !string.IsNullOrEmpty(moduleId);
            var hasName = !string.IsNullOrEmpty(moduleName);
            if (hasId == hasName)
            {
                throw new ArgumentException($"Specify exactly one of {nameof(moduleId)} and {nameof(moduleName)}");
            }

            Logger.LogMethodInvocationStart(parameters: [moduleId, moduleName]);
            ThrowIfDisposed();
            try
            {
                var request = hasId
                    ? new RestartModuleRequest { ModuleId = moduleId }
                    : new RestartModuleRequest { ModuleName = moduleName };
                await _robotServiceClient.RestartModuleAsync(request,
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                Logger.LogMethodInvocationSuccess();
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public async Task<UploadDataFromPathResponse> UploadDataFromPathAsync(string path,
            UploadMetadata? uploadMetadata = null, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            Logger.LogMethodInvocationStart(parameters: path);
            ThrowIfDisposed();
            try
            {
                var request = new UploadDataFromPathRequest
                {
                    Path = path,
                    UploadMetadata = uploadMetadata,
                    Extra = extra
                };
                var result = await _robotServiceClient.UploadDataFromPathAsync(request,
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                Logger.LogMethodInvocationSuccess(results: [result.FilesUploaded, result.FilesFailed]);
                return result;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override string ToString() => $"MachineClientBase+{_channel}";

        private void RegisterResources(ViamResourceName[] resourceNames)
        {
            Logger.LogDebug("Registering resources: {ResourceCount}", resourceNames.Length);
            var current = new HashSet<ViamResourceName>();
            foreach (var resourceName in resourceNames)
            {
                if (resourceName.SubType.ResourceType is not ("component" or "service"))
                    continue;
                current.Add(resourceName);
                if (_resources.ContainsKey(resourceName))
                    continue;

                if (!ResourceClientRegistry.TryGetFactory(resourceName.SubType, out var factory))
                {
                    Logger.LogDebug("No client registered for {SubType}; skipping {ResourceName}",
                        resourceName.SubType, resourceName);
                    continue;
                }

                Logger.LogDebug("Registering resource: {ResourceName}", resourceName);
                var name = resourceName;
                _resources.TryAdd(resourceName, () => factory(name, _channel, _loggerFactory));
            }

            // Forget resources the machine no longer reports.
            foreach (var stale in _resources.Keys.Where(k => !current.Contains(k)).ToArray())
            {
                Logger.LogDebug("Removing resource no longer on the machine: {ResourceName}", stale);
                _resources.TryRemove(stale, out _);
            }
        }
    }
}
