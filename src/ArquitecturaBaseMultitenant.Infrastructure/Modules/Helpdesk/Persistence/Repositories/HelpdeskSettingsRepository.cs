using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Repositories;

/// <summary>Serializa el primer guardado aun sin fila y comprueba la versión que editó el operador.</summary>
internal sealed class HelpdeskSettingsRepository(ApplicationDbContext context) : IHelpdeskSettingsRepository
{
    public async Task<HelpdeskSettings?> GetForUpdateAsync(uint expectedVersion, CancellationToken ct)
    {
        context.RequireTransaction();
        await context.AcquireAdvisoryLocksAsync(["global:helpdesk-settings"], ct);
        var row = await context.Set<HelpdeskSettings>().FindAsync([HelpdeskSettings.SingletonId], ct);
        if ((row?.Version ?? 0) != expectedVersion) throw new ConcurrencyConflictException();
        if (row is not null) context.Entry(row).Property(settings => settings.Version).OriginalValue = expectedVersion;
        return row;
    }

    public void Add(HelpdeskSettings row)
    {
        context.RequireTransaction();
        context.Set<HelpdeskSettings>().Add(row);
    }

    public void MarkUpdated(HelpdeskSettings row)
    {
        context.RequireTransaction();
        context.Entry(row).State = EntityState.Modified;
    }
}
