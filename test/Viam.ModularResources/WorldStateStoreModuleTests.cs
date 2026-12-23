using System.Runtime.CompilerServices;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Viam.Api.Resources;
using Viam.App.V1;
using Viam.Common.V1;
using Viam.Core.Resources;
using Viam.Core.Resources.Services.WorldStateStoreService;
using Viam.Service.Worldstatestore.V1;
using Model = Viam.Api.Resources.Model;

namespace Viam.ModularResources.Test
{
    /// <summary>
    /// Calls a world state store service served by a real module host over gRPC.
    /// </summary>
    public class WorldStateStoreModuleTests
    {
        private UnixSocketModuleHost Host { get; set; } = null!;

        [OneTimeSetUp]
        public async Task StartModule() =>
            Host = await UnixSocketModuleHost.Start(
                b => b.RegisterResource<IWorldStateStoreService, FakeWorldStateStore>(),
                new ComponentConfig
                {
                    Api = "rdk:service:world_state_store",
                    Model = "test:world_state_store:fake",
                    Name = "w1",
                    Attributes = new Struct()
                });

        [OneTimeTearDown]
        public async Task StopModule() => await Host.DisposeAsync();

        private WorldStateStoreServiceClient Client(string name = "w1") =>
            new(new ViamResourceName(WorldStateStoreServiceClient.SubType, name), Host.Channel,
                NullLogger<WorldStateStoreServiceClient>.Instance);

        [Test]
        public async Task ServesGetStatusAndDoCommand()
        {
            var status = await Client().GetStatus();
            Assert.That(status.Fields["ready"].BoolValue, Is.True);

            var result = await Client().DoCommand(new Struct { Fields = { ["ping"] = Value.ForBool(true) } });
            Assert.That(result!.Fields["pong"].BoolValue, Is.True);
        }

        [Test]
        public async Task ServesListUUIDsAndGetTransform()
        {
            var uuids = await Client().ListUUIDs();
            Assert.That(uuids, Has.Length.EqualTo(2));

            var transform = await Client().GetTransform(uuids[1]);
            Assert.That(transform.ReferenceFrame, Is.EqualTo("frame-2"));
            Assert.That(transform.Uuid, Is.EqualTo(uuids[1]));
        }

        [Test]
        public async Task StreamsTransformChanges()
        {
            var changes = new List<StreamTransformChangesResponse>();
            await foreach (var change in Client().StreamTransformChanges())
            {
                changes.Add(change);
            }

            Assert.That(changes.Select(c => c.ChangeType),
                Is.EqualTo(new[] { TransformChangeType.Added, TransformChangeType.Updated, TransformChangeType.Removed }));
            Assert.That(changes[1].UpdatedFields.Paths, Is.EqualTo(new[] { "pose_in_observer_frame" }));
        }

        [Test]
        public async Task CancellingTheStreamStopsIt()
        {
            using var cts = new CancellationTokenSource();
            var received = 0;
            var ex = Assert.CatchAsync(async () =>
            {
                await foreach (var _ in Client().StreamTransformChanges(Struct.Parser.ParseJson("{\"forever\": true}"),
                                   cancellationToken: cts.Token))
                {
                    if (++received == 2)
                        await cts.CancelAsync();
                }
            });

            Assert.That(ex, Is.InstanceOf<OperationCanceledException>().Or.InstanceOf<RpcException>());
            Assert.That(received, Is.EqualTo(2));
        }

        [Test]
        public void StreamErrorsReachTheClient()
        {
            var ex = Assert.ThrowsAsync<RpcException>(async () =>
            {
                await foreach (var _ in Client().StreamTransformChanges(Struct.Parser.ParseJson("{\"fail\": true}")))
                {
                }
            });
            Assert.That(ex!.StatusCode, Is.EqualTo(StatusCode.Unimplemented));
        }

        [Test]
        public void UnknownResourceIsNotFound()
        {
            var ex = Assert.ThrowsAsync<RpcException>(async () => await Client("missing").ListUUIDs());
            Assert.That(ex!.StatusCode, Is.EqualTo(StatusCode.NotFound));
        }
    }

    internal sealed class FakeWorldStateStore(ViamResourceName resourceName) : IWorldStateStoreService,
        IModularResourceService, IAsyncReconfigurable
    {
        private static readonly ByteString[] Uuids = [ByteString.CopyFromUtf8("one"), ByteString.CopyFromUtf8("two")];

        public static Model Model { get; } = new("test", "world_state_store", "fake");
        public static SubType SubType { get; } = WorldStateStoreServiceClient.SubType;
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

        public Task<ByteString[]> ListUUIDs(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => Task.FromResult(Uuids);

        public Task<Transform> GetTransform(ByteString uuid, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new Transform
            {
                ReferenceFrame = $"frame-{Array.IndexOf(Uuids, uuid) + 1}",
                Uuid = uuid
            });

        public async IAsyncEnumerable<StreamTransformChangesResponse> StreamTransformChanges(Struct? extra = null,
            TimeSpan? timeout = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            if (extra?.Fields.ContainsKey("fail") == true)
                throw new NotImplementedException("streaming is not implemented");

            var forever = extra?.Fields.ContainsKey("forever") == true;
            var transform = new Transform { ReferenceFrame = "frame-1", Uuid = Uuids[0] };
            yield return new StreamTransformChangesResponse
            {
                ChangeType = TransformChangeType.Added,
                Transform = transform
            };
            yield return new StreamTransformChangesResponse
            {
                ChangeType = TransformChangeType.Updated,
                Transform = transform,
                UpdatedFields = new FieldMask { Paths = { "pose_in_observer_frame" } }
            };

            while (forever)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(20), cancellationToken);
                yield return new StreamTransformChangesResponse
                {
                    ChangeType = TransformChangeType.Updated,
                    Transform = transform
                };
            }

            yield return new StreamTransformChangesResponse
            {
                ChangeType = TransformChangeType.Removed,
                Transform = transform
            };
        }
    }
}
