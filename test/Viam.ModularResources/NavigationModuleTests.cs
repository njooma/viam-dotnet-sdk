using System.Collections.Concurrent;
using System.Net.Sockets;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Viam.Api.Resources;
using Viam.App.V1;
using Viam.Common.V1;
using Viam.Core.Resources;
using Viam.Core.Resources.Services.NavigationService;
using Viam.Module.V1;
using Viam.Service.Navigation.V1;
using Location = Viam.Service.Navigation.V1.Location;
using Model = Viam.Api.Resources.Model;
using NavStatus = Viam.Service.Navigation.V1.Status;

namespace Viam.ModularResources.Test
{
    /// <summary>
    /// Runs a module serving a fake navigation service on a Unix socket and calls every RPC through the real client.
    /// </summary>
    public class NavigationModuleTests
    {
        private string _socket = null!;
        private Module _module = null!;
        private Viam.Core.Grpc.GrpcChannel _channel = null!;

        private static readonly Position Here = new() { Pose = new Pose { X = 1, Y = 2 } };
        private static readonly Position There = new()
        {
            GeoPose = new GeoPose { Location = new GeoPoint { Latitude = 40.7, Longitude = -74 }, Heading = 90 }
        };
        private static Struct Extra => new() { Fields = { ["k"] = Value.ForString("v") } };

        [OneTimeSetUp]
        public async Task StartModule()
        {
            _socket = Path.Combine(Path.GetTempPath(), $"nm{Guid.NewGuid():N}"[..10] + ".sock");
            _module = new ModuleBuilder(new ModuleArguments(_socket, LogLevel.Warning, TcpMode: false))
                .RegisterResource<INavigationService, FakeNavigation>()
                .Build();
            await _module.Start();

            var handler = new SocketsHttpHandler
            {
                ConnectCallback = async (_, ct) =>
                {
                    var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                    await socket.ConnectAsync(new UnixDomainSocketEndPoint(_socket), ct);
                    return new NetworkStream(socket, ownsSocket: true);
                }
            };
            var grpcChannel = Grpc.Net.Client.GrpcChannel.ForAddress("http://localhost",
                new Grpc.Net.Client.GrpcChannelOptions { HttpHandler = handler });
            _channel = new Viam.Core.Grpc.GrpcChannel(grpcChannel, "module"); // disposes grpcChannel

            var moduleClient = new Viam.Module.V1.ModuleService.ModuleServiceClient(_channel);
            await moduleClient.AddResourceAsync(new AddResourceRequest
            {
                Config = new ComponentConfig
                {
                    Api = "rdk:service:navigation",
                    Model = "test:navigation:fake",
                    Name = "nav",
                    Attributes = new Struct()
                }
            });
        }

        [OneTimeTearDown]
        public async Task StopModule()
        {
            _channel.Dispose();
            await _module.Stop();
            File.Delete(_socket);
        }

        private NavigationServiceClient Client(string name = "nav") =>
            new(new ViamResourceName(NavigationServiceClient.SubType, name), _channel,
                NullLogger<NavigationServiceClient>.Instance);

        [Test]
        public async Task ReadyAdvertisesTheNavigationModel()
        {
            var moduleClient = new Viam.Module.V1.ModuleService.ModuleServiceClient(_channel);
            var ready = await moduleClient.ReadyAsync(new ReadyRequest { ParentAddress = "/tmp/unused-parent.sock" });
            var handler = ready.Handlermap.Handlers.Single();
            Assert.That(handler.Subtype.ProtoService, Is.EqualTo("viam.service.navigation.v1.NavigationService"));
            Assert.That(handler.Models, Is.EqualTo(new[] { "test:navigation:fake" }));
        }

        [Test]
        public async Task ServesGetStatusAndDoCommand()
        {
            var status = await Client().GetStatus();
            Assert.That(status.Fields["ready"].BoolValue, Is.True);

            var result = await Client().DoCommand(new Struct { Fields = { ["ping"] = Value.ForBool(true) } });
            Assert.That(result!.Fields["pong"].BoolValue, Is.True);
        }

        [Test]
        public async Task ServesLocationCrud()
        {
            var client = Client();
            var added = await client.AddLocation("loc-a", There, Extra);
            Assert.That(added.Name, Is.EqualTo("loc-a"));
            Assert.That(added.Position, Is.EqualTo(There));

            var atCurrentPosition = await client.AddLocation("loc-b");
            Assert.That(atCurrentPosition.Position, Is.EqualTo(Here), "a null position means the current position");

            Assert.That((await client.GetLocation("loc-a")).Position, Is.EqualTo(There));
            Assert.That((await client.ListLocations()).Select(l => l.Name),
                Is.SupersetOf(new[] { "loc-a", "loc-b" }));

            var renamed = await client.UpdateLocation("loc-b", newName: "loc-c");
            Assert.That(renamed.Name, Is.EqualTo("loc-c"));
            Assert.That(renamed.Position, Is.EqualTo(Here), "a null position keeps the current one");

            var moved = await client.UpdateLocation("loc-c", There);
            Assert.That(moved.Name, Is.EqualTo("loc-c"), "a null name keeps the current one");
            Assert.That(moved.Position, Is.EqualTo(There));

            await client.DeleteLocation("loc-c");
            var ex = Assert.ThrowsAsync<RpcException>(async () => await client.GetLocation("loc-c"));
            Assert.That(ex!.StatusCode, Is.EqualTo(StatusCode.NotFound));
        }

        [Test]
        public async Task ServesRouteCrud()
        {
            var client = Client();
            Waypoint[] waypoints = [new() { Location = "loc-a" }, new() { Position = There }];
            var added = await client.AddRoute("route-a", waypoints);
            Assert.That(added.Waypoints, Is.EqualTo(waypoints));

            Assert.That((await client.GetRoute("route-a")).Waypoints, Is.EqualTo(waypoints));
            Assert.That((await client.ListRoutes()).Select(r => r.Name), Does.Contain("route-a"));

            var renamed = await client.UpdateRoute("route-a", newName: "route-b");
            Assert.That(renamed.Name, Is.EqualTo("route-b"));
            Assert.That(renamed.Waypoints, Is.EqualTo(waypoints), "null waypoints keep the current ones");

            var cleared = await client.UpdateRoute("route-b", waypoints: []);
            Assert.That(cleared.Waypoints, Is.Empty, "an empty list clears the waypoints");

            await client.DeleteRoute("route-b");
            Assert.That((await client.ListRoutes()).Select(r => r.Name), Does.Not.Contain("route-b"));
        }

        [Test]
        public async Task ServesZoneCrud()
        {
            var client = Client();
            var geometry = new Struct { Fields = { ["radius_m"] = Value.ForNumber(3) } };
            var keepout = await client.AddZone("zone-a", "keepout", geometry);
            Assert.That(keepout.HasMaxSpeed, Is.False);
            Assert.That(keepout.Geometry, Is.EqualTo(geometry));

            var slow = await client.AddZone("zone-b", "speed_limit", geometry, maxSpeed: 0.5);
            Assert.That(slow.MaxSpeed, Is.EqualTo(0.5));

            Assert.That((await client.GetZone("zone-a")).Type, Is.EqualTo("keepout"));
            Assert.That((await client.ListZones("speed_limit")).Select(z => z.Name), Is.EqualTo(new[] { "zone-b" }));
            Assert.That((await client.ListZones()).Select(z => z.Name), Is.SupersetOf(new[] { "zone-a", "zone-b" }));

            var updated = await client.UpdateZone("zone-a", maxSpeed: 1.5, newName: "zone-c");
            Assert.That(updated.Name, Is.EqualTo("zone-c"));
            Assert.That(updated.MaxSpeed, Is.EqualTo(1.5));
            Assert.That(updated.Type, Is.EqualTo("keepout"), "a null type keeps the current one");
            Assert.That(updated.Geometry, Is.EqualTo(geometry), "a null geometry keeps the current one");

            await client.DeleteZone("zone-c");
            Assert.That((await client.ListZones()).Select(z => z.Name), Does.Not.Contain("zone-c"));
        }

        [Test]
        public async Task ServesNavigation()
        {
            var client = Client();

            var toLocation = await client.NavigateToLocation("loc-a", Extra);
            Assert.That(toLocation.Goal.Mode, Is.EqualTo(NavMode.Planned));
            Assert.That(toLocation.Goal.Location, Is.EqualTo("loc-a"));
            Assert.That(toLocation.Extra, Is.EqualTo(Extra), "extra reaches the resource");

            var toPoint = await client.NavigateToPoint(There);
            Assert.That(toPoint.Goal.Target, Is.EqualTo(There));

            var adHoc = await client.NavigateRoute(waypoints: [new Waypoint { Position = There }], startIndex: 2,
                startNearest: true, loop: true, wait: true);
            Assert.That(adHoc.Goal.Mode, Is.EqualTo(NavMode.Route));
            Assert.That(adHoc.Goal.Route.Name, Is.Empty);
            Assert.That(adHoc.Goal.Route.Waypoints.Single().Position, Is.EqualTo(There));
            Assert.That(adHoc.Goal.Route.Index, Is.EqualTo(2));
            Assert.That(adHoc.Goal.Route.Loop, Is.True);
            Assert.That(adHoc.Extra.Fields["start_nearest"].BoolValue, Is.True);
            Assert.That(adHoc.Extra.Fields["wait"].BoolValue, Is.True);

            var saved = await client.NavigateRoute("route-z");
            Assert.That(saved.Goal.Route.Name, Is.EqualTo("route-z"));
            Assert.That(saved.Goal.Route.Loop, Is.False);
        }

        [Test]
        public async Task ServesDirectDriving()
        {
            var client = Client();

            var defaults = await client.GoToLocation("loc-a");
            Assert.That(defaults.Goal.Mode, Is.EqualTo(NavMode.Direct));
            Assert.That(defaults.Goal.Location, Is.EqualTo("loc-a"));
            Assert.That(defaults.Extra.Fields["wait"].KindCase, Is.EqualTo(Value.KindOneofCase.NullValue));
            Assert.That(defaults.Extra.Fields["speed"].KindCase, Is.EqualTo(Value.KindOneofCase.NullValue));

            var explicitArgs = await client.GoToPoint(There, wait: false, linearMPerSec: 0.25);
            Assert.That(explicitArgs.Goal.Target, Is.EqualTo(There));
            Assert.That(explicitArgs.Extra.Fields["wait"].BoolValue, Is.False);
            Assert.That(explicitArgs.Extra.Fields["speed"].NumberValue, Is.EqualTo(0.25));
        }

        [Test]
        public async Task ServesPlanning()
        {
            var client = Client();

            var toPoint = await client.PlanToPoint(There);
            Assert.That(toPoint.Path, Is.EqualTo(new[] { Here, There }));
            Assert.That(toPoint.HasLocation, Is.False);

            var fromThere = await client.PlanToLocation("loc-a", start: There);
            Assert.That(fromThere.Path.First(), Is.EqualTo(There));
            Assert.That(fromThere.Location, Is.EqualTo("loc-a"));

            var executing = await client.ExecutePlan(toPoint);
            Assert.That(executing.Goal.Progress.Path, Is.EqualTo(toPoint.Path));
            Assert.That(executing.Goal.Progress.LengthM, Is.EqualTo(toPoint.LengthM));
        }

        [Test]
        public async Task ServesGoalControlAndState()
        {
            var client = Client();

            var suspended = await client.Suspend("obstacle");
            Assert.That(suspended.Goal.State, Is.EqualTo(GoalState.Suspended));
            Assert.That(suspended.Goal.SuspendReason, Is.EqualTo("obstacle"));
            Assert.That((await client.Resume()).Goal.State, Is.EqualTo(GoalState.Active));
            Assert.That((await client.Cancel()).Goal.State, Is.EqualTo(GoalState.Canceled));

            Assert.That(await client.GetPosition(), Is.EqualTo(Here));
            var status = await client.GetNavigationStatus(Extra);
            Assert.That(status.Localized, Is.True);
            Assert.That(status.Position, Is.EqualTo(Here));
            Assert.That(status.Extra, Is.EqualTo(Extra));

            var properties = await client.GetProperties();
            Assert.That(properties.MapType, Is.EqualTo(MapType.Gps));
            Assert.That(properties.RoutesSupported, Is.True);
        }

        [Test]
        public async Task ServesCostmap()
        {
            var costmap = await Client().GetCostmap("local", 2);
            Assert.That(costmap.Available, Is.True);
            Assert.That(costmap.Layer, Is.EqualTo("local"));
            Assert.That(costmap.Width, Is.EqualTo(2));
            Assert.That(costmap.Data.ToByteArray(), Is.EqualTo(new byte[] { 0, 100, 255 }));

            Assert.That((await Client().GetCostmap()).Layer, Is.EqualTo("auto"));
        }

        [Test]
        public void UnknownResourceIsNotFound()
        {
            var ex = Assert.ThrowsAsync<RpcException>(async () => await Client("missing").GetPosition());
            Assert.That(ex!.StatusCode, Is.EqualTo(StatusCode.NotFound));
        }
    }

    internal sealed class FakeNavigation(ViamResourceName resourceName)
        : INavigationService, IModularResourceService, IAsyncReconfigurable
    {
        private static readonly Position Here = new() { Pose = new Pose { X = 1, Y = 2 } };

        private readonly ConcurrentDictionary<string, Location> _locations = new();
        private readonly ConcurrentDictionary<string, Route> _routes = new();
        private readonly ConcurrentDictionary<string, Zone> _zones = new();

        public static Model Model { get; } = new("test", "navigation", "fake");
        public static SubType SubType { get; } = NavigationServiceClient.SubType;
        public ViamResourceName ResourceName { get; } = resourceName;

        public ValueTask Reconfigure(ComponentConfig config, Dependencies dependencies) => ValueTask.CompletedTask;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        public ValueTask<Struct> GetStatus(TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(new Struct { Fields = { ["ready"] = Value.ForBool(true) } });

        public ValueTask<Struct?> DoCommand(Struct command, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<Struct?>(new Struct
            {
                Fields = { ["pong"] = Value.ForBool(command.Fields["ping"].BoolValue) }
            });

        private static T Find<T>(ConcurrentDictionary<string, T> items, string name) =>
            items.TryGetValue(name, out var item) ? item : throw new KeyNotFoundException($"{name} not found");

        private static T Rename<T>(ConcurrentDictionary<string, T> items, string name, string? newName, T item)
        {
            if (newName == null)
            {
                items[name] = item;
                return item;
            }
            items.TryRemove(name, out _);
            items[newName] = item;
            return item;
        }

        public Task<Location> AddLocation(string locationName, Position? position = null, Struct? extra = null,
            TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(_locations[locationName] = new Location { Name = locationName, Position = position ?? Here });

        public Task<Location> GetLocation(string locationName, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => Task.FromResult(Find(_locations, locationName));

        public Task<Location[]> ListLocations(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => Task.FromResult(_locations.Values.ToArray());

        public Task<Location> UpdateLocation(string locationName, Position? position = null, string? newName = null,
            Struct? extra = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
        {
            var location = Find(_locations, locationName).Clone();
            if (position != null) location.Position = position;
            if (newName != null) location.Name = newName;
            return Task.FromResult(Rename(_locations, locationName, newName, location));
        }

        public Task DeleteLocation(string locationName, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => Task.FromResult(_locations.TryRemove(locationName, out _));

        public Task<Route> AddRoute(string routeName, IEnumerable<Waypoint>? waypoints = null, Struct? extra = null,
            TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(_routes[routeName] = new Route { Name = routeName, Waypoints = { waypoints ?? [] } });

        public Task<Route> GetRoute(string routeName, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => Task.FromResult(Find(_routes, routeName));

        public Task<Route[]> ListRoutes(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => Task.FromResult(_routes.Values.ToArray());

        public Task<Route> UpdateRoute(string routeName, string? newName = null, IEnumerable<Waypoint>? waypoints = null,
            Struct? extra = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
        {
            var route = Find(_routes, routeName).Clone();
            if (newName != null) route.Name = newName;
            if (waypoints != null)
            {
                route.Waypoints.Clear();
                route.Waypoints.Add(waypoints);
            }
            return Task.FromResult(Rename(_routes, routeName, newName, route));
        }

        public Task DeleteRoute(string routeName, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => Task.FromResult(_routes.TryRemove(routeName, out _));

        public Task<Zone> AddZone(string zoneName, string type, Struct geometry, double? maxSpeed = null,
            Struct? extra = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
        {
            var zone = new Zone { Name = zoneName, Type = type, Geometry = geometry };
            if (maxSpeed.HasValue) zone.MaxSpeed = maxSpeed.Value;
            return Task.FromResult(_zones[zoneName] = zone);
        }

        public Task<Zone> GetZone(string zoneName, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => Task.FromResult(Find(_zones, zoneName));

        public Task<Zone[]> ListZones(string? type = null, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(_zones.Values.Where(z => type == null || z.Type == type).ToArray());

        public Task<Zone> UpdateZone(string zoneName, string? type = null, Struct? geometry = null,
            double? maxSpeed = null, string? newName = null, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var zone = Find(_zones, zoneName).Clone();
            if (type != null) zone.Type = type;
            if (geometry != null) zone.Geometry = geometry;
            if (maxSpeed.HasValue) zone.MaxSpeed = maxSpeed.Value;
            if (newName != null) zone.Name = newName;
            return Task.FromResult(Rename(_zones, zoneName, newName, zone));
        }

        public Task DeleteZone(string zoneName, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => Task.FromResult(_zones.TryRemove(zoneName, out _));

        private static NavStatus Status(GoalStatus goal, Struct? extra = null) => new()
        {
            Position = Here,
            Localized = true,
            Goal = goal,
            Extra = extra ?? new Struct()
        };

        private static Value Nullable(bool? value) => value.HasValue ? Value.ForBool(value.Value) : Value.ForNull();
        private static Value Nullable(double? value) => value.HasValue ? Value.ForNumber(value.Value) : Value.ForNull();

        public Task<NavStatus> NavigateToLocation(string locationName, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Status(new GoalStatus { Mode = NavMode.Planned, Location = locationName }, extra));

        public Task<NavStatus> NavigateToPoint(Position destination, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Status(new GoalStatus { Mode = NavMode.Planned, Target = destination }, extra));

        public Task<NavStatus> NavigateRoute(string? routeName = null, IEnumerable<Waypoint>? waypoints = null,
            uint startIndex = 0, bool startNearest = false, bool loop = false, bool wait = false, Struct? extra = null,
            TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(Status(
                new GoalStatus
                {
                    Mode = NavMode.Route,
                    Route = new RouteProgress
                    {
                        Name = routeName ?? "",
                        Waypoints = { waypoints ?? [] },
                        Index = startIndex,
                        Loop = loop
                    }
                },
                new Struct
                {
                    Fields = { ["start_nearest"] = Value.ForBool(startNearest), ["wait"] = Value.ForBool(wait) }
                }));

        public Task<Plan> PlanToPoint(Position destination, Position? start = null, Struct? extra = null,
            TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(new Plan { Path = { start ?? Here, destination }, LengthM = 12.5 });

        public Task<Plan> PlanToLocation(string locationName, Position? start = null, Struct? extra = null,
            TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(new Plan { Path = { start ?? Here }, Location = locationName, LengthM = 3 });

        public Task<NavStatus> ExecutePlan(Plan plan, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Status(new GoalStatus
            {
                Mode = NavMode.Planned,
                Progress = new Progress { Path = { plan.Path }, LengthM = plan.LengthM }
            }));

        public Task<NavStatus> GoToLocation(string locationName, bool? wait = null, double? linearMPerSec = null,
            Struct? extra = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(Status(new GoalStatus { Mode = NavMode.Direct, Location = locationName },
                new Struct { Fields = { ["wait"] = Nullable(wait), ["speed"] = Nullable(linearMPerSec) } }));

        public Task<NavStatus> GoToPoint(Position destination, bool? wait = null, double? linearMPerSec = null,
            Struct? extra = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(Status(new GoalStatus { Mode = NavMode.Direct, Target = destination },
                new Struct { Fields = { ["wait"] = Nullable(wait), ["speed"] = Nullable(linearMPerSec) } }));

        public Task<NavStatus> Suspend(string reason = "", Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Status(new GoalStatus { State = GoalState.Suspended, SuspendReason = reason }));

        public Task<NavStatus> Resume(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Status(new GoalStatus { State = GoalState.Active }));

        public Task<NavStatus> Cancel(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Status(new GoalStatus { State = GoalState.Canceled }));

        public Task<Position> GetPosition(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => Task.FromResult(Here);

        public Task<NavStatus> GetNavigationStatus(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Status(new GoalStatus { State = GoalState.Active }, extra));

        public Task<Properties> GetProperties(TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(new Properties { MapType = MapType.Gps, RoutesSupported = true, RobotRadiusM = 0.3 });

        public Task<GetCostmapResponse> GetCostmap(string layer = "", uint stride = 0, Struct? extra = null,
            TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(new GetCostmapResponse
            {
                Available = true,
                Layer = layer == "" ? "auto" : layer,
                Width = stride,
                Data = ByteString.CopyFrom(0, 100, 255)
            });
    }
}
