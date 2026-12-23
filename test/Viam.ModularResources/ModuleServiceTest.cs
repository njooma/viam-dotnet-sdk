using Google.Protobuf.Collections;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Microsoft.Extensions.DependencyInjection;
using Viam.Api.Resources;
using Viam.App.V1;
using Viam.Core;
using Viam.Core.Resources;
using Viam.Core.Resources.Components.Motor;
using Viam.Core.Resources.Components.Sensor;
using Viam.Module.V1;
using Model = Viam.Api.Resources.Model;
using ModuleService = Viam.ModularResources.GrpcServices.ModuleService;

namespace Viam.ModularResources.Test
{
    public class ModuleServiceTest
    {
        private ServiceProvider _services = null!;
        private ModuleService _module = null!;

        // Owned (and disposed) by the service provider.
        private ResourceManager Manager => _services.GetRequiredService<ResourceManager>();

        [SetUp]
        public void SetUp()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<ResourceManager>();
            services.AddSingleton<IMachineClientAccessor, MachineClientAccessor>();
            services.AddSingleton<ModuleService>();
            _services = services.BuildServiceProvider();
            Manager.RegisterType<ISensor, SampleSensor>();
            Manager.RegisterType<IMotor, SampleMotor>();
            _module = _services.GetRequiredService<ModuleService>();
        }

        [TearDown]
        public async Task TearDown() => await _services.DisposeAsync();

        private static ComponentConfig Config(string api, string model, string name, Struct? attributes = null) =>
            new() { Api = api, Model = model, Name = name, Attributes = attributes ?? new Struct() };

        [Test]
        public async Task AddsAndReconfiguresResource()
        {
            await _module.AddResource(new AddResourceRequest { Config = Config("rdk:component:sensor", "test:sensor:sample", "s1") }, null!);

            var resource = (SampleSensor)Manager.GetRequiredResource(new ViamResourceName(SubType.Sensor, "s1"));
            Assert.That(resource.ReconfigureCount, Is.EqualTo(1));

            await _module.ReconfigureResource(new ReconfigureResourceRequest { Config = Config("rdk:component:sensor", "test:sensor:sample", "s1") }, null!);
            Assert.That(resource.ReconfigureCount, Is.EqualTo(2));
        }

        [Test]
        public async Task ResourcesWithTheSameNameInDifferentApisDoNotCollide()
        {
            await _module.AddResource(new AddResourceRequest { Config = Config("rdk:component:sensor", "test:sensor:sample", "foo") }, null!);
            await _module.AddResource(new AddResourceRequest { Config = Config("rdk:component:motor", "test:motor:sample", "foo") }, null!);

            Assert.That(Manager.GetResource(new ViamResourceName(SubType.Sensor, "foo")), Is.InstanceOf<SampleSensor>());
            Assert.That(Manager.GetResource(new ViamResourceName(SubType.Motor, "foo")), Is.InstanceOf<SampleMotor>());

            await _module.RemoveResource(new RemoveResourceRequest { Name = "rdk:component:sensor/foo" }, null!);
            Assert.That(Manager.GetResource(new ViamResourceName(SubType.Sensor, "foo")), Is.Null);
            Assert.That(Manager.GetResource(new ViamResourceName(SubType.Motor, "foo")), Is.Not.Null);
        }

        [Test]
        public void ResolvesResourcesPerService()
        {
            Manager.CreateResource(new ViamResourceName(SubType.Sensor, "foo"), SampleSensor.Model);
            Manager.CreateResource(new ViamResourceName(SubType.Motor, "foo"), SampleMotor.Model);

            Assert.That(Manager.TryResolveForService("viam.component.sensor.v1.SensorService", "foo", out var sensor), Is.True);
            Assert.That(sensor, Is.InstanceOf<SampleSensor>());
            Assert.That(Manager.TryResolveForService("viam.component.motor.v1.MotorService", "rdk:component:motor/foo", out var motor), Is.True);
            Assert.That(motor, Is.InstanceOf<SampleMotor>());
            Assert.That(Manager.TryResolveForService("viam.component.motor.v1.MotorService", "missing", out var missing), Is.True);
            Assert.That(missing, Is.Null);
            Assert.That(Manager.TryResolveForService("viam.module.v1.ModuleService", "foo", out _), Is.False);
        }

        [Test]
        public async Task ValidateConfigUsesStaticValidatorWithoutCreatingResource()
        {
            var attributes = new Struct { Fields = { ["motor"] = Value.ForString("m1") } };
            var response = await _module.ValidateConfig(new ValidateConfigRequest
            {
                Config = Config("rdk:component:sensor", "test:sensor:sample", "s1", attributes)
            }, null!);

            Assert.That(response.Dependencies, Is.EqualTo(new[] { "m1" }));
            Assert.That(Manager.Resources, Is.Empty);
        }

        [Test]
        public void ValidateConfigPropagatesValidationErrors()
        {
            Assert.ThrowsAsync<ValidationException>(() => _module.ValidateConfig(new ValidateConfigRequest
            {
                Config = Config("rdk:component:sensor", "test:sensor:sample", "s1",
                    new Struct { Fields = { ["invalid"] = Value.ForBool(true) } })
            }, null!));
        }

        [Test]
        public void UnknownModelIsReported()
        {
            var ex = Assert.ThrowsAsync<ResourceCreatorRegistrationNotFoundException>(() => _module.AddResource(
                new AddResourceRequest { Config = Config("rdk:component:sensor", "test:sensor:nope", "s1") }, null!));
            Assert.That(ex!.Message, Does.Contain("test:sensor:nope"));
        }

        [Test]
        public void MalformedApiIsInvalidArgument()
        {
            var ex = Assert.ThrowsAsync<RpcException>(() => _module.AddResource(
                new AddResourceRequest { Config = Config("sensor", "test:sensor:sample", "s1") }, null!));
            Assert.That(ex!.StatusCode, Is.EqualTo(StatusCode.InvalidArgument));
        }

        [Test]
        public async Task FailedAddDoesNotLeaveResourceBehind()
        {
            Assert.ThrowsAsync<ValidationException>(() => _module.AddResource(new AddResourceRequest
            {
                Config = Config("rdk:component:sensor", "test:sensor:sample", "s1",
                    new Struct { Fields = { ["fail_reconfigure"] = Value.ForBool(true) } })
            }, null!));

            Assert.That(Manager.Resources, Is.Empty);
            await _module.AddResource(new AddResourceRequest { Config = Config("rdk:component:sensor", "test:sensor:sample", "s1") }, null!);
            Assert.That(Manager.Resources, Has.Count.EqualTo(1));
        }

        [Test]
        public async Task AddingAnExistingResourceFails()
        {
            await _module.AddResource(new AddResourceRequest { Config = Config("rdk:component:sensor", "test:sensor:sample", "s1") }, null!);
            var ex = Assert.ThrowsAsync<RpcException>(() => _module.AddResource(
                new AddResourceRequest { Config = Config("rdk:component:sensor", "test:sensor:sample", "s1") }, null!));
            Assert.That(ex!.StatusCode, Is.EqualTo(StatusCode.AlreadyExists));
        }

        [Test]
        public void DuplicateModelRegistrationFails()
        {
            Assert.Throws<InvalidOperationException>(() => Manager.RegisterType<ISensor, SampleSensor>());
        }
    }

    internal sealed class SampleSensor(ViamResourceName resourceName) : ISensor, IModularResourceService, IAsyncReconfigurable
    {
        public static Model Model { get; } = new("test", "sensor", "sample");
        public static SubType SubType { get; } = SensorClient.SubType;
        public ViamResourceName ResourceName { get; } = resourceName;
        public int ReconfigureCount { get; private set; }

        public static string[] ValidateConfig(ComponentConfig config)
        {
            if (config.Attributes.Fields.ContainsKey("invalid"))
                throw new ValidationException("invalid", "not allowed");
            return config.Attributes.Fields.TryGetValue("motor", out var motor) ? [motor.StringValue] : [];
        }

        public ValueTask Reconfigure(ComponentConfig config, Dependencies dependencies)
        {
            if (config.Attributes.Fields.ContainsKey("fail_reconfigure"))
                throw new ValidationException("fail_reconfigure", "requested");
            ReconfigureCount++;
            return ValueTask.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        public ValueTask<Struct?> DoCommand(Struct command, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.FromResult<Struct?>(null);

        public ValueTask<MapField<string, Value>> GetReadings(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.FromResult(new MapField<string, Value>());

    }

    internal sealed class SampleMotor(ViamResourceName resourceName)
        : ModularResource<SampleMotor>(Microsoft.Extensions.Logging.Abstractions.NullLogger<SampleMotor>.Instance, resourceName),
            IMotor, IModularResourceService
    {
        public static Model Model { get; } = new("test", "motor", "sample");
        public static SubType SubType { get; } = MotorClient.SubType;

        public ValueTask SetPower(double power, Struct? extra = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
        public ValueTask GoFor(double rpm, double revolutions, Struct? extra = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
        public ValueTask GoTo(double rpm, double positionRevolutions, Struct? extra = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
        public ValueTask SetRPM(double rpm, Struct? extra = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
        public ValueTask ResetZeroPosition(double offset, Struct? extra = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
        public ValueTask<double> GetPosition(Struct? extra = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default) => ValueTask.FromResult(0d);
        public ValueTask<MotorClient.Properties> GetProperties(Struct? extra = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public ValueTask<Viam.Common.V1.Geometry[]> GetGeometries(Struct? extra = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default) => ValueTask.FromResult(Array.Empty<Viam.Common.V1.Geometry>());
        public ValueTask Stop(Struct? extra = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
        public ValueTask<(bool IsOn, double PowerPct)> IsPowered(Struct? extra = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default) => ValueTask.FromResult((false, 0d));
        public ValueTask<bool> IsMoving(TimeSpan? timeout = null, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);
    }
}
