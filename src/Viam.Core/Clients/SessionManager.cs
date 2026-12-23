using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf.Reflection;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using Viam.Common.V1;
using Viam.Robot.V1;

namespace Viam.Core.Clients
{
    /// <summary>
    /// Maintains a session with a machine. A session lets the machine know the client is still connected: while a
    /// client holds a session it sends heartbeats, and if the heartbeats stop (for example because the client lost
    /// its network connection) the machine stops any components the client was actuating.
    /// </summary>
    /// <remarks>
    /// Mirrors the Python SDK's <c>SessionsClient</c>: a session is started lazily on the first call to a method that
    /// is marked as <c>safety_heartbeat_monitored</c> in the Viam protos, the session id is attached to those calls in
    /// the <c>viam-sid</c> header, and heartbeats are sent at a fifth of the heartbeat window.
    /// </remarks>
    internal sealed class SessionManager : IAsyncDisposable
    {
        internal const string SessionMetadataKey = "viam-sid";
        internal const string SessionExpiredMessage = "SESSION_EXPIRED";

        private static readonly Lazy<HashSet<string>> HeartbeatMonitoredMethods = new(BuildMonitoredMethods);

        private readonly RobotService.RobotServiceClient _client;
        private readonly ILogger _logger;
        private readonly bool _disabled;
        private readonly SemaphoreSlim _lock = new(1, 1);

        private SupportState _supported = SupportState.Unknown;
        private string _sessionId = string.Empty;
        private CancellationTokenSource? _heartbeatCts;
        private Task? _heartbeatTask;
        private bool _disposed;

        private enum SupportState
        {
            Unknown,
            Supported,
            Unsupported
        }

        public SessionManager(CallInvoker callInvoker, ILogger logger, bool disabled)
        {
            _client = new RobotService.RobotServiceClient(callInvoker);
            _logger = logger;
            _disabled = disabled;
        }

        /// <summary>
        /// The id of the current session, or an empty string when there is none.
        /// </summary>
        public string SessionId => _sessionId;

        /// <summary>
        /// Whether calls to <paramref name="fullMethodName"/> (e.g. <c>/viam.component.motor.v1.MotorService/SetPower</c>)
        /// must carry the session id.
        /// </summary>
        public bool RequiresSession(string fullMethodName) =>
            !_disabled && HeartbeatMonitoredMethods.Value.Contains(fullMethodName);

        /// <summary>
        /// The methods marked as <c>safety_heartbeat_monitored</c> in the component and service protos.
        /// </summary>
        internal static IReadOnlyCollection<string> MonitoredMethods => HeartbeatMonitoredMethods.Value;

        /// <summary>
        /// Get the session id to attach to a heartbeat-monitored call, starting a session if needed. Returns null when
        /// sessions are disabled or not supported by the machine.
        /// </summary>
        public async ValueTask<string?> GetSessionIdAsync(CancellationToken cancellationToken)
        {
            if (_disabled)
                return null;

            await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                switch (_supported)
                {
                    case SupportState.Unsupported:
                        return null;
                    case SupportState.Supported when _sessionId.Length > 0:
                        return _sessionId;
                }

                StartSessionResponse response;
                try
                {
                    response = await _client.StartSessionAsync(new StartSessionRequest { Resume = _sessionId },
                        cancellationToken: cancellationToken).ConfigureAwait(false);
                }
                catch (RpcException ex) when (ex.StatusCode == StatusCode.Unimplemented)
                {
                    _logger.LogDebug("Machine does not support sessions");
                    StopHeartbeatLocked();
                    _sessionId = string.Empty;
                    _supported = SupportState.Unsupported;
                    return null;
                }

                if (response.HeartbeatWindow == null)
                    throw new RpcException(new global::Grpc.Core.Status(StatusCode.Internal,
                        "Expected heartbeat window in response to start session"));

                _supported = SupportState.Supported;
                _sessionId = response.Id;
                var interval = response.HeartbeatWindow.ToTimeSpan() / 5;
                if (interval <= TimeSpan.Zero)
                    interval = TimeSpan.FromMilliseconds(100);

                StopHeartbeatLocked();
                _heartbeatCts = new CancellationTokenSource();
                _heartbeatTask = HeartbeatLoopAsync(_sessionId, interval, _heartbeatCts.Token);
                _logger.LogDebug("Started session {SessionId}, sending heartbeats every {Interval}", _sessionId,
                    interval);
                return _sessionId;
            }
            finally
            {
                _lock.Release();
            }
        }

        /// <summary>
        /// Forget the current session so the next monitored call starts a new one. Called when the machine reports the
        /// session expired and when the connection is re-established.
        /// </summary>
        public async ValueTask ResetAsync()
        {
            await _lock.WaitAsync().ConfigureAwait(false);
            try
            {
                ResetLocked();
            }
            finally
            {
                _lock.Release();
            }
        }

        private void ResetLocked()
        {
            _logger.LogDebug("Resetting session");
            StopHeartbeatLocked();
            _sessionId = string.Empty;
            _supported = SupportState.Unknown;
        }

        private void StopHeartbeatLocked()
        {
            _heartbeatCts?.Cancel();
            _heartbeatCts?.Dispose();
            _heartbeatCts = null;
            _heartbeatTask = null;
        }

        private async Task HeartbeatLoopAsync(string sessionId, TimeSpan interval, CancellationToken cancellationToken)
        {
            // Yield so the loop doesn't run synchronously inside GetSessionIdAsync while the lock is held.
            await Task.Yield();
            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    try
                    {
                        await _client.SendSessionHeartbeatAsync(new SendSessionHeartbeatRequest { Id = sessionId },
                                deadline: DateTime.UtcNow.Add(interval * 4), cancellationToken: cancellationToken)
                            .ConfigureAwait(false);
                    }
                    catch (RpcException ex) when (!cancellationToken.IsCancellationRequested)
                    {
                        _logger.LogDebug(ex, "Session heartbeat failed, resetting session");
                        await _lock.WaitAsync(CancellationToken.None).ConfigureAwait(false);
                        try
                        {
                            if (_sessionId == sessionId)
                                ResetLocked();
                        }
                        finally
                        {
                            _lock.Release();
                        }

                        return;
                    }

                    await Task.Delay(interval, cancellationToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
            }
        }

        public async ValueTask DisposeAsync()
        {
            Task? heartbeat;
            await _lock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (_disposed)
                    return;
                _disposed = true;
                heartbeat = _heartbeatTask;
                StopHeartbeatLocked();
            }
            finally
            {
                _lock.Release();
            }

            if (heartbeat != null)
            {
                try
                {
                    await heartbeat.ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "Session heartbeat loop ended with an error");
                }
            }
        }

        private static HashSet<string> BuildMonitoredMethods()
        {
            FileDescriptor[] files =
            [
                Component.Arm.V1.ArmReflection.Descriptor,
                Component.Audioin.V1.AudioinReflection.Descriptor,
                Component.Audioout.V1.AudiooutReflection.Descriptor,
                Component.Base.V1.BaseReflection.Descriptor,
                Component.Board.V1.BoardReflection.Descriptor,
                Component.Button.V1.ButtonReflection.Descriptor,
                Component.Camera.V1.CameraReflection.Descriptor,
                Component.Encoder.V1.EncoderReflection.Descriptor,
                Component.Gantry.V1.GantryReflection.Descriptor,
                Component.Generic.V1.GenericReflection.Descriptor,
                Component.Gripper.V1.GripperReflection.Descriptor,
                Component.Inputcontroller.V1.InputControllerReflection.Descriptor,
                Component.Motor.V1.MotorReflection.Descriptor,
                Component.Movementsensor.V1.MovementsensorReflection.Descriptor,
                Component.Posetracker.V1.PoseTrackerReflection.Descriptor,
                Component.Powersensor.V1.PowersensorReflection.Descriptor,
                Component.Sensor.V1.SensorReflection.Descriptor,
                Component.Servo.V1.ServoReflection.Descriptor,
                Component.Switch.V1.SwitchReflection.Descriptor,
                Service.Datamanager.V1.DataManagerReflection.Descriptor,
                Service.Discovery.V1.DiscoveryReflection.Descriptor,
                Service.Generic.V1.GenericReflection.Descriptor,
                Service.Mlmodel.V1.MlmodelReflection.Descriptor,
                Service.Motion.V1.MotionReflection.Descriptor,
                Service.Navigation.V1.NavigationReflection.Descriptor,
                Service.Sensors.V1.SensorsReflection.Descriptor,
                Service.Shell.V1.ShellReflection.Descriptor,
                Service.Slam.V1.SlamReflection.Descriptor,
                Service.Video.V1.VideoReflection.Descriptor,
                Service.Vision.V1.VisionReflection.Descriptor,
                Service.Worldstatestore.V1.WorldStateStoreReflection.Descriptor,
                RobotReflection.Descriptor,
            ];

            return files
                .SelectMany(f => f.Services)
                .SelectMany(s => s.Methods)
                .Where(m => m.GetOptions()?.GetExtension(CommonExtensions.SafetyHeartbeatMonitored) == true)
                .Select(m => $"/{m.Service.FullName}/{m.Name}")
                .ToHashSet(StringComparer.Ordinal);
        }
    }
}
