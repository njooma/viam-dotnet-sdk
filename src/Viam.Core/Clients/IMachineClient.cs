using Google.Protobuf.WellKnownTypes;
using Google.Protobuf;
using Grpc.Core;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Viam.Common.V1;
using Viam.Api.Resources;
using Viam.Core.Resources;
using Viam.Robot.V1;
using UploadMetadata = Viam.App.Datasync.V1.UploadMetadata;

namespace Viam.Core.Clients
{
    public interface IMachineClient : IAsyncDisposable
    {
        /// <summary>
        /// Whether the client currently believes it is connected to the machine.
        /// </summary>
        public bool IsConnected { get; }

        /// <summary>
        /// Get a component of the specified type by its resource name.
        /// </summary>
        /// <typeparam name="T">The type of the component</typeparam>
        /// <param name="resourceName">The name of the component</param>
        /// <param name="timeout">The timeout to use while constructing the component</param>
        /// <param name="token">The <see cref="CancellationToken"/> to use for the async operation</param>
        /// <returns>The <typeparamref name="T"/> component</returns>
        public Task<T> GetComponent<T>(ViamResourceName resourceName, TimeSpan? timeout = null,
            CancellationToken token = default) where T : IResourceBase;

        public Task<IResourceBase> GetComponent(ViamResourceName resourceName, TimeSpan? timeout = null,
            CancellationToken token = default);

        public Task<Operation[]> GetOperationsAsync(TimeSpan? timeout = null,
            CancellationToken token = default);

        public Task<Session[]> GetSessionsAsync(TimeSpan? timeout = null,
            CancellationToken token = default);

        public Task<ViamResourceName[]> ResourceNamesAsync(TimeSpan? timeout = null,
            CancellationToken token = default);

        public Task<ResourceRPCSubtype[]> GetResourceRpcSubTypesAsync(TimeSpan? timeout = null,
            CancellationToken token = default);

        public Task CancelOperationAsync(string operationId, TimeSpan? timeout = null,
            CancellationToken token = default);

        public Task BlockForOperationAsync(string operationId, TimeSpan? timeout = null,
            CancellationToken token = default);

        public Task<FrameSystemConfig[]> FrameSystemConfigAsync(Transform[]? supplementalTransforms = null,
            TimeSpan? timeout = null, CancellationToken token = default);

        public Task<PoseInFrame> TransformPoseAsync(string destination, PoseInFrame source,
            Transform[]? supplementalTransforms = null, TimeSpan? timeout = null,
            CancellationToken token = default);

        public Task<ByteString> TransformPcdAsync(string source, string destination, ByteString pointCloudPcd,
            TimeSpan? timeout = null, CancellationToken token = default);

        [Obsolete("Pending removal from the API")]
        public Task<Robot.V1.Status[]> GetStatusAsync(ViamResourceName[]? resourceNames = null,
            TimeSpan? timeout = null,
            CancellationToken token = default);

        [Obsolete("Pending removal from the API")]
        public IAsyncStreamReader<StreamStatusResponse> StreamStatus(Duration every,
            ViamResourceName[]? resourceNames = null, TimeSpan? timeout = null,
            CancellationToken token = default);

        public Task StopAllAsync(StopExtraParameters[]? extraParameters = null, TimeSpan? timeout = null,
            CancellationToken token = default);

        public Task<(string Id, Duration HeartbeatWindow)> StartSessionAsync(string? resumeToken = null,
            TimeSpan? timeout = null, CancellationToken token = default);

        public Task SendSessionHeartbeatAsync(string sessionId, TimeSpan? timeout = null,
            CancellationToken token = default);

        public Task LogAsync(IEnumerable<LogEntry> logs, CancellationToken ct = default);

        public Task<CloudMetadata> GetCloudMetadataAsync(TimeSpan? timeout = null,
            CancellationToken token = default);

        /// <summary>
        /// Cancel all current and outstanding operations on the machine and stop all actuators and movement.
        /// </summary>
        /// <param name="extra">Extra parameters to pass to each resource's stop method, keyed by resource name.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="token">The <see cref="CancellationToken"/> to use for the async operation.</param>
        public Task StopAllAsync(IReadOnlyDictionary<ViamResourceName, Struct> extra, TimeSpan? timeout = null,
            CancellationToken token = default);

        /// <summary>
        /// Send a single log entry to the machine.
        /// </summary>
        /// <param name="loggerName">The name of the logger that produced the entry.</param>
        /// <param name="level">The log level, such as info or error.</param>
        /// <param name="time">When the entry was logged.</param>
        /// <param name="message">The log message.</param>
        /// <param name="stack">The stack trace associated with the entry, if any.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="token">The <see cref="CancellationToken"/> to use for the async operation.</param>
        public Task LogAsync(string loggerName, string level, DateTimeOffset time, string message,
            string? stack = null, TimeSpan? timeout = null, CancellationToken token = default);

        /// <summary>
        /// Get the pose of a component in the machine's frame system.
        /// </summary>
        /// <param name="componentName">The name of the component whose pose to get.</param>
        /// <param name="destinationFrame">The reference frame to express the pose in. Empty means the world frame.</param>
        /// <param name="supplementalTransforms">Transforms that augment the machine's frame system for this call.</param>
        /// <param name="extra">Extra options to pass to the call.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="token">The <see cref="CancellationToken"/> to use for the async operation.</param>
        /// <returns>The pose of the component and the frame it is expressed in.</returns>
        public Task<PoseInFrame> GetPoseAsync(string componentName, string destinationFrame = "",
            Transform[]? supplementalTransforms = null, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken token = default);

        /// <summary>
        /// Get every model provided by the local and registry modules on the machine, including models that are not
        /// currently configured.
        /// </summary>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="token">The <see cref="CancellationToken"/> to use for the async operation.</param>
        public Task<ModuleModel[]> GetModelsFromModulesAsync(TimeSpan? timeout = null,
            CancellationToken token = default);

        /// <summary>
        /// Get the status of the machine, its config, and its resources, modules, packages and jobs.
        /// </summary>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="token">The <see cref="CancellationToken"/> to use for the async operation.</param>
        public Task<MachineStatus> GetMachineStatusAsync(TimeSpan? timeout = null,
            CancellationToken token = default);

        /// <summary>
        /// Get version information about the machine.
        /// </summary>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="token">The <see cref="CancellationToken"/> to use for the async operation.</param>
        public Task<MachineVersion> GetVersionAsync(TimeSpan? timeout = null, CancellationToken token = default);

        /// <summary>
        /// Shut down the machine.
        /// </summary>
        /// <remarks>
        /// The machine can shut down before it responds, so an Internal or Unknown status is treated as success. An
        /// Unavailable or DeadlineExceeded status is rethrown, though the shutdown may still have succeeded.
        /// </remarks>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="token">The <see cref="CancellationToken"/> to use for the async operation.</param>
        public Task ShutdownAsync(TimeSpan? timeout = null, CancellationToken token = default);

        /// <summary>
        /// Restart a module running on the machine. Give exactly one of <paramref name="moduleId"/> and
        /// <paramref name="moduleName"/>.
        /// </summary>
        /// <param name="moduleId">The module_id of a registry module in the part's config.</param>
        /// <param name="moduleName">The name of a local or registry module in the part's config.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="token">The <see cref="CancellationToken"/> to use for the async operation.</param>
        public Task RestartModuleAsync(string? moduleId = null, string? moduleName = null, TimeSpan? timeout = null,
            CancellationToken token = default);

        /// <summary>
        /// Upload the data in a file or folder on the machine to the cloud.
        /// </summary>
        /// <param name="path">The path of the file or folder on the machine.</param>
        /// <param name="uploadMetadata">Metadata to apply to the uploaded files.</param>
        /// <param name="extra">Extra options to pass to the call.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="token">The <see cref="CancellationToken"/> to use for the async operation.</param>
        /// <returns>How many files and bytes were uploaded, and the ids of the uploaded files.</returns>
        public Task<UploadDataFromPathResponse> UploadDataFromPathAsync(string path,
            UploadMetadata? uploadMetadata = null, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken token = default);
    }
}
