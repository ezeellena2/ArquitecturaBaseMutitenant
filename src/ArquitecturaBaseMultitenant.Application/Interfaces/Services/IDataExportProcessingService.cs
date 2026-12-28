using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Prepara y retira copias personales. Al arrancar recupera trabajos pendientes por páginas.</summary>
public interface IDataExportProcessingService : IQueuedMessageConsumer<PrepareDataExport>, IQueuedMessageConsumer<ExpireDataExport>
{
    Task<Result<Guid?>> ResumeAsync(DateTime startedAtUtc, Guid? after, CancellationToken ct);
}
