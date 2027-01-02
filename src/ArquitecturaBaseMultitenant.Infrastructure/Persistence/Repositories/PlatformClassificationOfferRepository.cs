using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

/// <summary>Una autorización por pedido. Cada escritura bloquea la operación antes de leerla, igual que el libro de consumo.</summary>
internal sealed class PlatformClassificationOfferRepository(ApplicationDbContext db) : IPlatformClassificationOfferRepository
{
    public async Task<bool> TryAddAsync(PlatformClassificationOfferRow row, CancellationToken ct)
    {
        var operationId = row.Tariff.Quote.OperationId;
        if (await LockAsync(operationId, ct) is not null) return false;
        db.Add(PlatformClassificationOffer.From(row));
        return true;
    }

    public Task<string?> FindGenerationAsync(Guid operationId, Guid attemptId, CancellationToken ct) =>
        db.Set<PlatformClassificationOffer>().AsNoTracking()
            .Where(row => row.OperationId == operationId && row.AttemptId == attemptId)
            .Select(row => row.GenerationId).SingleOrDefaultAsync(ct);

    public async Task<bool> SetGenerationAsync(Guid operationId, Guid attemptId, string generationId, CancellationToken ct) =>
        await LockAsync(operationId, ct) is { } row && row.AttemptId == attemptId && row.TryTrackGeneration(generationId);

    public async Task ConfirmAsync(OpenRouterReceiptReading receipt, CancellationToken ct)
    {
        var row = await LockAsync(receipt.Quote.OperationId, ct)
            ?? throw new InvalidOperationException("Classification offer not found.");
        row.Confirm(receipt);
    }

    private async Task<PlatformClassificationOffer?> LockAsync(Guid operationId, CancellationToken ct)
    {
        db.RequireTransaction();
        await db.AcquireAdvisoryLocksAsync([$"classification:operation:{operationId:N}"], ct);
        var rows = db.Set<PlatformClassificationOffer>();
        // El mismo alcance pudo leerla antes del bloqueo.
        if (rows.Local.SingleOrDefault(row => row.OperationId == operationId) is { } tracked)
        {
            await db.Entry(tracked).ReloadAsync(ct);
            return tracked;
        }

        return await rows.AsTracking().SingleOrDefaultAsync(row => row.OperationId == operationId, ct);
    }
}
