using Google.Protobuf;
using Google.Protobuf.Collections;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Viam.Api.Resources;
using Viam.Common.V1;
using Viam.Core.Resources.Components;
using Viam.Core.Resources.Components.Gantry;
using Viam.Core.Resources.Components.Gripper;
using Viam.Core.Resources.Components.Motor;
using Viam.Core.Resources.Components.Sensor;
using Model = Viam.Api.Resources.Model;

namespace Viam.ModularResources.Test.Components
{
    public class GantryTests
    {
        private static IGantryClient Client() =>
            ComponentModuleFixture.Client<GantryClient>(GantryClient.SubType, (n, c, l) => new(n, c, l));

        [Test]
        public async Task GetKinematics()
        {
            var kinematics = await Client().GetKinematics();
            Assert.That(kinematics.Format, Is.EqualTo(KinematicsFileFormat.Sva));
            Assert.That(kinematics.KinematicsData.ToStringUtf8(), Is.EqualTo("{}"));
            Assert.That(kinematics.MeshesByUrdfFilepath, Is.Empty);
            Assert.That(kinematics.Model, Is.Null);

            // The gantry sent only a file, so there is no model to return.
            var ex = Assert.ThrowsAsync<NotSupportedException>(async () => await Client().GetKinematicModel());
            Assert.That(ex!.Message, Does.Contain(ComponentModuleFixture.ResourceName));
        }
    }

    public class GripperTests
    {
        private static IGripperClient Client() =>
            ComponentModuleFixture.Client<GripperClient>(GripperClient.SubType, (n, c, l) => new(n, c, l));

        [Test]
        public async Task GrabReportsWhetherItGrabbedSomething()
        {
            FakeGripper.WillGrab = true;
            Assert.That(await Client().Grab(), Is.True);
            FakeGripper.WillGrab = false;
            Assert.That(await Client().Grab(), Is.False);
        }

        [Test]
        public async Task IsHoldingSomething()
        {
            var (holding, meta) = await Client().IsHoldingSomething();
            Assert.That(holding, Is.True);
            Assert.That(meta!.Fields["confidence"].NumberValue, Is.EqualTo(0.9));
        }

        [Test]
        public async Task GoToAndGetInputs()
        {
            await Client().GoToInputs([10, 20]);
            Assert.That(await Client().GetCurrentInputs(), Is.EqualTo(new double[] { 10, 20 }));
        }

        [Test]
        public async Task GetGeometries() =>
            Assert.That((await Client().GetGeometries()).Single().Label, Is.EqualTo("gripper"));

        [Test]
        public async Task GetKinematicsAndModel()
        {
            var kinematics = await Client().GetKinematics();
            Assert.That(kinematics.Model!.Name, Is.EqualTo("jaws"));
            Assert.That((await Client().GetKinematicModel()).Name, Is.EqualTo("jaws"));
        }
    }

    public class MotorTests
    {
        private static IMotorClient Client() =>
            ComponentModuleFixture.Client<MotorClient>(MotorClient.SubType, (n, c, l) => new(n, c, l));

        [Test]
        public async Task SetRPM()
        {
            await Client().SetRPM(-42.5);
            Assert.That(FakeMotor.Rpm, Is.EqualTo(-42.5));
        }
    }

    public class SensorTests
    {
        private static ISensorClient Client() =>
            ComponentModuleFixture.Client<SensorClient>(SensorClient.SubType, (n, c, l) => new(n, c, l));

        [Test]
        public async Task GetGeometries() =>
            Assert.That((await Client().GetGeometries()).Single().Label, Is.EqualTo("sensor"));
    }

    /// <summary>
    /// A gantry that doesn't override GetKinematics' default, apart from returning a file without a model.
    /// </summary>
    internal sealed class FakeGantry(ViamResourceName resourceName)
        : FakeComponent(resourceName), IGantry, IModularResourceService
    {
        public static Model Model { get; } = new("test", "gantry", "fake");
        public static SubType SubType { get; } = GantryClient.SubType;

        public ValueTask<double[]> GetPosition(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.FromResult(Array.Empty<double>());

        public ValueTask MoveToPosition(double[] positions, double[] speeds, Struct? extra = null,
            TimeSpan? timeout = null, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public ValueTask Home(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public ValueTask<double[]> GetLengths(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.FromResult(Array.Empty<double>());

        public ValueTask Stop(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public ValueTask<bool> IsMoving(TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(false);

        public ValueTask<Kinematics> GetKinematics(bool includeCollisionMeshes = false, bool includeVisualMeshes = false,
            Struct? extra = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(new Kinematics(KinematicsFileFormat.Sva, ByteString.CopyFromUtf8("{}")));

        public ValueTask<Geometry[]> GetGeometries(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.FromResult(Geometries("gantry"));
    }

    internal sealed class FakeGripper(ViamResourceName resourceName)
        : FakeComponent(resourceName), IGripper, IModularResourceService
    {
        public static Model Model { get; } = new("test", "gripper", "fake");
        public static SubType SubType { get; } = GripperClient.SubType;

        public static bool WillGrab { get; set; }
        private double[] _inputs = [];

        public ValueTask Open(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public ValueTask<bool> Grab(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.FromResult(WillGrab);

        public ValueTask<(bool IsHoldingSomething, Struct? Meta)> IsHoldingSomething(Struct? extra = null,
            TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<(bool, Struct?)>((true,
                new Struct { Fields = { ["confidence"] = Value.ForNumber(0.9) } }));

        public ValueTask Stop(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public ValueTask<bool> IsMoving(TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(false);

        public ValueTask<double[]> GetCurrentInputs(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.FromResult(_inputs);

        public ValueTask GoToInputs(double[] values, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            _inputs = values;
            return ValueTask.CompletedTask;
        }

        public ValueTask<Kinematics> GetKinematics(bool includeCollisionMeshes = false, bool includeVisualMeshes = false,
            Struct? extra = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(new Kinematics(KinematicsFileFormat.Unspecified, ByteString.Empty,
                new Dictionary<string, Mesh>(), new KinematicModel { Name = "jaws" }));

        public ValueTask<Geometry[]> GetGeometries(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.FromResult(Geometries("gripper"));
    }

    internal sealed class FakeMotor(ViamResourceName resourceName)
        : FakeComponent(resourceName), IMotor, IModularResourceService
    {
        public static Model Model { get; } = new("test", "motor", "fake");
        public static SubType SubType { get; } = MotorClient.SubType;

        public static double Rpm { get; private set; }

        public ValueTask SetPower(double power, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public ValueTask GoFor(double rpm, double revolutions, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public ValueTask GoTo(double rpm, double positionRevolutions, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public ValueTask SetRPM(double rpm, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            Rpm = rpm;
            return ValueTask.CompletedTask;
        }

        public ValueTask ResetZeroPosition(double offset, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public ValueTask<double> GetPosition(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.FromResult(0d);

        public ValueTask Stop(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public ValueTask<(bool IsOn, double PowerPct)> IsPowered(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.FromResult((false, 0d));

        public ValueTask<bool> IsMoving(TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(false);

        public ValueTask<MotorClient.Properties> GetProperties(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public ValueTask<Geometry[]> GetGeometries(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.FromResult(Geometries("motor"));
    }

    internal sealed class FakeSensor(ViamResourceName resourceName)
        : FakeComponent(resourceName), ISensor, IModularResourceService
    {
        public static Model Model { get; } = new("test", "sensor", "fake");
        public static SubType SubType { get; } = SensorClient.SubType;

        public ValueTask<MapField<string, Value>> GetReadings(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.FromResult(new MapField<string, Value>());

        public ValueTask<Geometry[]> GetGeometries(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.FromResult(Geometries("sensor"));
    }
}
