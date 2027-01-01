using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Features;

/// <summary>Protege la apertura y la entrega del mismo archivo aunque cambien el acceso o la exportación vigente.</summary>
internal sealed class ModuleDataExportGuard(IModuleDataExporter exporter, ITenantContext tenant, ICurrentUser user)
{
    internal bool Allows(ModuleDataExport expected, ModuleDataExportAccess? access) =>
        access is { Retained: true, HasFullScope: true } && access.Current == expected
        && expected.Cycle.IsValid && expected.Cycle.Key == exporter.Key
        && tenant.TenantKind == TenantKind.Business && tenant.TenantId == expected.Cycle.TenantId
        && user is { Access: Access.Business, IntegrationCredentialId: null } && user.UserId == expected.UserId
        && expected.UserId != Guid.Empty && expected.UserId == access.UserId
        && expected.PeriodId != Guid.Empty && expected.PeriodId == access.PeriodId
        && expected.ExportId != Guid.Empty && expected.StoredFileId != Guid.Empty
        && access.Permissions.Contains(Permissions.Modules.Manage) && exporter.CanExport(access);

    internal async Task<Stream?> OpenAsync(ModuleDataExport expected,
        Func<CancellationToken, Task<ModuleDataExportAccess?>> readCurrent,
        Func<Guid, CancellationToken, Task<Stream?>> openStoredFile, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!Allows(expected, await readCurrent(ct))) return null;
        var stream = await openStoredFile(expected.StoredFileId, ct);
        if (stream is null) return null;
        var deliver = false;
        try
        {
            var current = await readCurrent(ct);
            ct.ThrowIfCancellationRequested();
            deliver = Allows(expected, current);
            return deliver ? stream : null;
        }
        finally
        {
            if (!deliver) await stream.DisposeAsync();
        }
    }
}
