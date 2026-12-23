using Google.Protobuf.WellKnownTypes;
using Viam.Api.Resources;
using Viam.Common.V1;
using Viam.Core.Resources.Components.Button;
using Viam.Core.Resources.Components.PoseTracker;
using Viam.Core.Resources.Components.Switch;
using Model = Viam.Api.Resources.Model;

namespace Viam.ModularResources.Test.Components
{
    public class ButtonTests
    {
        private static ButtonClient Client() =>
            ComponentModuleFixture.Client<ButtonClient>(ButtonClient.SubType, (n, c, l) => new(n, c, l));

        [Test]
        public async Task Push()
        {
            var before = FakeButton.Pushes;
            await Client().Push();
            await Client().Push(new Struct { Fields = { ["hard"] = Value.ForBool(true) } });
            Assert.That(FakeButton.Pushes, Is.EqualTo(before + 2));
            Assert.That(FakeButton.LastExtra!.Fields["hard"].BoolValue, Is.True);
        }

        [Test]
        public Task DoCommandAndGetStatus() =>
            ComponentModuleFixture.AssertDoCommandAndGetStatus(Client(), nameof(FakeButton));
    }

    public class SwitchTests
    {
        private static SwitchClient Client() =>
            ComponentModuleFixture.Client<SwitchClient>(SwitchClient.SubType, (n, c, l) => new(n, c, l));

        [Test]
        public async Task SetAndGetPosition()
        {
            await Client().SetPosition(2);
            Assert.That(await Client().GetPosition(), Is.EqualTo(2));
            await Client().SetPosition(0);
            Assert.That(await Client().GetPosition(), Is.EqualTo(0));
        }

        [Test]
        public async Task GetNumberOfPositions()
        {
            var (count, labels) = await Client().GetNumberOfPositions();
            Assert.That(count, Is.EqualTo(3));
            Assert.That(labels, Is.EqualTo(new[] { "off", "low", "high" }));
        }

        [Test]
        public Task DoCommandAndGetStatus() =>
            ComponentModuleFixture.AssertDoCommandAndGetStatus(Client(), nameof(FakeSwitch));
    }

    public class PoseTrackerTests
    {
        private static PoseTrackerClient Client() =>
            ComponentModuleFixture.Client<PoseTrackerClient>(PoseTrackerClient.SubType, (n, c, l) => new(n, c, l));

        [Test]
        public async Task GetPoses()
        {
            var all = await Client().GetPoses();
            Assert.That(all.Keys, Is.EquivalentTo(new[] { "hand", "head" }));
            Assert.That(all["head"].Pose.Z, Is.EqualTo(2));
            Assert.That(all["head"].ReferenceFrame, Is.EqualTo("world"));

            var some = await Client().GetPoses(["hand"]);
            Assert.That(some.Keys, Is.EqualTo(new[] { "hand" }));
            Assert.That(some["hand"].Pose.Z, Is.EqualTo(1));
        }

        [Test]
        public async Task GetGeometries() =>
            Assert.That((await Client().GetGeometries()).Single().Label, Is.EqualTo("pose_tracker"));

        [Test]
        public Task DoCommandAndGetStatus() =>
            ComponentModuleFixture.AssertDoCommandAndGetStatus(Client(), nameof(FakePoseTracker));
    }

    internal sealed class FakeButton(ViamResourceName resourceName)
        : FakeComponent(resourceName), IButton, IModularResourceService
    {
        public static Model Model { get; } = new("test", "button", "fake");
        public static SubType SubType { get; } = ButtonClient.SubType;

        public static int Pushes { get; private set; }
        public static Struct? LastExtra { get; private set; }

        public ValueTask Push(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            Pushes++;
            LastExtra = extra;
            return ValueTask.CompletedTask;
        }
    }

    internal sealed class FakeSwitch(ViamResourceName resourceName)
        : FakeComponent(resourceName), ISwitch, IModularResourceService
    {
        public static Model Model { get; } = new("test", "switch", "fake");
        public static SubType SubType { get; } = SwitchClient.SubType;

        private uint _position;

        public ValueTask<uint> GetPosition(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.FromResult(_position);

        public ValueTask SetPosition(uint position, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            _position = position;
            return ValueTask.CompletedTask;
        }

        public ValueTask<(uint NumberOfPositions, string[] Labels)> GetNumberOfPositions(Struct? extra = null,
            TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<(uint, string[])>((3, ["off", "low", "high"]));
    }

    internal sealed class FakePoseTracker(ViamResourceName resourceName)
        : FakeComponent(resourceName), IPoseTracker, IModularResourceService
    {
        public static Model Model { get; } = new("test", "pose_tracker", "fake");
        public static SubType SubType { get; } = PoseTrackerClient.SubType;

        private static readonly Dictionary<string, PoseInFrame> Poses = new()
        {
            ["hand"] = new PoseInFrame { ReferenceFrame = "world", Pose = new Pose { Z = 1 } },
            ["head"] = new PoseInFrame { ReferenceFrame = "world", Pose = new Pose { Z = 2 } },
        };

        public ValueTask<IDictionary<string, PoseInFrame>> GetPoses(string[]? bodyNames = null, Struct? extra = null,
            TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<IDictionary<string, PoseInFrame>>(bodyNames is null or { Length: 0 }
                ? Poses
                : Poses.Where(kv => bodyNames.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value));

        public ValueTask<Geometry[]> GetGeometries(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.FromResult(Geometries("pose_tracker"));
    }
}
