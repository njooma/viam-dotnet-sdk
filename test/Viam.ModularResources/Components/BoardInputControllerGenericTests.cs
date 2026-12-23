using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Google.Protobuf.WellKnownTypes;
using Viam.Api.Resources;
using Viam.Common.V1;
using Viam.Component.Board.V1;
using Viam.Core.Resources.Components.Board;
using Viam.Core.Resources.Components.Generic;
using Viam.Core.Resources.Components.InputController;
using Control = Viam.Core.Resources.Components.InputController.InputControllerClient.Control;
using Event = Viam.Core.Resources.Components.InputController.InputControllerClient.Event;
using EventType = Viam.Core.Resources.Components.InputController.InputControllerClient.EventType;
using Model = Viam.Api.Resources.Model;

namespace Viam.ModularResources.Test.Components
{
    public class BoardTests
    {
        private static IBoardClient Client() =>
            ComponentModuleFixture.Client<BoardClient>(BoardClient.SubType, (n, c, l) => new(n, c, l));

        [Test]
        public async Task StreamTicks()
        {
            var ticks = new List<StreamTicksResponse>();
            await foreach (var tick in Client().StreamTicks(["a", "b"]))
                ticks.Add(tick);

            Assert.That(ticks.Select(t => t.PinName), Is.EqualTo(new[] { "a", "b", "a", "b" }));
            Assert.That(ticks.Select(t => t.High), Is.EqualTo(new[] { true, true, false, false }));
            Assert.That(ticks.Select(t => t.Time), Is.EqualTo(new ulong[] { 0, 1, 2, 3 }));
        }

        [Test]
        public async Task GetGeometries() =>
            Assert.That((await Client().GetGeometries()).Single().Label, Is.EqualTo("board"));
    }

    public class InputControllerTests
    {
        private static IInputControllerClient Client() =>
            ComponentModuleFixture.Client<InputControllerClient>(InputControllerClient.SubType,
                (n, c, l) => new(n, c, l));

        private static Event Press(Control control) => new(control, EventType.ButtonPress, DateTime.UtcNow, 1);

        [Test]
        public async Task GetControlsAndEvents()
        {
            Assert.That(await Client().GetControls(), Is.EqualTo(new[] { Control.ButtonSouth, Control.AbsoluteX }));

            await Client().TriggerEvent(Press(Control.ButtonSouth));
            var events = await Client().GetEvents();
            Assert.That(events[Control.ButtonSouth].Type, Is.EqualTo(EventType.ButtonPress));
            Assert.That(events[Control.ButtonSouth].Value, Is.EqualTo(1));
        }

        [Test]
        public async Task RegisteredCallbacksReceiveStreamedEvents()
        {
            await using var client = (InputControllerClient)Client();
            var received = Channel.CreateUnbounded<Event>();
            client.RegisterControlCallback(Control.ButtonSouth, [EventType.ButtonChange, EventType.Connect],
                e => received.Writer.TryWrite(e));

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            // The stream reports that it connected before any event arrives.
            var connect = await received.Reader.ReadAsync(timeout.Token);
            Assert.That(connect.Type, Is.EqualTo(EventType.Connect));
            Assert.That(connect.Control, Is.EqualTo(Control.ButtonSouth));

            // ButtonChange watches both presses and releases; other controls aren't watched.
            await client.TriggerEvent(Press(Control.AbsoluteX));
            await client.TriggerEvent(Press(Control.ButtonSouth));
            await client.TriggerEvent(new Event(Control.ButtonSouth, EventType.ButtonRelease, DateTime.UtcNow, 0));

            var press = await received.Reader.ReadAsync(timeout.Token);
            Assert.That((press.Control, press.Type, press.Value), Is.EqualTo((Control.ButtonSouth, EventType.ButtonPress, 1d)));
            var release = await received.Reader.ReadAsync(timeout.Token);
            Assert.That((release.Control, release.Type), Is.EqualTo((Control.ButtonSouth, EventType.ButtonRelease)));

            // Removing the callback for releases reopens the stream without them.
            client.RegisterControlCallback(Control.ButtonSouth, [EventType.ButtonRelease], null);
            Assert.That((await received.Reader.ReadAsync(timeout.Token)).Type, Is.EqualTo(EventType.Connect));
            await client.TriggerEvent(new Event(Control.ButtonSouth, EventType.ButtonRelease, DateTime.UtcNow, 0));
            await client.TriggerEvent(Press(Control.ButtonSouth));
            Assert.That((await received.Reader.ReadAsync(timeout.Token)).Type, Is.EqualTo(EventType.ButtonPress));
        }
    }

    public class GenericTests
    {
        [Test]
        public async Task StopResourceDoesNothing()
        {
            var client = ComponentModuleFixture.Client<GenericClient>(GenericClient.SubType, (n, c, l) => new(n, c, l));
            await client.StopResource();
        }
    }

    internal sealed class FakeBoard(ViamResourceName resourceName)
        : FakeComponent(resourceName), IBoard, IModularResourceService
    {
        public static Model Model { get; } = new("test", "board", "fake");
        public static SubType SubType { get; } = BoardClient.SubType;

        // The pin accessors return client-side types, which a module can't construct.
        public ValueTask<AnalogReader> GetAnalogReaderByName(string name) => throw new NotSupportedException();
        public ValueTask<AnalogWriter> GetAnalogWriterByName(string name) => throw new NotSupportedException();
        public ValueTask<DigitalInterrupt> GetDigitalInterruptByName(string name) => throw new NotSupportedException();
        public ValueTask<GpioPin> GetGpioPinByName(string name) => throw new NotSupportedException();

        public ValueTask SetPowerModeAsync(PowerMode mode, TimeSpan duration, Struct? extra = null,
            TimeSpan? timeout = null, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public ValueTask WriteAnalogAsync(string pin, int value, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        /// <summary>
        /// Two ticks per interrupt: a rising edge each, then a falling edge each.
        /// </summary>
        public async IAsyncEnumerable<StreamTicksResponse> StreamTicks(string[] interrupts, Struct? extra = null,
            TimeSpan? timeout = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            ulong time = 0;
            foreach (var high in new[] { true, false })
            {
                foreach (var interrupt in interrupts)
                {
                    await Task.Yield();
                    yield return new StreamTicksResponse { PinName = interrupt, High = high, Time = time++ };
                }
            }
        }

        public ValueTask<Geometry[]> GetGeometries(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.FromResult(Geometries("board"));
    }

    /// <summary>
    /// A controller whose events come from TriggerEvent.
    /// </summary>
    internal sealed class FakeInputController(ViamResourceName resourceName)
        : FakeComponent(resourceName), IInputController, IModularResourceService
    {
        public static Model Model { get; } = new("test", "input_controller", "fake");
        public static SubType SubType { get; } = InputControllerClient.SubType;

        private readonly Lock _lock = new();
        private readonly Dictionary<(Control, EventType), Action<Event>> _callbacks = new();
        private readonly Dictionary<Control, Event> _lastEvents = new();

        public ValueTask<Control[]> GetControls(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(new[] { Control.ButtonSouth, Control.AbsoluteX });

        public ValueTask<Dictionary<Control, Event>> GetEvents(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            lock (_lock)
                return ValueTask.FromResult(new Dictionary<Control, Event>(_lastEvents));
        }

        public void RegisterControlCallback(Control control, EventType[] triggers, Action<Event>? callback,
            Struct? extra = null)
        {
            lock (_lock)
            {
                foreach (var trigger in triggers)
                {
                    if (callback == null)
                        _callbacks.Remove((control, trigger));
                    else
                        _callbacks[(control, trigger)] = callback;
                }
            }
        }

        public ValueTask TriggerEvent(Event @event, Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            Action<Event>? callback;
            lock (_lock)
            {
                _lastEvents[@event.Control] = @event;
                _callbacks.TryGetValue((@event.Control, @event.Type), out callback);
            }

            callback?.Invoke(@event);
            return ValueTask.CompletedTask;
        }

        public ValueTask<Geometry[]> GetGeometries(Struct? extra = null, TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) => ValueTask.FromResult(Geometries("input_controller"));
    }
}
