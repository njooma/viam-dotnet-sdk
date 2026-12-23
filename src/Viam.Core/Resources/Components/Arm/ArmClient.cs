using Google.Protobuf;

using Microsoft.Extensions.Logging;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf.WellKnownTypes;
using Viam.Common.V1;
using Viam.Component.Arm.V1;
using Viam.Core.Clients;
using Viam.Core.Logging;
using Viam.Core.Utils;
using Viam.Api;
using Viam.Api.Resources;
using Viam.Serialization;
using ArmGetPropertiesRequest = Viam.Component.Arm.V1.GetPropertiesRequest;

namespace Viam.Core.Resources.Components.Arm
{
    public class ArmClient(ViamResourceName resourceName, ViamChannel channel, ILogger<ArmClient> logger)
        : ComponentBase<ArmClient, Component.Arm.V1.ArmService.ArmServiceClient>(resourceName, new Component.Arm.V1.ArmService.ArmServiceClient(channel), logger),
            IArmClient, IComponentClient<IArmClient>
    {
        public static SubType SubType = SubType.FromRdkComponent("arm");

        public static async Task<IArmClient> FromMachine(IMachineClient client, string name, TimeSpan? timeout = null, CancellationToken token = default)
        {
            var resourceName = new ViamResourceName(SubType, name);
            return await client.GetComponent<IArmClient>(resourceName, timeout, token);
        }

        public static IArmClient FromDependencies(Dependencies dependencies, string name)
        {
            var resourceName = new ViamResourceName(SubType, name);
            if (!dependencies.TryGetValue(resourceName, out var resource))
            {
                throw new ArgumentException($"Dependency {resourceName} not found");
            }
            if (resource is not IArmClient client)
            {
                throw new ArgumentException($"Dependency {resourceName} is not a {nameof(IArmClient)}");
            }
            return client;
        }

        public override DateTime? LastReconfigured => null;

        public override async ValueTask<global::Google.Protobuf.WellKnownTypes.Struct> GetStatus(TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                var res = await Client.GetStatusAsync(new global::Viam.Common.V1.GetStatusRequest() { Name = Name },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res.Result);
                return res.Result;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override ValueTask StopResource() => Stop();

        public override async ValueTask<Struct?> DoCommand(Struct command,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, command]);
                var res = await Client.DoCommandAsync(
                        new DoCommandRequest() { Name = Name, Command = command },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                if (res is null)
                {
                    Logger.LogMethodInvocationSuccess(results: null);
                    return null;
                }
                var response = res.Result;
                Logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }


        public async ValueTask<Pose> GetEndPosition(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                var res = await Client
                    .GetEndPositionAsync(
                        new GetEndPositionRequest() { Name = Name, Extra = extra },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                Logger.LogMethodInvocationSuccess(results: res.Pose);
                return res.Pose;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public async ValueTask MoveToPosition(Pose pose,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, pose]);
                await Client.MoveToPositionAsync(
                        new MoveToPositionRequest() { Name = Name, To = pose, Extra = extra },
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

        public async ValueTask MoveToJointPositions(JointPositions jointPositions,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, jointPositions]);
                await Client
                    .MoveToJointPositionsAsync(new MoveToJointPositionsRequest()
                    {
                        Name = Name,
                        Positions = jointPositions,
                        Extra = extra
                    },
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

        public async ValueTask<JointPositions> GetJointPositions(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                var res = await Client
                    .GetJointPositionsAsync(
                        new GetJointPositionsRequest() { Name = Name, Extra = extra },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res.Positions);
                return res.Positions;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public async ValueTask Stop(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                await Client.StopAsync(new StopRequest() { Name = Name, Extra = extra },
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

        public async ValueTask<bool> IsMoving(TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                var res = await Client.IsMovingAsync(new IsMovingRequest() { Name = Name },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res.IsMoving);
                return res.IsMoving;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public async ValueTask<Kinematics> GetKinematics(bool includeCollisionMeshes = false,
            bool includeVisualMeshes = false,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, includeCollisionMeshes, includeVisualMeshes]);
                var res = await Client
                    .GetKinematicsAsync(new GetKinematicsRequest()
                    {
                        Name = Name,
                        IncludeCollisionMeshes = includeCollisionMeshes,
                        IncludeVisualMeshes = includeVisualMeshes,
                        Extra = extra
                    },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                var kinematics = Kinematics.FromProto(res);
                Logger.LogMethodInvocationSuccess(results: kinematics);
                return kinematics;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public async ValueTask<Geometry[]> GetGeometries(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                var res = await Client.GetGeometriesAsync(
                        new GetGeometriesRequest() { Name = Name, Extra = extra },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res.Geometries);
                return res.Geometries.ToArray();
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public async ValueTask MoveThroughJointPositions(JointPositions[] positions,
            MoveOptions? options = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, positions, options]);
                var request = new MoveThroughJointPositionsRequest() { Name = Name, Options = options, Extra = extra };
                request.Positions.AddRange(positions);
                await Client.MoveThroughJointPositionsAsync(request,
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

        public async IAsyncEnumerable<MoveThroughJointPositionsStreamedResponse> MoveThroughJointPositionsStreamed(
            IAsyncEnumerable<IReadOnlyList<TrajectoryPoint>> batches,
            Struct? extra = null,
            TimeSpan? timeout = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            Logger.LogMethodInvocationStart(parameters: [Name]);
            // Cancelling this token (when the caller's batches fail, or the caller abandons the enumeration) cancels
            // the call, which aborts the motion on the arm.
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            // A timeout bounds the whole stream rather than a single message.
            using var call = Client.MoveThroughJointPositionsStreamed(deadline: timeout.ToDeadline(),
                cancellationToken: cts.Token);
            Exception? producerException = null;
            Task sendTask;
            try
            {
                await call.RequestStream.WriteAsync(new MoveThroughJointPositionsStreamedRequest()
                {
                    Name = Name,
                    Init = new MoveThroughJointPositionsStreamedRequest.Types.Init() { Extra = extra }
                }).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }

            // Send and receive run concurrently: the arm can report an update or a fault at any point, including
            // while the caller is still producing batches.
            sendTask = SendBatches();
            try
            {
                while (true)
                {
                    try
                    {
                        if (!await call.ResponseStream.MoveNext(cts.Token).ConfigureAwait(false))
                            break;
                    }
                    catch (Exception ex)
                    {
                        // A failure of the caller's own batches is the fault they need to see, so it wins over the
                        // cancellation it caused.
                        var fault = producerException ?? ex;
                        Logger.LogMethodInvocationFailure(fault);
                        System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(fault);
                    }

                    yield return call.ResponseStream.Current;
                }
            }
            finally
            {
                if (!sendTask.IsCompleted)
                    await cts.CancelAsync().ConfigureAwait(false);
                await sendTask.ConfigureAwait(false);
            }

            if (producerException != null)
            {
                Logger.LogMethodInvocationFailure(producerException);
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(producerException);
            }

            Logger.LogMethodInvocationSuccess();

            async Task SendBatches()
            {
                var enumerator = batches.GetAsyncEnumerator(cts.Token);
                try
                {
                    while (true)
                    {
                        try
                        {
                            if (!await enumerator.MoveNextAsync().ConfigureAwait(false))
                                break;
                        }
                        catch (OperationCanceledException) when (cts.IsCancellationRequested)
                        {
                            return;
                        }
                        catch (Exception ex)
                        {
                            producerException = ex;
                            await cts.CancelAsync().ConfigureAwait(false);
                            return;
                        }

                        var message = new MoveThroughJointPositionsStreamedRequest()
                        {
                            Batch = new MoveThroughJointPositionsStreamedRequest.Types.TrajectoryBatch()
                        };
                        message.Batch.Points.AddRange(enumerator.Current);
                        try
                        {
                            await call.RequestStream.WriteAsync(message).ConfigureAwait(false);
                        }
                        catch (Exception)
                        {
                            return; // The call failed or was cancelled; the receive side reports why.
                        }
                    }

                    try
                    {
                        // The batches are exhausted: half-close so the arm knows the trajectory is complete.
                        await call.RequestStream.CompleteAsync().ConfigureAwait(false);
                    }
                    catch (Exception)
                    {
                        // As above, the receive side reports why the call failed.
                    }
                }
                finally
                {
                    await enumerator.DisposeAsync().ConfigureAwait(false);
                }
            }
        }

        public async ValueTask<IDictionary<string, Mesh>> Get3DModels(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                var res = await Client.Get3DModelsAsync(new Get3DModelsRequest() { Name = Name, Extra = extra },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                var models = res.Models.ToDictionary(kv => kv.Key, kv => kv.Value);
                Logger.LogMethodInvocationSuccess(results: models);
                return models;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public async ValueTask SetManualMode(bool manualMode,
            int enabledFor = 0,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, manualMode, enabledFor]);
                await Client.SetManualModeAsync(new SetManualModeRequest()
                {
                    Name = Name,
                    ManualMode = manualMode,
                    EnabledFor = enabledFor,
                    Extra = extra
                },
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

        public async ValueTask<bool> GetManualMode(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                var res = await Client.GetManualModeAsync(new GetManualModeRequest() { Name = Name, Extra = extra },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res.ManualMode);
                return res.ManualMode;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public async ValueTask<(bool SupportsManualMode, bool SupportsCartesianCommands)> GetProperties(
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                var res = await Client.GetPropertiesAsync(new ArmGetPropertiesRequest() { Name = Name, Extra = extra },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res);
                return (res.SupportManualMode, res.SupportCartesianCommands);
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }
    }
}