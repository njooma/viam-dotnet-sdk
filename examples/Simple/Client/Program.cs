using Microsoft.Extensions.Logging;

using Viam.Client.Clients;
using Viam.Client.Dialing;

if (args.Length < 1)
{
    throw new ArgumentException("must supply grpc address, e.g. http://localhost:8080");
}

var grpcAddress = args[0];
using var loggerFactory = LoggerFactory.Create(builder => builder.AddSimpleConsole(options =>
{
    options.SingleLine = true;
}).SetMinimumLevel(LogLevel.Information));
var logger = loggerFactory.CreateLogger<Program>();

// Dial the machine directly over gRPC, without WebRTC or credentials. An http:// address dials insecurely.
var dialOpts = DialOptions.FromAddress(grpcAddress)
    .WithLogging(loggerFactory)
    .SetDisableWebRtc();

await using var machine = await MachineClient.CreateFromDialOptions(dialOpts);
var resourceNames = await machine.ResourceNamesAsync();
logger.LogInformation("Resource Names: {ResourceNames}", string.Join(",", resourceNames.Select(x => x.Name)));
