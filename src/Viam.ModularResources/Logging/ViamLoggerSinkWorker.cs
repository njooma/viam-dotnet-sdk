using Viam.Common.V1;
using Viam.Core.Clients;

namespace Viam.ModularResources.Logging
{
    /// <summary>
    /// Forwards the module's logs to viam-server in batches once the module is connected to its parent.
    /// </summary>
    internal sealed class ViamLoggerSinkWorker(ViamLoggerProvider logProvider, ViamLoggerProviderOptions options, IMachineClientAccessor clientAccessor) : BackgroundService
    {
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // Logs written before the parent connection exists stay buffered in the provider's channel.
            MachineClientBase machineClient;
            try
            {
                machineClient = await clientAccessor.GetAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            var buffer = new List<LogEntry>(Math.Max(1, options.MaxBatchSize));
            try
            {
                while (await logProvider.Reader.WaitToReadAsync(stoppingToken).ConfigureAwait(false))
                {
                    FillBatch(logProvider, buffer, options.MaxBatchSize);
                    await SafeSendAsync(machineClient, buffer, stoppingToken).ConfigureAwait(false);
                    buffer.Clear();
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
            }
            finally
            {
                // Final drain on shutdown.
                while (logProvider.Reader.TryRead(out var item))
                    buffer.Add(item);
                if (buffer.Count > 0)
                    await SafeSendAsync(machineClient, buffer, CancellationToken.None).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Take every log entry that is already waiting, up to <paramref name="maxBatchSize"/>, so a burst of logs is
        /// sent in one call rather than one call per entry.
        /// </summary>
        internal static void FillBatch(ViamLoggerProvider provider, List<LogEntry> buffer, int maxBatchSize)
        {
            var limit = Math.Max(1, maxBatchSize);
            while (buffer.Count < limit && provider.Reader.TryRead(out var entry))
                buffer.Add(entry);
        }

        private static async Task SafeSendAsync(MachineClientBase machineClient, List<LogEntry> items, CancellationToken ct)
        {
            ViamLoggerProvider.SuppressForwarding.Value = true;
            try
            {
                await machineClient.LogAsync(items, ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                // Can't log this through ILogger without it being forwarded again; viam-server captures stderr.
                await Console.Error.WriteLineAsync($"Failed to send {items.Count} log entries to viam-server: {ex.Message}");
            }
            finally
            {
                ViamLoggerProvider.SuppressForwarding.Value = false;
            }
        }
    }
}
