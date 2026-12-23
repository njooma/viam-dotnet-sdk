using Grpc.Core;
using Microsoft.Extensions.Logging;
using System;
using System.Linq;
using System.Threading.Tasks;
using Viam.Common.V1;
using Viam.Component.Board.V1;
using Viam.Api.Resources;
using Viam.Core.Logging;
using Viam.Core.Utils;

namespace Viam.Core.Resources.Components.Board
{
    internal class BoardService(ILogger<BoardService> logger)
        : Component.Board.V1.BoardService.BoardServiceBase, IComponentServiceBase
    {
        public static Service ServiceName => Service.BoardService;
        public static SubType SubType { get; } = SubType.Board;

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
            var resource = (IBoard)context.UserState["resource"];
            var res = await resource.DoCommand(request.Command,
                context.GetTimeout(),
                context.CancellationToken).ConfigureAwait(false);

            return new DoCommandResponse() { Result = res };
        }

        public override async Task<GetDigitalInterruptValueResponse> GetDigitalInterruptValue(
            GetDigitalInterruptValueRequest request,
            ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IBoard)context.UserState["board"];
                var interrupt = await resource.GetDigitalInterruptByName(request.DigitalInterruptName);

                var val = await interrupt
                    .ValueAsync(request.Extra,
                        context.GetTimeout(),
                        context.CancellationToken)
                    .ConfigureAwait(false);

                var response = new GetDigitalInterruptValueResponse() { Value = val };
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<GetGPIOResponse> GetGPIO(GetGPIORequest request, ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IBoard)context.UserState["resource"];
                var pin = await resource.GetGpioPinByName(request.Pin);
                var val = await pin.GetAsync(request.Extra,
                        context.GetTimeout(),
                        context.CancellationToken)
                    .ConfigureAwait(false);

                var response = new GetGPIOResponse() { High = val };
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
                var resource = (IBoard)context.UserState["resource"];
                var res = await resource.GetGeometries(request.Extra, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false);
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

        public override async Task<PWMResponse> PWM(PWMRequest request, ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IBoard)context.UserState["resource"];
                var pin = await resource.GetGpioPinByName(request.Pin);
                var val = await pin.GetPwmAsync(request.Extra,
                        context.GetTimeout(),
                        context.CancellationToken)
                    .ConfigureAwait(false);

                var response = new PWMResponse() { DutyCyclePct = val };
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<PWMFrequencyResponse> PWMFrequency(PWMFrequencyRequest request,
            ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IBoard)context.UserState["resource"];
                var pin = await resource.GetGpioPinByName(request.Pin);
                var val = await pin.GetPwmFrequencyAsync(request.Extra,
                        context.GetTimeout(),
                        context.CancellationToken)
                    .ConfigureAwait(false);

                var response = new PWMFrequencyResponse() { FrequencyHz = val };
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<ReadAnalogReaderResponse> ReadAnalogReader(
            ReadAnalogReaderRequest request,
            ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IBoard)context.UserState["board"];
                var reader = await resource.GetAnalogReaderByName(request.AnalogReaderName);
                var val = await reader
                    .ReadAsync(request.Extra, context.GetTimeout(),
                        context.CancellationToken)
                    .ConfigureAwait(false);

                var response = new ReadAnalogReaderResponse() { Value = val };
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<SetGPIOResponse> SetGPIO(SetGPIORequest request, ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IBoard)context.UserState["resource"];
                var pin = await resource.GetGpioPinByName(request.Pin);
                await pin.SetAsync(request.High,
                        request.Extra,
                        context.GetTimeout(),
                        context.CancellationToken)
                    .ConfigureAwait(false);

                var response = new SetGPIOResponse();
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<SetPWMResponse> SetPWM(SetPWMRequest request, ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IBoard)context.UserState["resource"];
                var pin = await resource.GetGpioPinByName(request.Pin);
                await pin.SetPwmAsync(request.DutyCyclePct,
                        request.Extra,
                        context.GetTimeout(),
                        context.CancellationToken)
                    .ConfigureAwait(false);

                var response = new SetPWMResponse();
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<SetPWMFrequencyResponse> SetPWMFrequency(
            SetPWMFrequencyRequest request,
            ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IBoard)context.UserState["resource"];
                var pin = await resource.GetGpioPinByName(request.Pin);
                await pin.SetPwmFrequencyAsync(request.FrequencyHz,
                        request.Extra,
                        context.GetTimeout(),
                        context.CancellationToken)
                    .ConfigureAwait(false);

                var response = new SetPWMFrequencyResponse();
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<SetPowerModeResponse> SetPowerMode(SetPowerModeRequest request,
            ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IBoard)context.UserState["resource"];
                await resource.SetPowerModeAsync(request.PowerMode,
                        request.Duration.ToTimeSpan(),
                        request.Extra,
                        context.GetTimeout(),
                        context.CancellationToken)
                    .ConfigureAwait(false);

                var response = new SetPowerModeResponse();
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task StreamTicks(StreamTicksRequest request,
            IServerStreamWriter<StreamTicksResponse> responseStream,
            ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IBoard)context.UserState["resource"];
                var ticks = resource.StreamTicks(request.PinNames.ToArray(), request.Extra, context.GetTimeout(),
                    context.CancellationToken);
                await foreach (var tick in ticks.WithCancellation(context.CancellationToken).ConfigureAwait(false))
                    await responseStream.WriteAsync(tick, context.CancellationToken).ConfigureAwait(false);
                logger.LogMethodInvocationSuccess();
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override async Task<WriteAnalogResponse> WriteAnalog(WriteAnalogRequest request,
            ServerCallContext context)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var resource = (IBoard)context.UserState["resource"];
                await resource.WriteAnalogAsync(request.Pin,
                        request.Value,
                        request.Extra,
                        context.GetTimeout(),
                        context.CancellationToken)
                    .ConfigureAwait(false);

                var response = new WriteAnalogResponse();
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