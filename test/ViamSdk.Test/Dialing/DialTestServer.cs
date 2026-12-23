using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Grpc.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Proto.Rpc.V1;
using Viam.Core.Test.Clients;
using Viam.Robot.V1;

namespace Viam.Core.Test.Dialing
{
    /// <summary>
    /// What a <see cref="DialTestServer"/> saw, and hooks to make it misbehave.
    /// </summary>
    internal sealed class DialTestRecorder
    {
        public ConcurrentQueue<(string Path, string? Authorization)> Requests { get; } = new();
        public ConcurrentQueue<string> AuthenticatedEntities { get; } = new();
        public int ResourceNamesCalls;

        /// <summary>
        /// Runs before each ResourceNames call is answered, with the 1-based call number. Throw to fail the call.
        /// </summary>
        public Func<int, Task>? BeforeResourceNames { get; set; }
    }

    internal sealed class RecordingRobotService(FakeMachineState state, DialTestRecorder recorder)
        : RobotService.RobotServiceBase
    {
        private readonly FakeRobotService _inner = new(state);

        public override async Task<ResourceNamesResponse> ResourceNames(ResourceNamesRequest request,
            ServerCallContext context)
        {
            var call = Interlocked.Increment(ref recorder.ResourceNamesCalls);
            if (recorder.BeforeResourceNames != null)
                await recorder.BeforeResourceNames(call).WaitAsync(context.CancellationToken);
            return await _inner.ResourceNames(request, context);
        }

        public override Task<StartSessionResponse> StartSession(StartSessionRequest request,
            ServerCallContext context) => _inner.StartSession(request, context);

        public override Task<SendSessionHeartbeatResponse> SendSessionHeartbeat(SendSessionHeartbeatRequest request,
            ServerCallContext context) => _inner.SendSessionHeartbeat(request, context);
    }

    internal sealed class FakeAuthService(DialTestRecorder recorder) : AuthService.AuthServiceBase
    {
        public const string IssuedToken = "issued-token";

        public override Task<AuthenticateResponse> Authenticate(AuthenticateRequest request, ServerCallContext context)
        {
            recorder.AuthenticatedEntities.Enqueue(request.Entity);
            return Task.FromResult(new AuthenticateResponse { AccessToken = IssuedToken });
        }
    }

    /// <summary>
    /// An in-process Kestrel gRPC server on loopback, over plaintext HTTP/2 or TLS, hosting a recording Robot service
    /// and a fake Auth service. Records the authorization header of every request.
    /// </summary>
    internal sealed class DialTestServer : IAsyncDisposable
    {
        private readonly WebApplication _app;

        public FakeMachineState State { get; }
        public DialTestRecorder Recorder { get; }
        public int Port { get; }

        private DialTestServer(WebApplication app, FakeMachineState state, DialTestRecorder recorder, int port)
        {
            _app = app;
            State = state;
            Recorder = recorder;
            Port = port;
        }

        public static async Task<DialTestServer> StartAsync(FakeMachineState? state = null,
            DialTestRecorder? recorder = null, int port = 0, X509Certificate2? certificate = null)
        {
            state ??= new FakeMachineState();
            recorder ??= new DialTestRecorder();
            var builder = WebApplication.CreateSlimBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(o => o.Listen(IPAddress.Loopback, port, l =>
            {
                l.Protocols = HttpProtocols.Http2;
                if (certificate != null)
                    l.UseHttps(certificate);
            }));
            builder.Services.AddGrpc();
            builder.Services.AddSingleton(state);
            builder.Services.AddSingleton(recorder);
            var app = builder.Build();
            app.Use(async (context, next) =>
            {
                var authorization = context.Request.Headers.Authorization.ToString();
                recorder.Requests.Enqueue((context.Request.Path, authorization.Length == 0 ? null : authorization));
                await next(context);
            });
            app.MapGrpcService<RecordingRobotService>();
            app.MapGrpcService<FakeAuthService>();
            await app.StartAsync();
            var address = new Uri(app.Urls.First());
            return new DialTestServer(app, state, recorder, address.Port);
        }

        /// <summary>
        /// A loopback port that nothing is listening on (at least for now).
        /// </summary>
        public static int FreePort()
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }

        public static X509Certificate2 CreateSelfSignedCertificate()
        {
            using var key = RSA.Create(2048);
            var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256,
                RSASignaturePadding.Pkcs1);
            using var ephemeral = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1),
                DateTimeOffset.UtcNow.AddDays(1));
            // Round-trip through PKCS#12 so the key is usable by the TLS stack on every platform.
            return X509CertificateLoader.LoadPkcs12(ephemeral.Export(X509ContentType.Pkcs12), null);
        }

        public async ValueTask DisposeAsync()
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
        }
    }
}
