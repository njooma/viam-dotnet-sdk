using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Viam.Api.Resources;
using Viam.App.V1;
using Viam.Common.V1;
using Viam.Core.Resources;
using Viam.Core.Resources.Services.MotionService;
using Viam.Service.Motion.V1;
using Model = Viam.Api.Resources.Model;

namespace Viam.ModularResources.Test
{
    /// <summary>
    /// Calls a motion service served by a real module host over gRPC.
    /// </summary>
    public class MotionModuleTests
    {
        private UnixSocketModuleHost Host { get; set; } = null!;

        [OneTimeSetUp]
        public async Task StartModule() =>
            Host = await UnixSocketModuleHost.Start(b => b.RegisterResource<IMotionService, FakeMotion>(),
                new ComponentConfig
                {
                    Api = "rdk:service:motion",
                    Model = "test:motion:fake",
                    Name = "m1",
                    Attributes = new Struct()
                });

        [OneTimeTearDown]
        public async Task StopModule() => await Host.DisposeAsync();

        private MotionServiceClient Client(string name = "m1") =>
            new(new ViamResourceName(MotionServiceClient.SubType, name), Host.Channel,
                NullLogger<MotionServiceClient>.Instance);

        private static Struct Extra(string key) => new() { Fields = { [key] = Value.ForBool(true) } };

        [Test]
        public async Task ServesGetStatusAndDoCommand()
        {
            var status = await Client().GetStatus();
            Assert.That(status.Fields["ready"].BoolValue, Is.True);

            var result = await Client().DoCommand(new Struct { Fields = { ["ping"] = Value.ForBool(true) } });
            Assert.That(result!.Fields["pong"].BoolValue, Is.True);
        }

        [Test]
        public async Task ServesMove()
        {
            var destination = new PoseInFrame { ReferenceFrame = "world", Pose = new Pose { X = 1, Y = 2, Z = 3 } };
            var worldState = new WorldState
            {
                Transforms = { new Transform { ReferenceFrame = "obstacle" } }
            };
            var constraints = new Constraints { LinearConstraint = { new LinearConstraint { LineToleranceMm = 5 } } };

            var success = await Client().Move("arm", destination, worldState, constraints, Extra("move"));

            Assert.That(success, Is.True);
            var call = FakeMotion.LastMove!;
            Assert.That(call.ComponentName, Is.EqualTo("arm"));
            Assert.That(call.Destination, Is.EqualTo(destination));
            Assert.That(call.WorldState, Is.EqualTo(worldState));
            Assert.That(call.Constraints, Is.EqualTo(constraints));
            Assert.That(call.Extra!.Fields.ContainsKey("move"), Is.True);
        }

        [Test]
        public async Task ServesMoveWithoutOptionalArguments()
        {
            var success = await Client().Move("arm", new PoseInFrame { ReferenceFrame = "world" });

            Assert.That(success, Is.True);
            Assert.That(FakeMotion.LastMove!.WorldState, Is.Null);
            Assert.That(FakeMotion.LastMove!.Constraints, Is.Null);
        }

        [Test]
        public async Task ServesMoveOnMap()
        {
            var configuration = new MotionConfiguration { PlanDeviationM = 0.5, LinearMPerSec = 0.2 };
            var obstacles = new[] { new Geometry { Label = "box" } };

            var executionId = await Client().MoveOnMap("base", new Pose { X = 10 }, "slam", configuration, obstacles);

            Assert.That(executionId, Is.EqualTo("map:base:slam:box:0.5"));
        }

        [Test]
        public async Task ServesMoveOnGlobe()
        {
            var destination = new GeoPoint { Latitude = 40.7, Longitude = -74 };
            var obstacles = new[] { new GeoGeometry { Location = new GeoPoint { Latitude = 1 } } };
            var bounds = new[] { new GeoGeometry(), new GeoGeometry() };

            var executionId = await Client().MoveOnGlobe("base", destination, "gps", obstacles, 90,
                new MotionConfiguration { AngularDegsPerSec = 30 }, bounds);
            Assert.That(executionId, Is.EqualTo("globe:base:gps:40.7:1:90:30:2"));

            var withoutHeading = await Client().MoveOnGlobe("base", destination, "gps");
            Assert.That(withoutHeading, Is.EqualTo("globe:base:gps:40.7:0:none:none:0"));
        }

        [Test]
        public async Task ServesGetPose()
        {
            var transforms = new[] { new Transform { ReferenceFrame = "camera" } };

#pragma warning disable CS0618 // GetPose is deprecated in the API but still served
            var pose = await Client().GetPose("gripper", "world", transforms);
#pragma warning restore CS0618

            Assert.That(pose.ReferenceFrame, Is.EqualTo("world"));
            Assert.That(pose.Pose.X, Is.EqualTo(1));
        }

        [Test]
        public async Task ServesStopPlan()
        {
            await Client().StopPlan("base", Extra("stop"));

            Assert.That(FakeMotion.LastStopped, Is.EqualTo("base"));
        }

        [Test]
        public async Task ServesListPlanStatuses()
        {
            var all = await Client().ListPlanStatuses();
            Assert.That(all.Select(s => s.PlanId), Is.EqualTo(new[] { "active", "done" }));

            var active = await Client().ListPlanStatuses(onlyActivePlans: true);
            Assert.That(active.Single().Status.State, Is.EqualTo(PlanState.InProgress));
        }

        [Test]
        public async Task ServesGetPlan()
        {
            var plan = await Client().GetPlan("base", lastPlanOnly: true, executionId: "exec");
            Assert.That(plan.CurrentPlanWithStatus.Plan.ExecutionId, Is.EqualTo("exec"));
            Assert.That(plan.ReplanHistory, Is.Empty);

            var latest = await Client().GetPlan("base");
            Assert.That(latest.CurrentPlanWithStatus.Plan.ExecutionId, Is.EqualTo("latest"));
            Assert.That(latest.ReplanHistory, Has.Count.EqualTo(1));
        }

        [Test]
        public void UnknownResourceIsNotFound()
        {
            var ex = Assert.ThrowsAsync<RpcException>(async () => await Client("missing").StopPlan("base"));
            Assert.That(ex!.StatusCode, Is.EqualTo(StatusCode.NotFound));
        }
    }

    internal sealed record MoveCall(
        string ComponentName,
        PoseInFrame Destination,
        WorldState? WorldState,
        Constraints? Constraints,
        Struct? Extra);

    internal sealed class FakeMotion(ViamResourceName resourceName) : IMotionService, IModularResourceService,
        IAsyncReconfigurable
    {
        public static Model Model { get; } = new("test", "motion", "fake");
        public static SubType SubType { get; } = MotionServiceClient.SubType;
        public ViamResourceName ResourceName { get; } = resourceName;

        public static MoveCall? LastMove { get; private set; }
        public static string? LastStopped { get; private set; }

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

        public Task<bool> Move(string componentName, PoseInFrame destination, WorldState? worldState = null,
            Constraints? constraints = null, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            LastMove = new MoveCall(componentName, destination, worldState, constraints, extra);
            return Task.FromResult(true);
        }

        public Task<string> MoveOnMap(string componentName, Pose destination, string slamServiceName,
            MotionConfiguration? configuration = null, Geometry[]? obstacles = null, Struct? extra = null,
            TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(
                $"map:{componentName}:{slamServiceName}:{string.Join(",", obstacles!.Select(o => o.Label))}:{configuration!.PlanDeviationM}");

        public Task<string> MoveOnGlobe(string componentName, GeoPoint destination, string movementSensorName,
            GeoGeometry[]? obstacles = null, double? heading = null, MotionConfiguration? configuration = null,
            GeoGeometry[]? boundingRegions = null, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var obstacle = obstacles!.Length > 0 ? obstacles[0].Location.Latitude : 0;
            var speed = configuration?.HasAngularDegsPerSec == true ? configuration.AngularDegsPerSec.ToString() : "none";
            return Task.FromResult(
                $"globe:{componentName}:{movementSensorName}:{destination.Latitude}:{obstacle}:{heading?.ToString() ?? "none"}:{speed}:{boundingRegions!.Length}");
        }

        public Task<PoseInFrame> GetPose(string componentName, string destinationFrame,
            Transform[]? supplementalTransforms = null, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new PoseInFrame
            {
                ReferenceFrame = destinationFrame,
                Pose = new Pose { X = supplementalTransforms!.Length }
            });

        public Task StopPlan(string componentName, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            LastStopped = componentName;
            return Task.CompletedTask;
        }

        public Task<PlanStatusWithID[]> ListPlanStatuses(bool onlyActivePlans = false, Struct? extra = null,
            TimeSpan? timeout = null, CancellationToken cancellationToken = default)
        {
            var active = new PlanStatusWithID
            {
                PlanId = "active",
                ComponentName = "base",
                ExecutionId = "exec",
                Status = new PlanStatus { State = PlanState.InProgress, Timestamp = Timestamp.FromDateTime(DateTime.UnixEpoch) }
            };
            var done = new PlanStatusWithID
            {
                PlanId = "done",
                ComponentName = "base",
                ExecutionId = "exec",
                Status = new PlanStatus { State = PlanState.Succeeded }
            };
            return Task.FromResult(onlyActivePlans ? new[] { active } : new[] { active, done });
        }

        public Task<GetPlanResponse> GetPlan(string componentName, bool lastPlanOnly = false,
            string? executionId = null, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            PlanWithStatus WithStatus(string id) => new()
            {
                Plan = new Plan { Id = id, ComponentName = componentName, ExecutionId = executionId ?? "latest" },
                Status = new PlanStatus { State = PlanState.InProgress }
            };

            var response = new GetPlanResponse { CurrentPlanWithStatus = WithStatus("current") };
            if (!lastPlanOnly)
                response.ReplanHistory.Add(WithStatus("previous"));
            return Task.FromResult(response);
        }
    }
}
