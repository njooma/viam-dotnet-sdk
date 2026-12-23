using System;
using System.Threading.Tasks;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using Viam.Api.Resources;
using Viam.Common.V1;
using Viam.Core.Logging;
using Viam.Core.Resources.Components;
using Viam.Core.Utils;
using Viam.Service.Navigation.V1;
using GetPropertiesRequest = Viam.Service.Navigation.V1.GetPropertiesRequest;
using GetPropertiesResponse = Viam.Service.Navigation.V1.GetPropertiesResponse;
using GetStatusRequest = Viam.Common.V1.GetStatusRequest;
using GetStatusResponse = Viam.Common.V1.GetStatusResponse;

namespace Viam.Core.Resources.Services.NavigationService
{
    /// <summary>
    /// Serves the navigation service gRPC API for navigation resources implemented in a module.
    /// </summary>
    /// <remarks>
    /// Named <c>NavigationGrpcService</c> rather than <c>NavigationService</c> because the enclosing namespace is
    /// already called <c>NavigationService</c>.
    /// </remarks>
    internal class NavigationGrpcService(ILogger<NavigationGrpcService> logger)
        : Viam.Service.Navigation.V1.NavigationService.NavigationServiceBase, IComponentServiceBase
    {
        public static Resources.Service ServiceName => Resources.Service.NavigationService;
        public static SubType SubType { get; } = NavigationServiceClient.SubType;

        private static INavigationService Resource(ServerCallContext context) =>
            (INavigationService)context.UserState["resource"];

        private async Task<TResponse> Invoke<TRequest, TResponse>(TRequest request, Func<Task<TResponse>> call)
        {
            try
            {
                logger.LogMethodInvocationStart(parameters: [request]);
                var response = await call().ConfigureAwait(false);
                logger.LogMethodInvocationSuccess(results: response);
                return response;
            }
            catch (Exception ex)
            {
                logger.LogMethodInvocationFailure(ex);
                throw;
            }
        }

        public override Task<GetStatusResponse> GetStatus(GetStatusRequest request, ServerCallContext context) =>
            Invoke(request, async () => new GetStatusResponse
            {
                Result = await ((IResourceBase)context.UserState["resource"])
                    .GetStatus(context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override Task<DoCommandResponse> DoCommand(DoCommandRequest request, ServerCallContext context) =>
            Invoke(request, async () => new DoCommandResponse
            {
                Result = await Resource(context)
                    .DoCommand(request.Command, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override Task<AddLocationResponse> AddLocation(AddLocationRequest request, ServerCallContext context) =>
            Invoke(request, async () => new AddLocationResponse
            {
                Location = await Resource(context)
                    .AddLocation(request.LocationName, request.Position, request.Extra, context.GetTimeout(),
                        context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override Task<GetLocationResponse> GetLocation(GetLocationRequest request, ServerCallContext context) =>
            Invoke(request, async () => new GetLocationResponse
            {
                Location = await Resource(context)
                    .GetLocation(request.LocationName, request.Extra, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override Task<ListLocationsResponse> ListLocations(ListLocationsRequest request,
            ServerCallContext context) =>
            Invoke(request, async () => new ListLocationsResponse
            {
                Locations =
                {
                    await Resource(context)
                        .ListLocations(request.Extra, context.GetTimeout(), context.CancellationToken)
                        .ConfigureAwait(false)
                }
            });

        public override Task<UpdateLocationResponse> UpdateLocation(UpdateLocationRequest request,
            ServerCallContext context) =>
            Invoke(request, async () => new UpdateLocationResponse
            {
                Location = await Resource(context)
                    .UpdateLocation(request.LocationName, request.Position, request.HasNewName ? request.NewName : null,
                        request.Extra, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override Task<DeleteLocationResponse> DeleteLocation(DeleteLocationRequest request,
            ServerCallContext context) =>
            Invoke(request, async () =>
            {
                await Resource(context)
                    .DeleteLocation(request.LocationName, request.Extra, context.GetTimeout(),
                        context.CancellationToken)
                    .ConfigureAwait(false);
                return new DeleteLocationResponse();
            });

        public override Task<AddRouteResponse> AddRoute(AddRouteRequest request, ServerCallContext context) =>
            Invoke(request, async () => new AddRouteResponse
            {
                Route = await Resource(context)
                    .AddRoute(request.RouteName, request.Waypoints, request.Extra, context.GetTimeout(),
                        context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override Task<GetRouteResponse> GetRoute(GetRouteRequest request, ServerCallContext context) =>
            Invoke(request, async () => new GetRouteResponse
            {
                Route = await Resource(context)
                    .GetRoute(request.RouteName, request.Extra, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override Task<ListRoutesResponse> ListRoutes(ListRoutesRequest request, ServerCallContext context) =>
            Invoke(request, async () => new ListRoutesResponse
            {
                Routes =
                {
                    await Resource(context)
                        .ListRoutes(request.Extra, context.GetTimeout(), context.CancellationToken)
                        .ConfigureAwait(false)
                }
            });

        public override Task<UpdateRouteResponse> UpdateRoute(UpdateRouteRequest request, ServerCallContext context) =>
            Invoke(request, async () => new UpdateRouteResponse
            {
                Route = await Resource(context)
                    .UpdateRoute(request.RouteName, request.HasNewName ? request.NewName : null,
                        request.Waypoints?.Waypoints, request.Extra, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override Task<DeleteRouteResponse> DeleteRoute(DeleteRouteRequest request, ServerCallContext context) =>
            Invoke(request, async () =>
            {
                await Resource(context)
                    .DeleteRoute(request.RouteName, request.Extra, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false);
                return new DeleteRouteResponse();
            });

        public override Task<AddZoneResponse> AddZone(AddZoneRequest request, ServerCallContext context) =>
            Invoke(request, async () => new AddZoneResponse
            {
                Zone = await Resource(context)
                    .AddZone(request.ZoneName, request.Type, request.Geometry,
                        request.HasMaxSpeed ? request.MaxSpeed : null, request.Extra, context.GetTimeout(),
                        context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override Task<GetZoneResponse> GetZone(GetZoneRequest request, ServerCallContext context) =>
            Invoke(request, async () => new GetZoneResponse
            {
                Zone = await Resource(context)
                    .GetZone(request.ZoneName, request.Extra, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override Task<ListZonesResponse> ListZones(ListZonesRequest request, ServerCallContext context) =>
            Invoke(request, async () => new ListZonesResponse
            {
                Zones =
                {
                    await Resource(context)
                        .ListZones(string.IsNullOrEmpty(request.Type) ? null : request.Type, request.Extra,
                            context.GetTimeout(), context.CancellationToken)
                        .ConfigureAwait(false)
                }
            });

        public override Task<UpdateZoneResponse> UpdateZone(UpdateZoneRequest request, ServerCallContext context) =>
            Invoke(request, async () => new UpdateZoneResponse
            {
                Zone = await Resource(context)
                    .UpdateZone(request.ZoneName, request.HasType ? request.Type : null, request.Geometry,
                        request.HasMaxSpeed ? request.MaxSpeed : null, request.HasNewName ? request.NewName : null,
                        request.Extra, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override Task<DeleteZoneResponse> DeleteZone(DeleteZoneRequest request, ServerCallContext context) =>
            Invoke(request, async () =>
            {
                await Resource(context)
                    .DeleteZone(request.ZoneName, request.Extra, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false);
                return new DeleteZoneResponse();
            });

        public override Task<NavigateToLocationResponse> NavigateToLocation(NavigateToLocationRequest request,
            ServerCallContext context) =>
            Invoke(request, async () => new NavigateToLocationResponse
            {
                Status = await Resource(context)
                    .NavigateToLocation(request.LocationName, request.Extra, context.GetTimeout(),
                        context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override Task<NavigateToPointResponse> NavigateToPoint(NavigateToPointRequest request,
            ServerCallContext context) =>
            Invoke(request, async () => new NavigateToPointResponse
            {
                Status = await Resource(context)
                    .NavigateToPoint(request.Destination, request.Extra, context.GetTimeout(),
                        context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override Task<NavigateRouteResponse> NavigateRoute(NavigateRouteRequest request,
            ServerCallContext context) =>
            Invoke(request, async () => new NavigateRouteResponse
            {
                Status = await Resource(context)
                    .NavigateRoute(string.IsNullOrEmpty(request.RouteName) ? null : request.RouteName,
                        request.Waypoints, request.StartIndex, request.StartNearest, request.Loop, request.Wait,
                        request.Extra, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override Task<PlanToPointResponse> PlanToPoint(PlanToPointRequest request, ServerCallContext context) =>
            Invoke(request, async () => new PlanToPointResponse
            {
                Plan = await Resource(context)
                    .PlanToPoint(request.Destination, request.Start, request.Extra, context.GetTimeout(),
                        context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override Task<PlanToLocationResponse> PlanToLocation(PlanToLocationRequest request,
            ServerCallContext context) =>
            Invoke(request, async () => new PlanToLocationResponse
            {
                Plan = await Resource(context)
                    .PlanToLocation(request.LocationName, request.Start, request.Extra, context.GetTimeout(),
                        context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override Task<ExecutePlanResponse> ExecutePlan(ExecutePlanRequest request, ServerCallContext context) =>
            Invoke(request, async () => new ExecutePlanResponse
            {
                Status = await Resource(context)
                    .ExecutePlan(request.Plan, request.Extra, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override Task<GoToLocationResponse> GoToLocation(GoToLocationRequest request,
            ServerCallContext context) =>
            Invoke(request, async () => new GoToLocationResponse
            {
                Status = await Resource(context)
                    .GoToLocation(request.LocationName, request.HasWait ? request.Wait : null,
                        request.HasLinearMPerSec ? request.LinearMPerSec : null, request.Extra, context.GetTimeout(),
                        context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override Task<GoToPointResponse> GoToPoint(GoToPointRequest request, ServerCallContext context) =>
            Invoke(request, async () => new GoToPointResponse
            {
                Status = await Resource(context)
                    .GoToPoint(request.Destination, request.HasWait ? request.Wait : null,
                        request.HasLinearMPerSec ? request.LinearMPerSec : null, request.Extra, context.GetTimeout(),
                        context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override Task<SuspendResponse> Suspend(SuspendRequest request, ServerCallContext context) =>
            Invoke(request, async () => new SuspendResponse
            {
                Status = await Resource(context)
                    .Suspend(request.Reason, request.Extra, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override Task<ResumeResponse> Resume(ResumeRequest request, ServerCallContext context) =>
            Invoke(request, async () => new ResumeResponse
            {
                Status = await Resource(context)
                    .Resume(request.Extra, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override Task<CancelResponse> Cancel(CancelRequest request, ServerCallContext context) =>
            Invoke(request, async () => new CancelResponse
            {
                Status = await Resource(context)
                    .Cancel(request.Extra, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override Task<GetPositionResponse> GetPosition(GetPositionRequest request, ServerCallContext context) =>
            Invoke(request, async () => new GetPositionResponse
            {
                Position = await Resource(context)
                    .GetPosition(request.Extra, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override Task<GetNavigationStatusResponse> GetNavigationStatus(GetNavigationStatusRequest request,
            ServerCallContext context) =>
            Invoke(request, async () => new GetNavigationStatusResponse
            {
                Status = await Resource(context)
                    .GetNavigationStatus(request.Extra, context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override Task<GetPropertiesResponse> GetProperties(GetPropertiesRequest request,
            ServerCallContext context) =>
            Invoke(request, async () => new GetPropertiesResponse
            {
                Properties = await Resource(context)
                    .GetProperties(context.GetTimeout(), context.CancellationToken)
                    .ConfigureAwait(false)
            });

        public override Task<GetCostmapResponse> GetCostmap(GetCostmapRequest request, ServerCallContext context) =>
            Invoke(request, async () =>
                await Resource(context)
                    .GetCostmap(request.Layer, request.Stride, request.Extra, context.GetTimeout(),
                        context.CancellationToken)
                    .ConfigureAwait(false));

    }
}
