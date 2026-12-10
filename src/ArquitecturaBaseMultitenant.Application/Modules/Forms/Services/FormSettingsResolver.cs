using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Services.Features;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormSettingsResolver(IFormSettingsReader reader, ModuleLimitResolver limits, ITenantContext tenant)
{
    public Task<ModuleLimitCeiling> OrganizationCeilingAsync(CancellationToken ct) =>
        limits.ResolveAsync(FormsModuleLimitContributor.MaxFileMiBKey, tenant.RequiredTenantId, ct);

    public async Task<FormOrganizationSettingsResponse> ReadOrganizationAsync(CancellationToken ct)
    {
        var row = await reader.FindOrganizationAsync(ct);
        var ceiling = await OrganizationCeilingAsync(ct);
        return new(row?.MaxFileMiB ?? ceiling.Effective(null), ceiling.Count!.Value, row?.Version ?? 0);
    }

    public async Task<int> EffectiveMaxFileMiBAsync(CancellationToken ct)
    {
        var row = await reader.FindOrganizationAsync(ct);
        return (await OrganizationCeilingAsync(ct)).Effective(row?.MaxFileMiB);
    }
}
