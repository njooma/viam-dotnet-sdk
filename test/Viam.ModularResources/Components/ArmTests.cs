using System.Runtime.CompilerServices;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Viam.Api.Resources;
using Viam.Common.V1;
using Viam.Component.Arm.V1;
using Viam.Core.Resources.Components;
using Viam.Core.Resources.Components.Arm;
using Model = Viam.Api.Resources.Model;

namespace Viam.ModularResources.Test.Components
{
    public class ArmTests
    {
        private static IArmClient Client() =>
            ComponentModuleFixture.Client<ArmClient>(ArmClient.SubType, (n, c, l) => new(n, c, l));

        private static TrajectoryPoint Point(double seconds, params double[] positions) => new()
        {
            Time = Duration.FromTimeSpan(TimeSpan.FromSeconds(seconds)),
            Positions = new JointPositions { Values = { positions } }
        };

        [Test]
        public async Task MoveToJointPositions()
        {
            await Client().MoveToJointPositions(new JointPositions { Values = { 1, 2, 3 } });
            Assert.That(FakeArm.Joints, Is.EqualTo(new double[] { 1, 2, 3 }));
            Assert.That((await Client().GetJointPositions()).Values, Is.EqualTo(new double[] { 1, 2, 3 }));
        }

        [Test]
        public async Task MoveThroughJointPositions()
        {
            await Client().MoveThroughJointPositions(
                [new JointPositions { Values = { 1 } }, new JointPositions { Values = { 2 } }],
                new MoveOptions { MaxVelDegsPerSec = 15 });
            Assert.That(FakeArm.Waypoints, Is.EqualTo(new double[] { 1, 2 }));
            Assert.That(FakeArm.Options!.MaxVelDegsPerSec, Is.EqualTo(15));
            Assert.That(FakeArm.Options.HasMaxAccDegsPerSec2, Is.False);

            await Client().MoveThroughJointPositions([]);
            Assert.That(FakeArm.Waypoints, Is.Empty);
            Assert.That(FakeArm.Options, Is.Null);
        }

        [Test]
        public async Task MoveThroughJointPositionsStreamedSendsBatchesAndYieldsUpdates()
        {
            var updates = 0;
            await foreach (var _ in Client().MoveThroughJointPositionsStreamed(Batches(),
                               new Struct { Fields = { ["speed"] = Value.ForString("slow") } }))
                updates++;

            // The fake acknowledges each batch; the empty batch never reaches it.
            Assert.That(updates, Is.EqualTo(2));
            Assert.That(FakeArm.StreamedPoints, Is.EqualTo(new double[] { 0, 1, 2 }));
            Assert.That(FakeArm.StreamedExtra!.Fields["speed"].StringValue, Is.EqualTo("slow"));

            static async IAsyncEnumerable<IReadOnlyList<TrajectoryPoint>> Batches()
            {
                yield return [Point(0, 0), Point(1, 1)];
                await Task.Yield();
                yield return [];
                yield return [Point(2, 2)];
            }
        }

        [Test]
        public void MoveThroughJointPositionsStreamedRejectsAnInvalidTrajectory()
        {
            var ex = Assert.ThrowsAsync<RpcException>(async () =>
            {
                await foreach (var _ in Client().MoveThroughJointPositionsStreamed(Batches()))
                {
                }
            });
            Assert.That(ex!.StatusCode, Is.EqualTo(StatusCode.InvalidArgument));
            Assert.That(ex.Status.Detail, Does.Contain("strictly increase"));

            static async IAsyncEnumerable<IReadOnlyList<TrajectoryPoint>> Batches()
            {
                yield return [Point(0, 0), Point(1, 1)];
                await Task.Yield();
                yield return [Point(1, 2)];
            }
        }

        [Test]
        public void MoveThroughJointPositionsStreamedSurfacesTheCallersOwnFailure()
        {
            var ex = Assert.ThrowsAsync<InvalidOperationException>(async () =>
            {
                await foreach (var _ in Client().MoveThroughJointPositionsStreamed(Batches()))
                {
                }
            });
            Assert.That(ex!.Message, Is.EqualTo("planner failed"));

            static async IAsyncEnumerable<IReadOnlyList<TrajectoryPoint>> Batches()
            {
                yield return [Point(0, 0)];
                await Task.Delay(50);
                throw new InvalidOperationException("planner failed");
            }
        }

        [Test]
        public async Task GetKinematicsAndModel()
        {
            var kinematics = await Client().GetKinematics(includeCollisionMeshes: true);
            Assert.That(kinematics.Format, Is.EqualTo(KinematicsFileFormat.Urdf));
            Assert.That(kinematics.KinematicsData.ToStringUtf8(), Is.EqualTo("<robot/>"));
            Assert.That(kinematics.MeshesByUrdfFilepath["base.stl"].ContentType, Is.EqualTo("stl"));
            Assert.That(kinematics.Model!.Name, Is.EqualTo("collision=True visual=False"));

            var model = await Client().GetKinematicModel(includeVisualMeshes: true);
            Assert.That(model.Name, Is.EqualTo("collision=False visual=True"));
        }

        [Test]
        public async Task Get3DModels()
        {
            var models = await Client().Get3DModels();
            Assert.That(models["shoulder"].ContentType, Is.EqualTo("ply"));
            Assert.That(models["shoulder"].Mesh_.ToByteArray(), Is.EqualTo(new byte[] { 9 }));
        }

        [Test]
        public async Task ManualMode()
        {
            await Client().SetManualMode(true, enabledFor: 30);
            Assert.That(FakeArm.ManualModeFor, Is.EqualTo(30));
            Assert.That(await Client().GetManualMode(), Is.True);
            await Client().SetManualMode(false);
            Assert.That(await Client().GetManualMode(), Is.False);
        }

        [Test]
        public async Task GetProperties()
        {
            var (manualMode, cartesianCommands) = await Client().GetProperties();
            Assert.That(manualMode, Is.True);
            Assert.That(cartesianCommands, Is.False);
        }
    }

    internal sealed class FakeArm(ViamResourceName resourceName)
        : FakeComponent(resourceName), IArm, IModularResourceService
    {
        public static Model Model { get; } = new("test", "arm", "fake");
        public static SubType SubType { get; } = ArmClient.SubType;

        public static double[] Joints { get; private set; } = [];
        public static double[] Waypoints { get; private set; } = [];
        public static MoveOptions? Options { get; private set; }
        public static double[] StreamedPoints { get; private set; } = [];
        public static Struct? StreamedExtra { get; private set; }
        public static int ManualModeFor { get; private set; }
        private static bool _manualMode;

        public ValueTask<Pose> GetEndPosition(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.FromResult(new Pose());

        public ValueTask MoveToPosition(Pose pose, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public ValueTask MoveToJointPositions(JointPositions jointPositions, Struct? extra = null,
            TimeSpan? timeout = null, CancellationToken cancellationToken = default)
        {
            Joints = jointPositions.Values.ToArray();
            return ValueTask.CompletedTask;
        }

        public ValueTask MoveThroughJointPositions(JointPositions[] positions, MoveOptions? options = null,
            Struct? extra = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
        {
            Waypoints = positions.SelectMany(p => p.Values).ToArray();
            Options = options;
            return ValueTask.CompletedTask;
        }

        public async IAsyncEnumerable<MoveThroughJointPositionsStreamedResponse> MoveThroughJointPositionsStreamed(
            IAsyncEnumerable<IReadOnlyList<TrajectoryPoint>> batches, Struct? extra = null, TimeSpan? timeout = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            StreamedExtra = extra;
            var points = new List<double>();
            await foreach (var batch in batches.WithCancellation(cancellationToken))
            {
                points.AddRange(batch.SelectMany(p => p.Positions.Values));
                StreamedPoints = points.ToArray();
                yield return new MoveThroughJointPositionsStreamedResponse
                {
                    Ack = new MoveThroughJointPositionsStreamedResponse.Types.BatchAck()
                };
            }
        }

        public ValueTask<JointPositions> GetJointPositions(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(new JointPositions { Values = { Joints } });

        public ValueTask Stop(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public ValueTask<bool> IsMoving(TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(false);

        public ValueTask<Kinematics> GetKinematics(bool includeCollisionMeshes = false, bool includeVisualMeshes = false,
            Struct? extra = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(new Kinematics(KinematicsFileFormat.Urdf, ByteString.CopyFromUtf8("<robot/>"),
                new Dictionary<string, Mesh> { ["base.stl"] = new() { ContentType = "stl" } },
                new KinematicModel { Name = $"collision={includeCollisionMeshes} visual={includeVisualMeshes}" }));

        public ValueTask<Geometry[]> GetGeometries(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.FromResult(Geometries("arm"));

        public ValueTask<IDictionary<string, Mesh>> Get3DModels(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<IDictionary<string, Mesh>>(new Dictionary<string, Mesh>
            {
                ["shoulder"] = new() { ContentType = "ply", Mesh_ = ByteString.CopyFrom(9) }
            });

        public ValueTask SetManualMode(bool manualMode, int enabledFor = 0, Struct? extra = null,
            TimeSpan? timeout = null, CancellationToken cancellationToken = default)
        {
            _manualMode = manualMode;
            ManualModeFor = enabledFor;
            return ValueTask.CompletedTask;
        }

        public ValueTask<bool> GetManualMode(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.FromResult(_manualMode);

        public ValueTask<(bool SupportsManualMode, bool SupportsCartesianCommands)> GetProperties(
            Struct? extra = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult((true, false));
    }
}
