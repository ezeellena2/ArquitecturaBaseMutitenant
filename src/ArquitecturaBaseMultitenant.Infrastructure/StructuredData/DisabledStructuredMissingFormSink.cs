using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;

namespace ArquitecturaBaseMultitenant.Infrastructure.StructuredData;

internal sealed class DisabledStructuredMissingFormSink : IStructuredMissingFormSink
{
    public Task RecordAsync(StructuredMissingForm missingForm, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }
}
