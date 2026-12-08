using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms;

/// <summary>
/// Worker periódico heredado de publicación de Formularios: delega en <see cref="IFormPublicationRunner"/> hasta su retiro
/// en <c>B12</c> (KAN-427).
/// </summary>
internal sealed class FormPublicationWorker(
    IServiceScopeFactory scopes,
    IEnumerable<IKeyRingReadiness> keyRings,
    IFormPublicationRunner runner,
    IOptions<FormsOptions> options,
    TimeProvider clock,
    ILogger<FormPublicationWorker> logger) : PeriodicWorker(options.Value.PublicationWorkerInterval, clock, logger)
{
    private const int BatchSize = 10;

    protected override bool Enabled => options.Value.PublicationWorkerEnabled;

    protected override async Task RunIterationAsync(CancellationToken stoppingToken)
    {
        foreach (var keyRing in keyRings)
        {
            if (!await keyRing.MatchesAsync(stoppingToken)) return;
        }

        IReadOnlyList<FormPublicationWorkRow> ready;
        await using (var discovery = scopes.CreateAsyncScope())
        {
            var repository = discovery.ServiceProvider.GetRequiredService<IFormPublicationRepository>();
            ready = await repository.ListReadyAsync(Clock.GetUtcNow().UtcDateTime, BatchSize, stoppingToken);
        }

        foreach (var candidate in ready)
        {
            stoppingToken.ThrowIfCancellationRequested();
            try
            {
                await runner.RunAsync(candidate.PublicationId, stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                ExceptionLog.Write(Logger, nameof(FormPublicationWorker), exception);
            }
        }
    }
}
