using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Viam.Api.Resources;
using Viam.App.Packages.V1;
using Viam.Common.V1;
using Viam.Core.Clients;
using Viam.Core.Resources;
using Viam.Robot.V1;
using GrpcChannel = Viam.Core.Grpc.GrpcChannel;
using Status = Grpc.Core.Status;
using UploadMetadata = Viam.App.Datasync.V1.UploadMetadata;

namespace Viam.Core.Test.Clients
{
    /// <summary>
    /// Tests the machine client's RobotService methods against an in-process fake machine, checking both the request
    /// the machine receives and how the response is mapped.
    /// </summary>
    public class MachineClientMethodsTests
    {
        private sealed class TestMachineClient(ViamChannel channel)
            : MachineClientBase(NullLoggerFactory.Instance, channel);

        private static FakeMachineServer Server { get; set; } = null!;

        private static FakeMachineState State => Server.State;

        [OneTimeSetUp]
        public async Task StartServer() => Server = await FakeMachineServer.StartAsync();

        [OneTimeTearDown]
        public async Task StopServer() => await Server.DisposeAsync();

        [SetUp]
        public void ResetState()
        {
            State.RobotRequests.Clear();
            State.RobotResponses.Clear();
            State.RobotErrors.Clear();
        }

        private static TestMachineClient Connect() =>
            new(new GrpcChannel(global::Grpc.Net.Client.GrpcChannel.ForAddress(Server.Address),
                Server.Address.ToString()));

        private static T Request<T>(string method) where T : IMessage => (T)State.RobotRequests[method];

        private static readonly DateTimeOffset Time1 = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        private static readonly DateTimeOffset Time2 = new(2026, 6, 7, 8, 9, 10, TimeSpan.Zero);

        [Test]
        public async Task GetMachineStatusMapsTheResponse()
        {
            var response = new GetMachineStatusResponse
            {
                State = GetMachineStatusResponse.Types.State.Running,
                Config = new ConfigStatus { Revision = "rev-1", LastUpdated = Timestamp.FromDateTimeOffset(Time1) },
                Resources =
                {
                    new ResourceStatus
                    {
                        Name = new ResourceName
                        {
                            Namespace = "rdk", Type = "component", Subtype = "motor", Name = "m1"
                        },
                        State = ResourceStatus.Types.State.Ready,
                        LastUpdated = Timestamp.FromDateTimeOffset(Time2),
                        Revision = "rev-1",
                        CloudMetadata = new GetCloudMetadataResponse
                        {
                            PrimaryOrgId = "org", LocationId = "loc", MachineId = "machine", MachinePartId = "part"
                        },
                        Reachability = ResourceStatus.Types.Reachability.Reachable
                    },
                    new ResourceStatus
                    {
                        Name = new ResourceName
                        {
                            Namespace = "rdk", Type = "component", Subtype = "arm", Name = "remote1:a1"
                        },
                        State = ResourceStatus.Types.State.Unhealthy,
                        Error = "broken",
                        Reachability = ResourceStatus.Types.Reachability.RemoteDisconnected,
                        Remote = "remote1"
                    }
                },
                Modules =
                {
                    new ModuleStatus
                    {
                        ModuleName = "mod",
                        State = ModuleStatus.Types.State.Unhealthy,
                        LastUpdated = Timestamp.FromDateTimeOffset(Time1),
                        Error = "crashed",
                        ConsecutiveFailures = 3
                    }
                },
                Packages =
                {
                    new PackageStatus
                    {
                        Name = "pkg",
                        Type = PackageType.MlModel,
                        State = PackageStatus.Types.State.Downloading,
                        Version = "1.2.3",
                        BytesDownloaded = 10,
                        TotalBytes = 100
                    }
                },
                JobStatuses =
                {
                    new JobStatus
                    {
                        JobName = "job",
                        RecentSuccessfulRuns = { Timestamp.FromDateTimeOffset(Time1) },
                        RecentFailedRuns = { Timestamp.FromDateTimeOffset(Time2) }
                    }
                }
            };
            State.RobotResponses[nameof(RobotService.RobotServiceBase.GetMachineStatus)] = response;
            await using var client = Connect();

            var status = await client.GetMachineStatusAsync();

            Assert.That(State.RobotRequests, Does.ContainKey("GetMachineStatus"));
            Assert.That(status.State, Is.EqualTo(GetMachineStatusResponse.Types.State.Running));
            Assert.That(status.Config, Is.EqualTo(new MachineConfigStatus("rev-1", Time1)));

            Assert.That(status.Resources, Has.Count.EqualTo(2));
            Assert.That(status.Resources[0], Is.EqualTo(new MachineResourceStatus(
                new ViamResourceName(new SubType("rdk", "component", "motor"), "m1"),
                ResourceStatus.Types.State.Ready,
                Time2,
                "rev-1",
                null,
                new CloudMetadata("org", "loc", "machine", "part"),
                ResourceStatus.Types.Reachability.Reachable,
                null)));
            Assert.That(status.Resources[1], Is.EqualTo(new MachineResourceStatus(
                new ViamResourceName(new SubType("rdk", "component", "arm"), "remote1:a1"),
                ResourceStatus.Types.State.Unhealthy,
                null,
                "",
                "broken",
                null,
                ResourceStatus.Types.Reachability.RemoteDisconnected,
                "remote1")));

            Assert.That(status.Modules, Is.EqualTo(new[]
            {
                new MachineModuleStatus("mod", ModuleStatus.Types.State.Unhealthy, Time1, "crashed", 3)
            }));
            Assert.That(status.Packages, Is.EqualTo(new[]
            {
                new MachinePackageStatus("pkg", PackageType.MlModel, PackageStatus.Types.State.Downloading, null, null,
                    "1.2.3", 10, 100)
            }));
            Assert.That(status.Jobs, Has.Count.EqualTo(1));
            Assert.That(status.Jobs[0].JobName, Is.EqualTo("job"));
            Assert.That(status.Jobs[0].RecentSuccessfulRuns, Is.EqualTo(new[] { Time1 }));
            Assert.That(status.Jobs[0].RecentFailedRuns, Is.EqualTo(new[] { Time2 }));
        }

        [Test]
        public async Task GetMachineStatusHandlesAnEmptyResponse()
        {
            await using var client = Connect();

            var status = await client.GetMachineStatusAsync();

            Assert.That(status.State, Is.EqualTo(GetMachineStatusResponse.Types.State.Unspecified));
            Assert.That(status.Config, Is.EqualTo(new MachineConfigStatus("", null)));
            Assert.That(status.Resources, Is.Empty);
            Assert.That(status.Modules, Is.Empty);
            Assert.That(status.Packages, Is.Empty);
            Assert.That(status.Jobs, Is.Empty);
        }

        [Test]
        public async Task GetVersionMapsTheResponse()
        {
            State.RobotResponses["GetVersion"] =
                new GetVersionResponse { Platform = "rdk", Version = "0.80.0", ApiVersion = "v0.1.603" };
            await using var client = Connect();

            var version = await client.GetVersionAsync();

            Assert.That(State.RobotRequests, Does.ContainKey("GetVersion"));
            Assert.That(version, Is.EqualTo(new MachineVersion("rdk", "0.80.0", "v0.1.603")));
        }

        [Test]
        public async Task ShutdownSendsTheRequest()
        {
            await using var client = Connect();

            await client.ShutdownAsync();

            Assert.That(State.RobotRequests, Does.ContainKey("Shutdown"));
        }

        [TestCase(StatusCode.Internal)]
        [TestCase(StatusCode.Unknown)]
        public async Task ShutdownTreatsTheMachineGoingAwayAsSuccess(StatusCode code)
        {
            State.RobotErrors["Shutdown"] = new RpcException(new Status(code, "gone"));
            await using var client = Connect();

            Assert.That(async () => await client.ShutdownAsync(), Throws.Nothing);
        }

        [TestCase(StatusCode.Unavailable)]
        [TestCase(StatusCode.DeadlineExceeded)]
        [TestCase(StatusCode.PermissionDenied)]
        public async Task ShutdownRethrowsOtherErrors(StatusCode code)
        {
            State.RobotErrors["Shutdown"] = new RpcException(new Status(code, "failed"));
            await using var client = Connect();

            var ex = Assert.ThrowsAsync<RpcException>(async () => await client.ShutdownAsync());
            Assert.That(ex!.StatusCode, Is.EqualTo(code));
        }

        [Test]
        public async Task RestartModuleByIdSendsTheId()
        {
            await using var client = Connect();

            await client.RestartModuleAsync(moduleId: "viam:my-module");

            var request = Request<RestartModuleRequest>("RestartModule");
            Assert.That(request.IdOrNameCase, Is.EqualTo(RestartModuleRequest.IdOrNameOneofCase.ModuleId));
            Assert.That(request.ModuleId, Is.EqualTo("viam:my-module"));
        }

        [Test]
        public async Task RestartModuleByNameSendsTheName()
        {
            await using var client = Connect();

            await client.RestartModuleAsync(moduleName: "my-module");

            var request = Request<RestartModuleRequest>("RestartModule");
            Assert.That(request.IdOrNameCase, Is.EqualTo(RestartModuleRequest.IdOrNameOneofCase.ModuleName));
            Assert.That(request.ModuleName, Is.EqualTo("my-module"));
        }

        [TestCase(null, null)]
        [TestCase("", "")]
        [TestCase("viam:my-module", "my-module")]
        public async Task RestartModuleRequiresExactlyOneOfIdAndName(string? id, string? name)
        {
            await using var client = Connect();

            Assert.ThrowsAsync<ArgumentException>(async () => await client.RestartModuleAsync(id, name));
            Assert.That(State.RobotRequests, Does.Not.ContainKey("RestartModule"));
        }

        [Test]
        public async Task GetModelsFromModulesMapsTheResponse()
        {
            var model = new ModuleModel
            {
                ModuleName = "mod",
                Model = "acme:demo:thing",
                Api = "rdk:component:sensor",
                FromLocalModule = true
            };
            State.RobotResponses["GetModelsFromModules"] = new GetModelsFromModulesResponse { Models = { model } };
            await using var client = Connect();

            var models = await client.GetModelsFromModulesAsync();

            Assert.That(State.RobotRequests, Does.ContainKey("GetModelsFromModules"));
            Assert.That(models, Is.EqualTo(new[] { model }));
        }

        [Test]
        public async Task GetPoseSendsTheRequestAndReturnsThePose()
        {
            var pose = new PoseInFrame { ReferenceFrame = "arm", Pose = new Pose { X = 1, Y = 2, Z = 3, Theta = 90 } };
            State.RobotResponses["GetPose"] = new GetPoseResponse { Pose = pose };
            var transform = new Transform { ReferenceFrame = "extra-frame" };
            var extra = new Struct { Fields = { ["key"] = Value.ForString("value") } };
            await using var client = Connect();

            var result = await client.GetPoseAsync("gripper", "arm", [transform], extra);

            var request = Request<GetPoseRequest>("GetPose");
            Assert.That(request.ComponentName, Is.EqualTo("gripper"));
            Assert.That(request.DestinationFrame, Is.EqualTo("arm"));
            Assert.That(request.SupplementalTransforms, Is.EqualTo(new[] { transform }));
            Assert.That(request.Extra, Is.EqualTo(extra));
            Assert.That(result, Is.EqualTo(pose));
        }

        [Test]
        public async Task GetPoseDefaultsToTheWorldFrame()
        {
            await using var client = Connect();

            await client.GetPoseAsync("gripper");

            var request = Request<GetPoseRequest>("GetPose");
            Assert.That(request.DestinationFrame, Is.Empty);
            Assert.That(request.SupplementalTransforms, Is.Empty);
            Assert.That(request.Extra, Is.Null);
        }

        [Test]
        public async Task TransformPoseAllowsNoSupplementalTransforms()
        {
            var source = new PoseInFrame { ReferenceFrame = "camera", Pose = new Pose { X = 1 } };
            var transformed = new PoseInFrame { ReferenceFrame = "world", Pose = new Pose { X = 2 } };
            State.RobotResponses["TransformPose"] = new TransformPoseResponse { Pose = transformed };
            await using var client = Connect();

            var result = await client.TransformPoseAsync("world", source);

            var request = Request<TransformPoseRequest>("TransformPose");
            Assert.That(request.Destination, Is.EqualTo("world"));
            Assert.That(request.Source, Is.EqualTo(source));
            Assert.That(request.SupplementalTransforms, Is.Empty);
            Assert.That(result, Is.EqualTo(transformed));
        }

        [Test]
        public async Task UploadDataFromPathSendsTheRequestAndReturnsTheResponse()
        {
            var response = new UploadDataFromPathResponse
            {
                FilesUploaded = 2,
                FilesFailed = 1,
                BytesUploaded = 300,
                BytesTotal = 400,
                Ids = { "a", "b" }
            };
            State.RobotResponses["UploadDataFromPath"] = response;
            var metadata = new UploadMetadata { ComponentName = "camera", Tags = { "tag1" } };
            var extra = new Struct { Fields = { ["key"] = Value.ForNumber(1) } };
            await using var client = Connect();

            var result = await client.UploadDataFromPathAsync("/data", metadata, extra);

            var request = Request<UploadDataFromPathRequest>("UploadDataFromPath");
            Assert.That(request.Path, Is.EqualTo("/data"));
            Assert.That(request.UploadMetadata, Is.EqualTo(metadata));
            Assert.That(request.Extra, Is.EqualTo(extra));
            Assert.That(result, Is.EqualTo(response));
        }

        [Test]
        public async Task StopAllSendsExtraParametersKeyedByResourceName()
        {
            var motor = new ViamResourceName(new SubType("rdk", "component", "motor"), "m1");
            var arm = new ViamResourceName(new SubType("rdk", "component", "arm"), "a1");
            var motorParams = new Struct { Fields = { ["force"] = Value.ForBool(true) } };
            var armParams = new Struct { Fields = { ["speed"] = Value.ForNumber(2) } };
            await using var client = Connect();

            await client.StopAllAsync(new Dictionary<ViamResourceName, Struct>
            {
                [motor] = motorParams,
                [arm] = armParams
            });

            var request = Request<StopAllRequest>("StopAll");
            Assert.That(request.Extra, Is.EquivalentTo(new[]
            {
                new StopExtraParameters { Name = motor.ToResourceName(), Params = motorParams },
                new StopExtraParameters { Name = arm.ToResourceName(), Params = armParams }
            }));
        }

        [Test]
        public async Task LogSendsASingleEntry()
        {
            await using var client = Connect();

            await client.LogAsync("my-logger", "error", Time1, "something failed", "at Foo()");

            var request = Request<LogRequest>("Log");
            Assert.That(request.Logs, Is.EqualTo(new[]
            {
                new LogEntry
                {
                    LoggerName = "my-logger",
                    Level = "error",
                    Time = Timestamp.FromDateTimeOffset(Time1),
                    Message = "something failed",
                    Stack = "at Foo()"
                }
            }));
        }

        [Test]
        public async Task LogSendsAnEmptyStackWhenThereIsNone()
        {
            await using var client = Connect();

            await client.LogAsync("my-logger", "info", Time1, "hello");

            Assert.That(Request<LogRequest>("Log").Logs.Single().Stack, Is.Empty);
        }
    }
}
