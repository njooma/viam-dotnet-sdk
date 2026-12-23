using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf.WellKnownTypes;
using Microsoft.Extensions.Logging;
using Viam.Api;
using Viam.Api.Resources;
using Viam.Core.Clients;
using Viam.Core.Logging;
using Viam.Core.Utils;
using Viam.Service.Navigation.V1;
using DoCommandRequest = Viam.Common.V1.DoCommandRequest;
using GetPropertiesRequest = Viam.Service.Navigation.V1.GetPropertiesRequest;
using Status = Viam.Service.Navigation.V1.Status;

namespace Viam.Core.Resources.Services.NavigationService
{
    /// <summary>
    /// A client for a navigation service on a machine.
    /// </summary>
    public class NavigationServiceClient(
        ViamResourceName resourceName,
        ViamChannel channel,
        ILogger<NavigationServiceClient> logger)
        : ServiceBase<NavigationServiceClient, Viam.Service.Navigation.V1.NavigationService.NavigationServiceClient>(
              resourceName, new Viam.Service.Navigation.V1.NavigationService.NavigationServiceClient(channel), logger),
          INavigationServiceClient, IServiceClient<INavigationServiceClient>
    {
        /// <summary>
        /// The API of the navigation service: <c>rdk:service:navigation</c>.
        /// </summary>
        public static SubType SubType = SubType.FromRdkService("navigation");

        /// <inheritdoc/>
        public override DateTime? LastReconfigured => null;

        /// <inheritdoc/>
        public override async ValueTask<Struct> GetStatus(TimeSpan? timeout = null,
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

        /// <summary>
        /// Get the client for the navigation service with the given name from a machine.
        /// </summary>
        /// <param name="client">The machine client.</param>
        /// <param name="name">The name of the navigation service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="token">Cancels the call.</param>
        public static async Task<INavigationServiceClient> FromMachine(
            IMachineClient client,
            string name,
            TimeSpan? timeout = null,
            CancellationToken token = default)
        {
            var resourceName = new ViamResourceName(SubType, name);
            return await client.GetComponent<INavigationServiceClient>(resourceName, timeout, token);
        }

        /// <summary>
        /// Get the navigation service with the given name from a modular resource's dependencies.
        /// </summary>
        /// <param name="dependencies">The dependencies.</param>
        /// <param name="name">The name of the navigation service.</param>
        public static INavigationServiceClient FromDependencies(Dependencies dependencies, string name)
        {
            var resourceName = new ViamResourceName(SubType, name);
            if (!dependencies.TryGetValue(resourceName, out var resource))
            {
                throw new ArgumentException($"Dependency {resourceName} not found");
            }
            if (resource is not INavigationServiceClient client)
            {
                throw new ArgumentException($"Dependency {resourceName} is not a {nameof(INavigationServiceClient)}");
            }
            return client;
        }

        /// <inheritdoc/>
        public async ValueTask<Struct?> DoCommand(Struct command,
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
                Logger.LogMethodInvocationSuccess(results: res?.Result);
                return res?.Result;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc/>
        public async Task<Location> AddLocation(string locationName,
            Position? position = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, locationName]);
                var res = await Client.AddLocationAsync(new AddLocationRequest { Name = Name, LocationName = locationName, Position = position, Extra = extra },

                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res);
                return res.Location;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc/>
        public async Task<Location> GetLocation(string locationName,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, locationName]);
                var res = await Client.GetLocationAsync(new GetLocationRequest { Name = Name, LocationName = locationName, Extra = extra },

                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res);
                return res.Location;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc/>
        public async Task<Location[]> ListLocations(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                var res = await Client.ListLocationsAsync(new ListLocationsRequest { Name = Name, Extra = extra },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res);
                return res.Locations.ToArray();
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc/>
        public async Task<Location> UpdateLocation(string locationName,
            Position? position = null,
            string? newName = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, locationName]);
                var request = new UpdateLocationRequest { Name = Name, LocationName = locationName, Position = position, Extra = extra };
                if (newName != null) request.NewName = newName;
                var res = await Client.UpdateLocationAsync(request,
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res);
                return res.Location;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc/>
        public async Task DeleteLocation(string locationName,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, locationName]);
                await Client.DeleteLocationAsync(new DeleteLocationRequest { Name = Name, LocationName = locationName, Extra = extra },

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

        /// <inheritdoc/>
        public async Task<Route> AddRoute(string routeName,
            IEnumerable<Waypoint>? waypoints = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, routeName]);
                var request = new AddRouteRequest { Name = Name, RouteName = routeName, Extra = extra };
                if (waypoints != null) request.Waypoints.Add(waypoints);
                var res = await Client.AddRouteAsync(request,
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res);
                return res.Route;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc/>
        public async Task<Route> GetRoute(string routeName,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, routeName]);
                var res = await Client.GetRouteAsync(new GetRouteRequest { Name = Name, RouteName = routeName, Extra = extra },

                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res);
                return res.Route;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc/>
        public async Task<Route[]> ListRoutes(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                var res = await Client.ListRoutesAsync(new ListRoutesRequest { Name = Name, Extra = extra },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res);
                return res.Routes.ToArray();
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc/>
        public async Task<Route> UpdateRoute(string routeName,
            string? newName = null,
            IEnumerable<Waypoint>? waypoints = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, routeName]);
                var request = new UpdateRouteRequest { Name = Name, RouteName = routeName, Extra = extra };
                if (newName != null) request.NewName = newName;
                if (waypoints != null) request.Waypoints = new WaypointList { Waypoints = { waypoints } };
                var res = await Client.UpdateRouteAsync(request,
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res);
                return res.Route;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc/>
        public async Task DeleteRoute(string routeName,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, routeName]);
                await Client.DeleteRouteAsync(new DeleteRouteRequest { Name = Name, RouteName = routeName, Extra = extra },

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

        /// <inheritdoc/>
        public async Task<Zone> AddZone(string zoneName,
            string type,
            Struct geometry,
            double? maxSpeed = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, zoneName, type]);
                var request = new AddZoneRequest { Name = Name, ZoneName = zoneName, Type = type, Geometry = geometry, Extra = extra };
                if (maxSpeed.HasValue) request.MaxSpeed = maxSpeed.Value;
                var res = await Client.AddZoneAsync(request,
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res);
                return res.Zone;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc/>
        public async Task<Zone> GetZone(string zoneName,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, zoneName]);
                var res = await Client.GetZoneAsync(new GetZoneRequest { Name = Name, ZoneName = zoneName, Extra = extra },

                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res);
                return res.Zone;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc/>
        public async Task<Zone[]> ListZones(string? type = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, type]);
                var res = await Client.ListZonesAsync(new ListZonesRequest { Name = Name, Type = type ?? "", Extra = extra },

                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res);
                return res.Zones.ToArray();
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc/>
        public async Task<Zone> UpdateZone(string zoneName,
            string? type = null,
            Struct? geometry = null,
            double? maxSpeed = null,
            string? newName = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, zoneName]);
                var request = new UpdateZoneRequest { Name = Name, ZoneName = zoneName, Geometry = geometry, Extra = extra };
                if (type != null) request.Type = type;
                if (maxSpeed.HasValue) request.MaxSpeed = maxSpeed.Value;
                if (newName != null) request.NewName = newName;
                var res = await Client.UpdateZoneAsync(request,
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res);
                return res.Zone;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc/>
        public async Task DeleteZone(string zoneName,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, zoneName]);
                await Client.DeleteZoneAsync(new DeleteZoneRequest { Name = Name, ZoneName = zoneName, Extra = extra },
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

        /// <inheritdoc/>
        public async Task<Status> NavigateToLocation(string locationName,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, locationName]);
                var res = await Client.NavigateToLocationAsync(new NavigateToLocationRequest { Name = Name, LocationName = locationName, Extra = extra },

                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res);
                return res.Status;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc/>
        public async Task<Status> NavigateToPoint(Position destination,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, destination]);
                var res = await Client.NavigateToPointAsync(new NavigateToPointRequest { Name = Name, Destination = destination, Extra = extra },

                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res);
                return res.Status;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc/>
        public async Task<Status> NavigateRoute(string? routeName = null,
            IEnumerable<Waypoint>? waypoints = null,
            uint startIndex = 0,
            bool startNearest = false,
            bool loop = false,
            bool wait = false,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, routeName]);
                var request = new NavigateRouteRequest { Name = Name, RouteName = routeName ?? "", StartIndex = startIndex, StartNearest = startNearest, Loop = loop, Wait = wait, Extra = extra };
                if (waypoints != null) request.Waypoints.Add(waypoints);
                var res = await Client.NavigateRouteAsync(request,
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res);
                return res.Status;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc/>
        public async Task<Plan> PlanToPoint(Position destination,
            Position? start = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, destination]);
                var res = await Client.PlanToPointAsync(new PlanToPointRequest { Name = Name, Destination = destination, Start = start, Extra = extra },

                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res);
                return res.Plan;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc/>
        public async Task<Plan> PlanToLocation(string locationName,
            Position? start = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, locationName]);
                var res = await Client.PlanToLocationAsync(new PlanToLocationRequest { Name = Name, LocationName = locationName, Start = start, Extra = extra },

                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res);
                return res.Plan;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc/>
        public async Task<Status> ExecutePlan(Plan plan,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                var res = await Client.ExecutePlanAsync(new ExecutePlanRequest { Name = Name, Plan = plan, Extra = extra },

                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res);
                return res.Status;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc/>
        public async Task<Status> GoToLocation(string locationName,
            bool? wait = null,
            double? linearMPerSec = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, locationName]);
                var request = new GoToLocationRequest { Name = Name, LocationName = locationName, Extra = extra };
                if (wait.HasValue) request.Wait = wait.Value;
                if (linearMPerSec.HasValue) request.LinearMPerSec = linearMPerSec.Value;
                var res = await Client.GoToLocationAsync(request,
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res);
                return res.Status;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc/>
        public async Task<Status> GoToPoint(Position destination,
            bool? wait = null,
            double? linearMPerSec = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, destination]);
                var request = new GoToPointRequest { Name = Name, Destination = destination, Extra = extra };
                if (wait.HasValue) request.Wait = wait.Value;
                if (linearMPerSec.HasValue) request.LinearMPerSec = linearMPerSec.Value;
                var res = await Client.GoToPointAsync(request,
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res);
                return res.Status;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc/>
        public async Task<Status> Suspend(string reason = "",
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, reason]);
                var res = await Client.SuspendAsync(new SuspendRequest { Name = Name, Reason = reason, Extra = extra },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res);
                return res.Status;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc/>
        public async Task<Status> Resume(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                var res = await Client.ResumeAsync(new ResumeRequest { Name = Name, Extra = extra },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res);
                return res.Status;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc/>
        public async Task<Status> Cancel(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                var res = await Client.CancelAsync(new CancelRequest { Name = Name, Extra = extra },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res);
                return res.Status;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc/>
        public async Task<Position> GetPosition(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                var res = await Client.GetPositionAsync(new GetPositionRequest { Name = Name, Extra = extra },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res);
                return res.Position;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc/>
        public async Task<Status> GetNavigationStatus(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                var res = await Client.GetNavigationStatusAsync(new GetNavigationStatusRequest { Name = Name, Extra = extra },

                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res);
                return res.Status;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc/>
        public async Task<Properties> GetProperties(TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                var res = await Client.GetPropertiesAsync(new GetPropertiesRequest { Name = Name },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res);
                return res.Properties;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        /// <inheritdoc/>
        public async Task<GetCostmapResponse> GetCostmap(string layer = "",
            uint stride = 0,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, layer, stride]);
                var res = await Client.GetCostmapAsync(new GetCostmapRequest { Name = Name, Layer = layer, Stride = stride, Extra = extra },

                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res);
                return res;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }
    }
}
