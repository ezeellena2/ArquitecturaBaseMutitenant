using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormDocumentRetentionPolicy
{
    Task<FormDocumentLimits> EffectiveDocumentLimitsAsync(CancellationToken ct);
}
