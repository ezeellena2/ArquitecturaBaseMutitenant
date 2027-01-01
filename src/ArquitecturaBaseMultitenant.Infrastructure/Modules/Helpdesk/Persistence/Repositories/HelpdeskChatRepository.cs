using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Repositories;

/// <summary>El bloqueo del chat serializa la entrada. La confirmación y el pedido comparten la transacción de alta.</summary>
internal sealed class HelpdeskChatRepository(ApplicationDbContext db, TimeProvider clock) : IHelpdeskChatRepository
{
    private DbSet<HelpdeskChatEntry> Steps => db.Set<HelpdeskChatEntry>();

    public Task<bool> SeenAsync(Guid chatId, Guid messageId, CancellationToken ct) =>
        Steps.AnyAsync(row => row.Id == messageId && row.ChatId == chatId, ct);

    public void StageVerification(Guid chatId, Guid messageId)
    {
        db.RequireTransaction();
        Steps.Add(new(messageId, chatId, null, null, clock.GetUtcNow().UtcDateTime.AddHours(24)));
    }

    public Task<bool> IsVerificationAsync(Guid chatId, Guid messageId, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return Steps.AnyAsync(row => row.Id == messageId && row.ChatId == chatId && row.IsVerification && row.ExpiresAtUtc > now, ct);
    }

    public Task<bool> CompletedAsync(Guid chatId, Guid draftId, CancellationToken ct) =>
        Steps.AnyAsync(row => row.ChatId == chatId && row.ProtectedDraft != null && row.CompletedDraftId == draftId, ct);

    public Task<HelpdeskChatCheckpoint?> ReadAsync(Guid chatId, CancellationToken ct) =>
        Steps.AsNoTracking().Where(row => row.ChatId == chatId && row.ProtectedDraft != null)
            .Select(row => new HelpdeskChatCheckpoint(row.Id, row.ProtectedDraft!)).SingleOrDefaultAsync(ct);

    public async Task StageAsync(Guid chatId, Guid? userId, Guid messageId, string protectedDraft, DateTime expiresAtUtc, CancellationToken ct)
    {
        db.RequireTransaction();
        await SaveConfirmationAsync(Steps.Where(row => row.ChatId == chatId && row.ProtectedDraft != null), null, ct);
        Steps.Add(new(messageId, chatId, userId, protectedDraft, expiresAtUtc));
    }

    public async Task<bool> CompleteAsync(Guid chatId, Guid messageId, Guid draftId, Guid userId, CancellationToken ct)
    {
        db.RequireTransaction();
        var now = clock.GetUtcNow().UtcDateTime;
        var active = Steps.Where(row => row.ChatId == chatId && row.Id == messageId && row.UserId == userId
            && row.ProtectedDraft != null && row.CompletedDraftId == null && row.ExpiresAtUtc > now);
        return await SaveConfirmationAsync(active, draftId, ct) == 1;
    }

    // Al reemplazar un paso, liberar a la vez su referencia de confirmación y el único sobre activo del chat.
    private static Task<int> SaveConfirmationAsync(IQueryable<HelpdeskChatEntry> steps, Guid? draftId, CancellationToken ct) =>
        steps.ExecuteUpdateAsync(update =>
        {
            update.SetProperty(row => row.CompletedDraftId, draftId);
            if (draftId is null) update.SetProperty(row => row.ProtectedDraft, (string?)null);
        }, ct);

    public Task<int> RemoveExpiredAsync(DateTime nowUtc, int take, CancellationToken ct) =>
        RemoveAsync(Steps.Where(row => row.ExpiresAtUtc <= nowUtc).OrderBy(row => row.ExpiresAtUtc)
            .ThenBy(row => row.Id).Take(take), ct);

    public Task ForgetAsync(Guid userId, CancellationToken ct) =>
        RemoveAsync(Steps.Where(row => row.UserId == userId), ct);

    private Task<int> RemoveAsync(IQueryable<HelpdeskChatEntry> steps, CancellationToken ct)
    {
        db.RequireTransaction();
        return steps.ExecuteDeleteAsync(ct);
    }
}
