using Grpc.Core;
using Microsoft.Extensions.Logging;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf.WellKnownTypes;
using Viam.Common.V1;
using Viam.Component.Inputcontroller.V1;
using Viam.Core.Clients;
using Viam.Core.Logging;
using Viam.Core.Utils;
using Viam.Api;
using Viam.Api.Resources;

namespace Viam.Core.Resources.Components.InputController
{
    public class InputControllerClient(ViamResourceName resourceName, ViamChannel channel, ILogger<InputControllerClient> logger)
        : ComponentBase<InputControllerClient,
                Component.Inputcontroller.V1.InputControllerService.InputControllerServiceClient>(
                resourceName,
                new Component.Inputcontroller.V1.InputControllerService.InputControllerServiceClient(channel), logger),
            IInputControllerClient, IComponentClient<IInputControllerClient>
    {
        public static SubType SubType = SubType.FromRdkComponent("input_controller");


        public static async Task<IInputControllerClient> FromMachine(IMachineClient client, string name, TimeSpan? timeout = null, CancellationToken token = default)
        {
            var resourceName = new ViamResourceName(SubType, name);
            return await client.GetComponent<IInputControllerClient>(resourceName, timeout, token);
        }

        public static IInputControllerClient FromDependencies(Dependencies dependencies, string name)
        {
            var resourceName = new ViamResourceName(SubType, name);
            if (!dependencies.TryGetValue(resourceName, out var resource))
            {
                throw new ArgumentException($"Dependency {resourceName} not found");
            }
            if (resource is not IInputControllerClient client)
            {
                throw new ArgumentException($"Dependency {resourceName} is not a {nameof(IInputControllerClient)}");
            }
            return client;
        }

        public override DateTime? LastReconfigured => null;

        public override async ValueTask<global::Google.Protobuf.WellKnownTypes.Struct> GetStatus(TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                var res = await Client.GetStatusAsync(new global::Viam.Common.V1.GetStatusRequest() { Name = Name },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess(results: res.Result);
                return res.Result;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override ValueTask StopResource() => new ValueTask();

        public override async ValueTask<Struct?> DoCommand(Struct command,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                var res = await Client
                    .DoCommandAsync(
                        new DoCommandRequest() { Name = ResourceName.Name, Command = command },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                if (res is null)
                {
                    Logger.LogMethodInvocationSuccess(results: null);
                    return null;
                }

                var response = res.Result;
                Logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }


        public async ValueTask<Geometry[]> GetGeometries(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                var res = await Client.GetGeometriesAsync(
                        new GetGeometriesRequest() { Name = ResourceName.Name, Extra = extra },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                var geometry = res.Geometries.ToArray();
                Logger.LogMethodInvocationSuccess(results: geometry);
                return geometry;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }


        public async ValueTask<Control[]> GetControls(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                var res = await Client.GetControlsAsync(
                        new GetControlsRequest() { Controller = Name, Extra = extra },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                var response = res.Controls.Select(Control.FromName)
                    .ToArray();

                Logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }


        public async ValueTask<Dictionary<Control, Event>> GetEvents(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name]);
                var res = await Client.GetEventsAsync(
                        new GetEventsRequest() { Controller = Name, Extra = extra },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                var response = res.Events.ToDictionary(x => Control.FromName(x.Control), Event.FromProto);
                Logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }


        public void RegisterControlCallback(Control control,
            EventType[] triggers,
            Action<Event>? callback,
            Struct? extra = null)
        {
            ThrowIfDisposed();
            Logger.LogMethodInvocationStart(parameters: [Name, control, triggers]);
            lock (_callbackLock)
            {
                _callbackExtra = extra;
                if (!_callbacks.TryGetValue(control, out var callbacks))
                    _callbacks[control] = callbacks = new Dictionary<EventType, Action<Event>?>();
                foreach (var trigger in triggers)
                {
                    if (trigger == EventType.ButtonChange)
                    {
                        callbacks[EventType.ButtonPress] = callback;
                        callbacks[EventType.ButtonRelease] = callback;
                    }
                    else
                    {
                        callbacks[trigger] = callback;
                    }
                }

                // Reopen the stream so the controller sends the events the callbacks now watch.
                _streamCancellation?.Cancel();
                _streamCancellation?.Dispose();
                _streamCancellation = new CancellationTokenSource();
                _ = StreamEvents(BuildStreamEventsRequest(), _streamCancellation.Token);
            }

            Logger.LogMethodInvocationSuccess();
        }

        public async ValueTask TriggerEvent(Event @event,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            try
            {
                Logger.LogMethodInvocationStart(parameters: [Name, @event]);
                await Client.TriggerEventAsync(
                        new TriggerEventRequest() { Controller = Name, Event = @event.ToProto(), Extra = extra },
                        deadline: timeout.ToDeadline(),
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                Logger.LogMethodInvocationSuccess();
            }
            catch (RpcException ex) when (ex.StatusCode == StatusCode.Unimplemented)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw new NotSupportedException(ex.Status.Detail, ex);
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async ValueTask DisposeAsync()
        {
            lock (_callbackLock)
            {
                _streamCancellation?.Cancel();
                _streamCancellation?.Dispose();
                _streamCancellation = null;
            }

            await base.DisposeAsync().ConfigureAwait(false);
        }

        private readonly object _callbackLock = new();
        private readonly Dictionary<Control, Dictionary<EventType, Action<Event>?>> _callbacks = new();
        private Struct? _callbackExtra;
        private CancellationTokenSource? _streamCancellation;

        /// <summary>
        /// Ask for every event type a callback watches, and cancel the ones whose callback was removed. Must be called
        /// under <see cref="_callbackLock"/>.
        /// </summary>
        private StreamEventsRequest BuildStreamEventsRequest()
        {
            var request = new StreamEventsRequest() { Controller = Name, Extra = _callbackExtra };
            foreach (var (control, callbacks) in _callbacks)
            {
                var events = new StreamEventsRequest.Types.Events() { Control = control.Name };
                events.Events_.AddRange(callbacks.Where(kv => kv.Value != null).Select(kv => kv.Key.Name));
                events.CancelledEvents.AddRange(callbacks.Where(kv => kv.Value == null).Select(kv => kv.Key.Name));
                request.Events.Add(events);
            }

            return request;
        }

        /// <summary>
        /// Run the callbacks for every event the controller streams, until the stream ends or is replaced.
        /// </summary>
        private async Task StreamEvents(StreamEventsRequest request, CancellationToken cancellationToken)
        {
            var connected = false;
            try
            {
                using var call = Client.StreamEvents(request, cancellationToken: cancellationToken);
                await call.ResponseHeadersAsync.ConfigureAwait(false);
                connected = true;
                SendConnectionStatus(true);
                while (await call.ResponseStream.MoveNext(cancellationToken).ConfigureAwait(false))
                    ExecuteCallbacks(Event.FromProto(call.ResponseStream.Current.Event));
            }
            catch (Exception) when (cancellationToken.IsCancellationRequested)
            {
                // Replaced by a new stream, or the client was disposed.
                return;
            }
            catch (Exception ex)
            {
                Logger.LogMethodInvocationFailure(ex, nameof(StreamEvents));
            }

            if (connected)
                SendConnectionStatus(false);
        }

        private void SendConnectionStatus(bool connected)
        {
            Control[] controls;
            lock (_callbackLock)
                controls = _callbacks.Keys.ToArray();
            foreach (var control in controls)
                ExecuteCallbacks(new Event(control, connected ? EventType.Connect : EventType.Disconnect,
                    DateTime.UtcNow, 0));
        }

        private void ExecuteCallbacks(Event @event)
        {
            Action<Event>? callback, allEventsCallback;
            lock (_callbackLock)
            {
                if (!_callbacks.TryGetValue(@event.Control, out var callbacks))
                    return;
                callbacks.TryGetValue(@event.Type, out callback);
                callbacks.TryGetValue(EventType.AllEvents, out allEventsCallback);
            }

            foreach (var function in new[] { callback, allEventsCallback })
            {
                try
                {
                    function?.Invoke(@event);
                }
                catch (Exception ex)
                {
                    Logger.LogMethodInvocationFailure(ex, nameof(RegisterControlCallback));
                }
            }
        }

        public record Event(Control Control, EventType Type, DateTime Timestamp, double Value)
        {
            public Component.Inputcontroller.V1.Event ToProto() => new()
            {
                Control = Control.Name,
                Event_ = Type.Name,
                Time = global::Google.Protobuf.WellKnownTypes.Timestamp.FromDateTime(Timestamp.ToUniversalTime()),
                Value = Value
            };

            public static Event FromProto(Component.Inputcontroller.V1.Event @event) =>
                new(Control.FromName(@event.Control),
                    EventType.FromName(@event.Event_),
                    @event.Time.ToDateTime(),
                    @event.Value);
        }

        public record EventType(string Name)
        {
            public static EventType FromName(string name)
            {
                return name switch
                {
                    nameof(AllEvents) => AllEvents,
                    nameof(Connect) => Connect,
                    nameof(Disconnect) => Disconnect,
                    nameof(ButtonPress) => ButtonPress,
                    nameof(ButtonRelease) => ButtonRelease,
                    nameof(ButtonHold) => ButtonHold,
                    nameof(ButtonChange) => ButtonChange,
                    nameof(PositionChangeAbs) => PositionChangeAbs,
                    nameof(PositionChangeRel) => PositionChangeRel,
                    _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown event type")
                };
            }

            public static EventType AllEvents = new(nameof(AllEvents));
            public static EventType Connect = new(nameof(Connect));
            public static EventType Disconnect = new(nameof(Disconnect));
            public static EventType ButtonPress = new(nameof(ButtonPress));
            public static EventType ButtonRelease = new(nameof(ButtonRelease));
            public static EventType ButtonHold = new(nameof(ButtonHold));
            public static EventType ButtonChange = new(nameof(ButtonChange));
            public static EventType PositionChangeAbs = new(nameof(PositionChangeAbs));
            public static EventType PositionChangeRel = new(nameof(PositionChangeRel));
        }

        public record Control(string Name)
        {
            public static Control FromName(string name)
            {
                return name switch
                {
                    nameof(AbsoluteX) => AbsoluteX,
                    nameof(AbsoluteY) => AbsoluteY,
                    nameof(AbsoluteZ) => AbsoluteZ,
                    nameof(AbsoluteRX) => AbsoluteRX,
                    nameof(AbsoluteRY) => AbsoluteRY,
                    nameof(AbsoluteRZ) => AbsoluteRZ,
                    nameof(AbsoluteHat0X) => AbsoluteHat0X,
                    nameof(AbsoluteHat0Y) => AbsoluteHat0Y,
                    nameof(ButtonSouth) => ButtonSouth,
                    nameof(ButtonEast) => ButtonEast,
                    nameof(ButtonWest) => ButtonWest,
                    nameof(ButtonNorth) => ButtonNorth,
                    nameof(ButtonLT) => ButtonLT,
                    nameof(ButtonRT) => ButtonRT,
                    nameof(ButtonLT2) => ButtonLT2,
                    nameof(ButtonRT2) => ButtonRT2,
                    nameof(ButtonLThumb) => ButtonLThumb,
                    nameof(ButtonRThumb) => ButtonRThumb,
                    nameof(ButtonSelect) => ButtonSelect,
                    nameof(ButtonStart) => ButtonStart,
                    nameof(ButtonMenu) => ButtonMenu,
                    nameof(ButtonRecord) => ButtonRecord,
                    nameof(ButtonEStop) => ButtonEStop,
                    nameof(AbsolutePedalAccelerator) => AbsolutePedalAccelerator,
                    nameof(AbsolutePedalBrake) => AbsolutePedalBrake,
                    nameof(AbsolutePedalClutch) => AbsolutePedalClutch,
                    _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown control type")
                };
            }

            public static Control AbsoluteX = new(nameof(AbsoluteX));
            public static Control AbsoluteY = new(nameof(AbsoluteY));
            public static Control AbsoluteZ = new(nameof(AbsoluteZ));
            public static Control AbsoluteRX = new(nameof(AbsoluteRX));
            public static Control AbsoluteRY = new(nameof(AbsoluteRY));
            public static Control AbsoluteRZ = new(nameof(AbsoluteRZ));
            public static Control AbsoluteHat0X = new(nameof(AbsoluteHat0X));
            public static Control AbsoluteHat0Y = new(nameof(AbsoluteHat0Y));
            public static Control ButtonSouth = new(nameof(ButtonSouth));
            public static Control ButtonEast = new(nameof(ButtonEast));
            public static Control ButtonWest = new(nameof(ButtonWest));
            public static Control ButtonNorth = new(nameof(ButtonNorth));
            public static Control ButtonLT = new(nameof(ButtonLT));
            public static Control ButtonRT = new(nameof(ButtonRT));
            public static Control ButtonLT2 = new(nameof(ButtonLT2));
            public static Control ButtonRT2 = new(nameof(ButtonRT2));
            public static Control ButtonLThumb = new(nameof(ButtonLThumb));
            public static Control ButtonRThumb = new(nameof(ButtonRThumb));
            public static Control ButtonSelect = new(nameof(ButtonSelect));
            public static Control ButtonStart = new(nameof(ButtonStart));
            public static Control ButtonMenu = new(nameof(ButtonMenu));
            public static Control ButtonRecord = new(nameof(ButtonRecord));
            public static Control ButtonEStop = new(nameof(ButtonEStop));
            public static Control AbsolutePedalAccelerator = new(nameof(AbsolutePedalAccelerator));
            public static Control AbsolutePedalBrake = new(nameof(AbsolutePedalBrake));
            public static Control AbsolutePedalClutch = new(nameof(AbsolutePedalClutch));
        }
    }
}