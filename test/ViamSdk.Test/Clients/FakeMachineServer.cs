using System.Collections.Concurrent;
using System.Net;
using System.Runtime.CompilerServices;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Viam.Common.V1;
using Viam.Component.Motor.V1;
using Viam.Robot.V1;
using Status = Grpc.Core.Status;

namespace Viam.Core.Test.Clients
{
    /// <summary>
    /// The state shared by a fake machine's gRPC services, so tests can control and observe them.
    /// </summary>
    internal sealed class FakeMachineState
    {
        public string Name { get; init; } = "server";
        public bool SessionsSupported { get; set; } = true;
        public TimeSpan HeartbeatWindow { get; set; } = TimeSpan.FromSeconds(1);
        public int StartSessionCalls;
        public int HeartbeatCalls;
        public int SessionsIssued;
        public bool ExpireNextSetPower { get; set; }
        public ConcurrentQueue<(string Method, string? SessionId)> Calls { get; } = new();
        public List<ResourceName> Resources { get; } =
        [
            new() { Namespace = "rdk", Type = "component", Subtype = "motor", Name = "m1" }
        ];

        /// <summary>The last request each recording RobotService method received, keyed by method name.</summary>
        public ConcurrentDictionary<string, IMessage> RobotRequests { get; } = new();

        /// <summary>The response a recording RobotService method returns, keyed by method name. Defaults to empty.</summary>
        public ConcurrentDictionary<string, IMessage> RobotResponses { get; } = new();

        /// <summary>The error a recording RobotService method throws, keyed by method name.</summary>
        public ConcurrentDictionary<string, RpcException> RobotErrors { get; } = new();
    }

    internal sealed class FakeRobotService(FakeMachineState state) : RobotService.RobotServiceBase
    {
        public override Task<ResourceNamesResponse> ResourceNames(ResourceNamesRequest request, ServerCallContext context)
        {
            var response = new ResourceNamesResponse();
            response.Resources.AddRange(state.Resources);
            return Task.FromResult(response);
        }

        public override Task<StartSessionResponse> StartSession(StartSessionRequest request, ServerCallContext context)
        {
            Interlocked.Increment(ref state.StartSessionCalls);
            if (!state.SessionsSupported)
                throw new RpcException(new Status(StatusCode.Unimplemented, "no sessions"));
            var id = $"{state.Name}-session-{Interlocked.Increment(ref state.SessionsIssued)}";
            return Task.FromResult(new StartSessionResponse
            {
                Id = id,
                HeartbeatWindow = Duration.FromTimeSpan(state.HeartbeatWindow)
            });
        }

        public override Task<SendSessionHeartbeatResponse> SendSessionHeartbeat(SendSessionHeartbeatRequest request,
            ServerCallContext context)
        {
            Interlocked.Increment(ref state.HeartbeatCalls);
            return Task.FromResult(new SendSessionHeartbeatResponse());
        }

        private Task<TResponse> Record<TResponse>(IMessage request, [CallerMemberName] string method = "")
            where TResponse : IMessage, new()
        {
            state.RobotRequests[method] = request;
            if (state.RobotErrors.TryGetValue(method, out var error))
                throw error;
            return Task.FromResult(state.RobotResponses.TryGetValue(method, out var response)
                ? (TResponse)response
                : new TResponse());
        }

        public override Task<StopAllResponse> StopAll(StopAllRequest request, ServerCallContext context) =>
            Record<StopAllResponse>(request);

        public override Task<LogResponse> Log(LogRequest request, ServerCallContext context) =>
            Record<LogResponse>(request);

        public override Task<TransformPoseResponse> TransformPose(TransformPoseRequest request,
            ServerCallContext context) => Record<TransformPoseResponse>(request);

        public override Task<GetPoseResponse> GetPose(GetPoseRequest request, ServerCallContext context) =>
            Record<GetPoseResponse>(request);

        public override Task<GetModelsFromModulesResponse> GetModelsFromModules(GetModelsFromModulesRequest request,
            ServerCallContext context) => Record<GetModelsFromModulesResponse>(request);

        public override Task<GetMachineStatusResponse> GetMachineStatus(GetMachineStatusRequest request,
            ServerCallContext context) => Record<GetMachineStatusResponse>(request);

        public override Task<GetVersionResponse> GetVersion(GetVersionRequest request, ServerCallContext context) =>
            Record<GetVersionResponse>(request);

        public override Task<ShutdownResponse> Shutdown(ShutdownRequest request, ServerCallContext context) =>
            Record<ShutdownResponse>(request);

        public override Task<RestartModuleResponse> RestartModule(RestartModuleRequest request,
            ServerCallContext context) => Record<RestartModuleResponse>(request);

        public override Task<UploadDataFromPathResponse> UploadDataFromPath(UploadDataFromPathRequest request,
            ServerCallContext context) => Record<UploadDataFromPathResponse>(request);
    }

    internal sealed class FakeMotorService(FakeMachineState state) : MotorService.MotorServiceBase
    {
        private static string? SessionId(ServerCallContext context) => context.RequestHeaders.GetValue("viam-sid");

        public override Task<SetPowerResponse> SetPower(SetPowerRequest request, ServerCallContext context)
        {
            state.Calls.Enqueue((nameof(SetPower), SessionId(context)));
            if (state.ExpireNextSetPower)
            {
                state.ExpireNextSetPower = false;
                throw new RpcException(new Status(StatusCode.InvalidArgument, "SESSION_EXPIRED"));
            }

            return Task.FromResult(new SetPowerResponse());
        }

        public override Task<GetPositionResponse> GetPosition(GetPositionRequest request, ServerCallContext context)
        {
            state.Calls.Enqueue((nameof(GetPosition), SessionId(context)));
            return Task.FromResult(new GetPositionResponse { Position = 1 });
        }
    }

    /// <summary>
    /// An in-process gRPC server (Kestrel over HTTP/2 cleartext on a random loopback port) hosting fake Robot and
    /// Motor services.
    /// </summary>
    internal sealed class FakeMachineServer : IAsyncDisposable
    {
        private readonly WebApplication _app;

        public FakeMachineState State { get; }
        public Uri Address { get; }

        private FakeMachineServer(WebApplication app, FakeMachineState state, Uri address)
        {
            _app = app;
            State = state;
            Address = address;
        }

        public static async Task<FakeMachineServer> StartAsync(FakeMachineState? state = null)
        {
            state ??= new FakeMachineState();
            var builder = WebApplication.CreateSlimBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(o =>
                o.Listen(IPAddress.Loopback, 0, l => l.Protocols = HttpProtocols.Http2));
            builder.Services.AddGrpc();
            builder.Services.AddSingleton(state);
            var app = builder.Build();
            app.MapGrpcService<FakeRobotService>();
            app.MapGrpcService<FakeMotorService>();
            await app.StartAsync();
            var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!
                .Addresses.First();
            return new FakeMachineServer(app, state, new Uri(address));
        }

        public async ValueTask DisposeAsync()
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
        }
    }
}
