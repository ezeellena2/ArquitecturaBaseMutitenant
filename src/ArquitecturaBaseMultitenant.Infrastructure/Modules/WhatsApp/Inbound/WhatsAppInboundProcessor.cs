using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Inbound;

internal sealed class WhatsAppInboundProcessor(
    WhatsAppInboundSignal signal,
    IServiceScopeFactory scopes,
    IOptions<WhatsAppOptions> options,
    IEnumerable<IKeyRingReadiness> keyRings,
    TimeProvider clock,
    ILogger<WhatsAppInboundProcessor> logger,
    WhatsAppInboundDrain? drain = null)
    : PeriodicWorker(TimeSpan.FromSeconds(options.Value.InboundPollSeconds), clock, logger)
{
    private readonly WhatsAppInboundDrain _drain = drain
        ?? new WhatsAppInboundDrain(scopes, options, keyRings, clock, NullLogger<WhatsAppInboundDrain>.Instance);

    protected override bool Enabled => options.Value.ProcessInboundInBackground;

    internal Task<int> ProcessPendingAsync(CancellationToken ct) => _drain.ProcessPendingAsync(ct);

    internal Task<(int Claimed, int Processed)> ProcessBatchAsync(CancellationToken ct) => _drain.ProcessBatchAsync(ct);

    protected override Task RunIterationAsync(CancellationToken ct) => _drain.DrainAsync(ct);

    protected override async ValueTask<bool> WaitForNextIterationAsync(PeriodicTimer timer, CancellationToken ct)
    {
        await signal.WaitAsync(TimeSpan.FromSeconds(options.Value.InboundPollSeconds), Clock, ct);
        return !ct.IsCancellationRequested;
    }
}
