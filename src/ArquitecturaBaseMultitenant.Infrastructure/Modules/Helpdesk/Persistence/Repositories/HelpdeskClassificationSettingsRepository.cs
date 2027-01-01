using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Repositories;

/// <summary>Los dos importes comparten versión y bloqueo con la configuración de Soporte.</summary>
internal sealed class HelpdeskClassificationSettingsRepository(ApplicationDbContext db) : IHelpdeskClassificationSettingsRepository
{
    public async Task<HelpdeskClassificationSettingsRow?> ReadAsync(uint expectedVersion, CancellationToken ct)
    {
        var row = await db.Set<HelpdeskSettings>().AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == HelpdeskSettings.SingletonId, ct);
        if ((row?.Version ?? 0) != expectedVersion) throw new ConcurrencyConflictException();
        var code = CurrencyCode.Create(HelpdeskTexts.Get("Classification.BillingCurrency", CultureInfo.InvariantCulture));
        if (code.IsFailure) return null;
        return new(code.Value, row?.DailyClassificationBudget, row?.MonthlyClassificationBudget);
    }

    public void Set(HelpdeskSettings locked, HelpdeskClassificationSettingsRow settings)
    {
        db.RequireTransaction();
        locked.SetClassificationBudgets(settings.Daily, settings.Monthly);
    }
}
