using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>Se relee el origen autorizado en cada fase, también cuando ya hay una reserva en otra instancia.</summary>
internal sealed class PlatformClassificationOfferReader(ApplicationDbContext db) : IPlatformClassificationOfferReader
{
    public async Task<PlatformClassificationOfferRow?> FindAsync(Guid organizationId, Guid operationId, CancellationToken ct)
    {
        if (organizationId == Guid.Empty || operationId == Guid.Empty) return null;
        var row = await db.Set<PlatformClassificationOffer>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.OperationId == operationId && x.OrganizationId == organizationId, ct);
        return row?.Read();
    }

    public async Task<PlatformClassificationReceiptRow?> FindReceiptAsync(Guid operationId, Guid attemptId, CancellationToken ct)
    {
        if (operationId == Guid.Empty || attemptId == Guid.Empty) return null;
        var row = await db.Set<PlatformClassificationOffer>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.OperationId == operationId && x.AttemptId == attemptId && x.CanReconcile, ct);
        if (row is not { Reference: { } reference, Confirmed: { } amount }) return null;
        var quote = row.Read().Tariff.Quote;
        var attempt = new OpenRouterUsageAttempt(operationId, attemptId, quote.Binding);
        return new(new(quote, new(attempt, reference, new(amount, quote.Maximum.Currency)), true, true));
    }
}
