using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;

internal sealed class FormSettingsRepository(ApplicationDbContext context, ITenantContext tenant) : IFormSettingsRepository
{
    public async Task<FormPlatformSettings?> GetPlatformForUpdateAsync(uint expectedVersion, CancellationToken ct)
    {
        context.RequireTransaction();
        await context.AcquireAdvisoryLocksAsync(["global:forms-settings"], ct);
        var row = await context.Set<FormPlatformSettings>().FindAsync([FormPlatformSettings.SingletonId], ct);
        CheckRevision(row, expectedVersion);
        return row;
    }

    public async Task<FormOrganizationSettings?> GetOrganizationForUpdateAsync(uint expectedVersion, CancellationToken ct)
    {
        context.RequireTransaction();
        var organization = tenant.RequiredTenantId;
        await context.AcquireAdvisoryLocksAsync([AdvisoryLockKeys.For(organization, "forms-settings", "singleton")], ct);
        var row = await context.Set<FormOrganizationSettings>().SingleOrDefaultAsync(settings => settings.TenantId == organization, ct);
        CheckRevision(row, expectedVersion);
        return row;
    }

    public void Add(FormPlatformSettings settings) => AddSettings(settings);
    public void Add(FormOrganizationSettings settings) { _ = tenant.RequiredTenantId; AddSettings(settings); }
    public void MarkUpdated(FormPlatformSettings settings) => MarkSettingsUpdated(settings);
    public void MarkUpdated(FormOrganizationSettings settings) { _ = tenant.RequiredTenantId; MarkSettingsUpdated(settings); }

    private void CheckRevision(IVersioned? settings, uint expectedVersion)
    {
        if ((settings?.Version ?? 0) != expectedVersion) throw new ConcurrencyConflictException();
        if (settings is not null) context.Entry((object)settings).Property(nameof(IVersioned.Version)).OriginalValue = expectedVersion;
    }

    private void AddSettings(Entity settings)
    {
        context.RequireTransaction();
        context.Add(settings);
    }

    private void MarkSettingsUpdated(Entity settings)
    {
        context.RequireTransaction();
        context.Entry(settings).State = EntityState.Modified;
    }
}
