using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>
/// La conversación leída con <c>FOR UPDATE</c>, igual en la organización y en Plataforma: se recarga para ver lo último que se
/// guardó y, si el pedido trae versión, la compara con la de la base. Cada repositorio arma su consulta, con su esquema y su filtro.
/// </summary>
internal static class WhatsAppChatForUpdate
{
    internal static async Task<T?> MessageByAuthorAsync<T>(IQueryable<T> message, Func<Guid, CancellationToken, Task> lockAuthor,
        CancellationToken ct) where T : WhatsAppChatMessageBase
    {
        // Todavía no se carga la entidad: después del lock hay que ver si la baja ya quitó el autor.
        var author = await message.Select(row => row.AuthorUserId).SingleOrDefaultAsync(ct);
        if (author is { } authorId) await lockAuthor(authorId, ct);
        return await message.SingleOrDefaultAsync(ct);
    }

    internal static async Task<T?> SingleAsync<T>(ApplicationDbContext context, IQueryable<T> lockedRows, uint? expectedVersion,
        CancellationToken ct) where T : WhatsAppChatBase
    {
        var rows = await lockedRows.ToArrayAsync(ct);
        var chat = rows.SingleOrDefault();
        if (chat is null) return null;
        await context.Entry(chat).ReloadAsync(ct);
        if (expectedVersion is { } version)
        {
            if (chat.Version != version) throw new ConcurrencyConflictException();
            context.Entry(chat).Property(value => value.Version).OriginalValue = version;
        }
        return chat;
    }
}
