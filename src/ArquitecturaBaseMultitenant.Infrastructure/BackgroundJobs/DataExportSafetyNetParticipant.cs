using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>Al arrancar o recuperar el transporte, repone señales pendientes y vencimientos futuros desde la base.</summary>
internal sealed class DataExportSafetyNetParticipant(IServiceScopeFactory scopes, TimeProvider clock,
    ILogger<DataExportSafetyNetParticipant> logger) : IBackgroundSafetyNetParticipant
{
    public async Task RunAsync(DateTime? startedAtUtc, CancellationToken cancellationToken)
    {
        if (startedAtUtc is null) return;
        Guid? after = null;
        if (!await CleanupDrain.RunAsync(clock, [ResumePageAsync], cancellationToken))
            CleanupDrain.LogUnfinished(logger, nameof(DataExportSafetyNetParticipant));

        async Task<bool> ResumePageAsync(CancellationToken ct)
        {
            await using var scope = scopes.CreateAsyncScope();
            var service = scope.ServiceProvider.GetRequiredService<IDataExportProcessingService>();
            var result = await service.ResumeAsync(startedAtUtc.Value, after, ct);
            if (result.IsFailure) throw new InvalidOperationException(result.Error.Code);
            after = result.Value;
            return after.HasValue;
        }
    }
}
