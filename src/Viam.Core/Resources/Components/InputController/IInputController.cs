using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf.WellKnownTypes;
using Viam.Common.V1;
using Viam.Api;

namespace Viam.Core.Resources.Components.InputController
{
    public interface IInputController : IComponentBase
    {
        ValueTask<InputControllerClient.Control[]> GetControls(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get the most recent event for each control.
        /// </summary>
        ValueTask<Dictionary<InputControllerClient.Control, InputControllerClient.Event>> GetEvents(
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Register a callback that runs when any of the given event types occurs on a control. Registering a
        /// trigger again replaces its callback, and a null <paramref name="callback"/> removes it.
        /// <see cref="InputControllerClient.EventType.ButtonChange"/> stands for both a button press and release.
        /// </summary>
        /// <remarks>
        /// A client receives the events over a stream that it opens on the first registration and reopens when the
        /// registrations change. When the stream connects or drops, it also sends a
        /// <see cref="InputControllerClient.EventType.Connect"/> or <see cref="InputControllerClient.EventType.Disconnect"/>
        /// event for every watched control, to the callbacks registered for those event types.
        /// </remarks>
        /// <param name="control">The control to watch.</param>
        /// <param name="triggers">The event types that run <paramref name="callback"/>.</param>
        /// <param name="callback">The callback, or null to stop watching <paramref name="triggers"/>.</param>
        /// <param name="extra">Extra options to pass to the underlying RPC call.</param>
        void RegisterControlCallback(InputControllerClient.Control control,
            InputControllerClient.EventType[] triggers,
            Action<InputControllerClient.Event>? callback,
            Struct? extra = null);

        /// <summary>
        /// Send an event (such as a button press) to the controller as if it came from the device. Controllers that
        /// don't support this throw <see cref="NotSupportedException"/>.
        /// </summary>
        ValueTask TriggerEvent(InputControllerClient.Event @event,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException($"Input controller named {ResourceName.Name} does not support triggering events");

        ValueTask<Geometry[]> GetGeometries(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);
    }

    public interface IInputControllerClient : IInputController;
}