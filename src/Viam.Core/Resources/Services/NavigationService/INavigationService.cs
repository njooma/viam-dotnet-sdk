using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf.WellKnownTypes;
using Viam.Service.Navigation.V1;
using Status = Viam.Service.Navigation.V1.Status;

namespace Viam.Core.Resources.Services.NavigationService
{
    /// <summary>
    /// A navigation service: saves named locations, routes and zones on the active map, plans paths and drives the
    /// machine to its goals.
    /// </summary>
    public interface INavigationService : IServiceBase
    {
        /// <summary>
        /// Send an arbitrary command to the service.
        /// </summary>
        /// <param name="command">The command to run.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The result of the command.</returns>
        ValueTask<Struct?> DoCommand(Struct command,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Save a named location on the active map.
        /// </summary>
        /// <param name="locationName">The name of the location to save.</param>
        /// <param name="position">The position to save, or null to use the machine's current position.</param>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The saved location.</returns>
        Task<Location> AddLocation(string locationName,
            Position? position = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get a previously saved location by name.
        /// </summary>
        /// <param name="locationName">The name of the location.</param>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The location.</returns>
        Task<Location> GetLocation(string locationName,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// List the saved locations on the active map.
        /// </summary>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The saved locations.</returns>
        Task<Location[]> ListLocations(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Move or rename a saved location.
        /// </summary>
        /// <param name="locationName">The name of the location to update.</param>
        /// <param name="position">The new position, or null to keep the current one.</param>
        /// <param name="newName">The new name, or null to keep the current one.</param>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The updated location.</returns>
        Task<Location> UpdateLocation(string locationName,
            Position? position = null,
            string? newName = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Delete a saved location.
        /// </summary>
        /// <param name="locationName">The name of the location to delete.</param>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        Task DeleteLocation(string locationName,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Save a named route: an ordered list of waypoints.
        /// </summary>
        /// <param name="routeName">The name of the route to save.</param>
        /// <param name="waypoints">The waypoints of the route.</param>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The saved route.</returns>
        Task<Route> AddRoute(string routeName,
            IEnumerable<Waypoint>? waypoints = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get a previously saved route by name.
        /// </summary>
        /// <param name="routeName">The name of the route.</param>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The route.</returns>
        Task<Route> GetRoute(string routeName,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// List the saved routes.
        /// </summary>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The saved routes.</returns>
        Task<Route[]> ListRoutes(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Rename a saved route or replace its waypoints.
        /// </summary>
        /// <param name="routeName">The name of the route to update.</param>
        /// <param name="newName">The new name, or null to keep the current one.</param>
        /// <param name="waypoints">The new waypoints, or null to keep the current ones. An empty list clears them.</param>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The updated route.</returns>
        Task<Route> UpdateRoute(string routeName,
            string? newName = null,
            IEnumerable<Waypoint>? waypoints = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Delete a saved route.
        /// </summary>
        /// <param name="routeName">The name of the route to delete.</param>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        Task DeleteRoute(string routeName,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Save a named zone on the active map: an area to keep out of or to drive slowly through.
        /// </summary>
        /// <param name="zoneName">The name of the zone to save.</param>
        /// <param name="type">The type of the zone: <c>"keepout"</c> or <c>"speed_limit"</c>.</param>
        /// <param name="geometry">The shape of the zone: a circle, box or polygon.</param>
        /// <param name="maxSpeed">The maximum speed inside the zone, in m/s. Required for speed limit zones.</param>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The saved zone.</returns>
        Task<Zone> AddZone(string zoneName,
            string type,
            Struct geometry,
            double? maxSpeed = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get a previously saved zone by name.
        /// </summary>
        /// <param name="zoneName">The name of the zone.</param>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The zone.</returns>
        Task<Zone> GetZone(string zoneName,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// List the saved zones, optionally only those of one type.
        /// </summary>
        /// <param name="type">The type of zone to list, or null for all of them.</param>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The saved zones.</returns>
        Task<Zone[]> ListZones(string? type = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Update a saved zone. Null arguments keep the current values.
        /// </summary>
        /// <param name="zoneName">The name of the zone to update.</param>
        /// <param name="type">The new type, if any.</param>
        /// <param name="geometry">The new geometry, if any.</param>
        /// <param name="maxSpeed">The new maximum speed, in m/s, if any.</param>
        /// <param name="newName">The new name, if any.</param>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The updated zone.</returns>
        Task<Zone> UpdateZone(string zoneName,
            string? type = null,
            Struct? geometry = null,
            double? maxSpeed = null,
            string? newName = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Delete a saved zone.
        /// </summary>
        /// <param name="zoneName">The name of the zone to delete.</param>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        Task DeleteZone(string zoneName,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Plan a path to a saved location and start following it.
        /// </summary>
        /// <param name="locationName">The name of the location to navigate to.</param>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The navigation status once the goal is accepted.</returns>
        Task<Status> NavigateToLocation(string locationName,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Plan a path to a position and start following it.
        /// </summary>
        /// <param name="destination">The position to navigate to.</param>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The navigation status once the goal is accepted.</returns>
        Task<Status> NavigateToPoint(Position destination,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Follow a saved route or an ad hoc list of waypoints.
        /// </summary>
        /// <param name="routeName">The name of a saved route, or null to follow <paramref name="waypoints"/>.</param>
        /// <param name="waypoints">The waypoints to follow when no route name is given.</param>
        /// <param name="startIndex">The index of the waypoint to start from.</param>
        /// <param name="startNearest">Start from the waypoint nearest the machine instead of <paramref name="startIndex"/>.</param>
        /// <param name="loop">Repeat the route indefinitely.</param>
        /// <param name="wait">With <paramref name="loop"/>, return only once the machine has stopped.</param>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The navigation status once the goal is accepted.</returns>
        Task<Status> NavigateRoute(string? routeName = null,
            IEnumerable<Waypoint>? waypoints = null,
            uint startIndex = 0,
            bool startNearest = false,
            bool loop = false,
            bool wait = false,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Plan a path to a position without moving.
        /// </summary>
        /// <param name="destination">The position to plan to.</param>
        /// <param name="start">The position to plan from, or null to use the machine's current position.</param>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The plan, which can be run with <see cref="ExecutePlan"/>.</returns>
        Task<Plan> PlanToPoint(Position destination,
            Position? start = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Plan a path to a saved location without moving.
        /// </summary>
        /// <param name="locationName">The name of the location to plan to.</param>
        /// <param name="start">The position to plan from, or null to use the machine's current position.</param>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The plan, which can be run with <see cref="ExecutePlan"/>.</returns>
        Task<Plan> PlanToLocation(string locationName,
            Position? start = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Follow a plan made by <see cref="PlanToPoint"/> or <see cref="PlanToLocation"/>.
        /// </summary>
        /// <param name="plan">The plan to follow.</param>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The navigation status once the goal is accepted.</returns>
        Task<Status> ExecutePlan(Plan plan,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Drive straight to a saved location without planning around obstacles.
        /// </summary>
        /// <param name="locationName">The name of the location to drive to.</param>
        /// <param name="wait">Whether to wait until the machine has arrived. The service defaults to waiting.</param>
        /// <param name="linearMPerSec">The speed to drive at, in m/s, if set.</param>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The navigation status.</returns>
        Task<Status> GoToLocation(string locationName,
            bool? wait = null,
            double? linearMPerSec = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Drive straight to a position without planning around obstacles.
        /// </summary>
        /// <param name="destination">The position to drive to.</param>
        /// <param name="wait">Whether to wait until the machine has arrived. The service defaults to waiting.</param>
        /// <param name="linearMPerSec">The speed to drive at, in m/s, if set.</param>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The navigation status.</returns>
        Task<Status> GoToPoint(Position destination,
            bool? wait = null,
            double? linearMPerSec = null,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Pause the active goal.
        /// </summary>
        /// <param name="reason">Why the goal is being suspended.</param>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The navigation status.</returns>
        Task<Status> Suspend(string reason = "",
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Resume a suspended goal.
        /// </summary>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The navigation status.</returns>
        Task<Status> Resume(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Cancel the active goal.
        /// </summary>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The navigation status.</returns>
        Task<Status> Cancel(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get the machine's current position on the active map.
        /// </summary>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The current position.</returns>
        Task<Position> GetPosition(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get the navigation status: the machine's position and velocity and the state of the active goal.
        /// </summary>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The navigation status.</returns>
        Task<Status> GetNavigationStatus(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get the properties of the navigation service, such as its map type and the features it supports.
        /// </summary>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The properties.</returns>
        Task<Properties> GetProperties(TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get a layer of the navigation costmap as an occupancy grid.
        /// </summary>
        /// <param name="layer">The costmap layer to get: <c>"auto"</c>, <c>"local"</c> or <c>"global"</c>. Empty means <c>"auto"</c>.</param>
        /// <param name="stride">The factor to downsample the grid by. 0 uses the service's default.</param>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The costmap.</returns>
        Task<GetCostmapResponse> GetCostmap(string layer = "",
            uint stride = 0,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// A client for a navigation service on a machine.
    /// </summary>
    public interface INavigationServiceClient : INavigationService;
}
