using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

internal sealed class FormSettingsReader(ApplicationDbContext context, ITenantContext tenant) : IFormSettingsReader
{
    public Task<FormPlatformSettingsRow?> FindPlatformAsync(CancellationToken ct) => context.Set<FormPlatformSettings>().AsNoTracking()
        .Where(settings => settings.Id == FormPlatformSettings.SingletonId)
        .Select(settings => new FormPlatformSettingsRow(settings.MaxFileMiB, settings.Version)).SingleOrDefaultAsync(ct);

    public Task<FormOrganizationSettingsRow?> FindOrganizationAsync(CancellationToken ct)
    {
        var organization = tenant.RequiredTenantId;
        return context.Set<FormOrganizationSettings>().AsNoTracking().Where(settings => settings.TenantId == organization)
            .Select(settings => new FormOrganizationSettingsRow(settings.MaxFileMiB, settings.Version)).SingleOrDefaultAsync(ct);
    }
}
