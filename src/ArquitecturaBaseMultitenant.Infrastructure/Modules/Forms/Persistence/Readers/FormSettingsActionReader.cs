using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

/// <summary>Proyecta solo los valores actuales de la organización. Sin fila, aplica el límite inicial de la pantalla.</summary>
internal sealed class FormSettingsActionReader(IFormSettingsReader settings, IFormFileLimitPolicy limits) : IFormSettingsActionReader
{
    public async Task<FormOrganizationSettingsRow> ReadOrganizationAsync(CancellationToken ct) =>
        await settings.FindOrganizationAsync(ct) ?? new((await limits.OrganizationCeilingAsync(ct)).Effective(null), 0);
}
