using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using System;
using System.Threading.Channels;
using System.Linq;
using System.Threading.Tasks;
using Viam.Common.V1;
using Viam.Component.Inputcontroller.V1;
using Viam.Api;
using Viam.Api.Resources;
using Viam.Core.Logging;
using Viam.Core.Utils;

namespace Viam.Core.Resources.Components.InputController
{
    internal class InputControllerService(ILogger<InputControllerService> logger)
        : Component.Inputcontroller.V1.InputControllerService.InputControllerServiceBase, IComponentServiceBase
    {
        public static Service ServiceName => Service.InputControllerService;
        public static SubType SubType { get; } = SubType.InputController;

        public override async Task<global::Viam.Common.V1.GetStatusResponse> GetStatus(
            global::Viam.Common.V1.GetStatusRequest request, ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IResourceBase)context.UserState["resource"];
                var status = await resource.GetStatus(context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false);
                var response = new global::Viam.Common.V1.GetStatusResponse() { Result = status };
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<DoCommandResponse> DoCommand(DoCommandRequest request, ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IInputController)context.UserState["resource"];
                var res = await resource.DoCommand(request.Command,
                    context.GetTimeout(),
                    context.CancellationToken).ConfigureAwait(false);

                var response = new DoCommandResponse() { Result = res };
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<GetGeometriesResponse> GetGeometries(GetGeometriesRequest request,
            ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IInputController)context.UserState["resource"];
                var res = await resource.GetGeometries(request.Extra,
                    context.GetTimeout(),
                    context.CancellationToken).ConfigureAwait(false);

                var response = new GetGeometriesResponse() { Geometries = { res } };
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<GetControlsResponse> GetControls(GetControlsRequest request,
            ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IInputController)context.UserState["resource"];
                var res = await resource.GetControls(request.Extra, context.GetTimeout(),
                    context.CancellationToken).ConfigureAwait(false);
                var response = new GetControlsResponse() { Controls = { res.Select(x => x.Name) } };
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<GetEventsResponse> GetEvents(GetEventsRequest request, ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IInputController)context.UserState["resource"];
                var res = await resource.GetEvents(request.Extra,
                    context.GetTimeout(),
                    context.CancellationToken).ConfigureAwait(false);

                var response = new GetEventsResponse()
                {
                    Events =
                    {
                        res.Values.Select(e => e.ToProto())
                    }
                };
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task StreamEvents(StreamEventsRequest request,
            IServerStreamWriter<StreamEventsResponse> responseStream,
            ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IInputController)context.UserState["resource"];

                // The controller calls the callback on its own schedule; the channel hands its events to this call.
                var events = Channel.CreateUnbounded<InputControllerClient.Event>(
                    new UnboundedChannelOptions() { SingleReader = true });
                Action<InputControllerClient.Event> callback = e => events.Writer.TryWrite(e);
                foreach (var watched in request.Events)
                {
                    var control = InputControllerClient.Control.FromName(watched.Control);
                    var triggers = watched.Events_.Select(InputControllerClient.EventType.FromName).ToArray();
                    if (triggers.Length > 0)
                        resource.RegisterControlCallback(control, triggers, callback, request.Extra);

                    var cancelled = watched.CancelledEvents.Select(InputControllerClient.EventType.FromName).ToArray();
                    if (cancelled.Length > 0)
                        resource.RegisterControlCallback(control, cancelled, null, request.Extra);
                }

                // Tell the client the callbacks are registered, before any event arrives.
                await context.WriteResponseHeadersAsync(new Metadata()).ConfigureAwait(false);
                try
                {
                    await foreach (var e in events.Reader.ReadAllAsync(context.CancellationToken).ConfigureAwait(false))
                    {
                        await responseStream.WriteAsync(new StreamEventsResponse() { Event = e.ToProto() },
                            context.CancellationToken).ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
                {
                    // The client closed the stream.
                }
                finally
                {
                    // Don't unregister the callback: a client that reopens its stream registers its new callbacks
                    // before this call ends, and unregistering would remove them. A stale callback writes nowhere.
                    events.Writer.TryComplete();
                }

                logger.LogMethodInvocationSuccess();
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<TriggerEventResponse> TriggerEvent(TriggerEventRequest request,
            ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IInputController)context.UserState["resource"];
                await resource.TriggerEvent(InputControllerClient.Event.FromProto(request.Event),
                    request.Extra,
                    context.GetTimeout(),
                    context.CancellationToken).ConfigureAwait(false);

                var response = new TriggerEventResponse();
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }
    }
}