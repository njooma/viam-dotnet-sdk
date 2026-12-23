using Microsoft.Extensions.Logging;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf.WellKnownTypes;
using Viam.Common.V1;
using Viam.Component.Posetracker.V1;
using Viam.Core.Clients;
using Viam.Core.Logging;
using Viam.Core.Utils;
using Viam.Api;
using Viam.Api.Resources;

namespace Viam.Core.Resources.Components.PoseTracker
{
    /// <summary>
    /// A client for a pose tracker on a machine.
    /// </summary>
    public class PoseTrackerClient(ViamResourceName resourceName, ViamChannel channel, ILogger<PoseTrackerClient> logger) :
        ComponentBase<PoseTrackerClient, Component.Posetracker.V1.PoseTrackerService.PoseTrackerServiceClient>(resourceName,
            new Component.Posetracker.V1.PoseTrackerService.PoseTrackerServiceClient(channel), logger),
        IPoseTrackerClient, IComponentClient<IPoseTrackerClient>
    {
        /// <summary>
        /// The pose tracker API, <c>rdk:component:pose_tracker</c>.
        /// </summary>
        public static SubType SubType = SubType.FromRdkComponent("pose_tracker");

        /// <summary>
        /// Get the pose tracker named <paramref name="name"/> from a machine.
        /// </summary>
        public static async Task<IPoseTrackerClient> FromMachine(IMachineClient client, string name,
            TimeSpan? timeout = null, CancellationToken token = default)
        {
            var resourceName = new ViamResourceName(SubType, name);
            return await client.GetComponent<IPoseTrackerClient>(resourceName, timeout, token);
        }

        /// <summary>
        /// Get the pose tracker named <paramref name="name"/> from a module resource's dependencies.
        /// </summary>
        public static IPoseTrackerClient FromDependencies(Dependencies dependencies, string name)
        {
            var resourceName = new ViamResourceName(SubType, name);
            if (!dependencies.TryGetValue(resourceName, out var resource))
            {
                throw new ArgumentException($"Dependency {resourceName} not found");
            }
            if (resource is not IPoseTrackerClient client)
            {
                throw new ArgumentException($"Dependency {resourceName} is not a {nameof(IPoseTrackerClient)}");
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

        public override ValueTask StopResource() => ValueTask.CompletedTask;

        public override async ValueTask<Struct?> DoCommand(Struct command,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, command]);
                var res = await Client.DoCommandAsync(new DoCommandRequest() { Name = Name, Command = command },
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

        public async ValueTask<IDictionary<string, PoseInFrame>> GetPoses(string[]? bodyNames = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, bodyNames]);
                var request = new GetPosesRequest() { Name = Name, Extra = extra };
                if (bodyNames != null)
                    request.BodyNames.AddRange(bodyNames);
                var res = await Client.GetPosesAsync(request,
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                var poses = res.BodyPoses.ToDictionary(kv => kv.Key, kv => kv.Value);
                Logger.LogMethodInvocationSuccess(results: poses);
                return poses;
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
                var geometries = res.Geometries.ToArray();
                Logger.LogMethodInvocationSuccess(results: geometries);
                return geometries;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }
    }
}
