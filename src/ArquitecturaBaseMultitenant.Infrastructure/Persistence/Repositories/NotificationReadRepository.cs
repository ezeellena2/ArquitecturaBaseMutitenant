using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

/// <summary>Guarda y borra qué avisos abrió cada cuenta. La aplicación no puede editar estas filas.</summary>
internal sealed class NotificationReadRepository(ApplicationDbContext context) : INotificationReadRepository
{
    public void Add(NotificationRead read)
    {
        context.RequireTransaction();
        context.NotificationReads.Add(read);
    }

    public async Task DeleteAsync(Guid userId, string notificationId, CancellationToken cancellationToken)
    {
        context.RequireTransaction();
        await context.Database.ExecuteSqlAsync($"""
            DELETE FROM identity."NotificationReads" WHERE "UserId" = {userId} AND "NotificationId" = {notificationId}
            """, cancellationToken);
    }

    /// <summary>
    /// Un borrado por condición, en la transacción de la baja: si la limpieza de 90 días borra a la vez alguna de estas
    /// filas, la baja la saltea. Cargarlas y borrarlas al guardar chocaba (<c>DbUpdateConcurrencyException</c>) con una que
    /// ya no estaba. Sin auditoría ni soft delete, como <see cref="DeleteExpiredAsync"/>.
    /// </summary>
    public async Task DeleteForAccountAsync(Guid userId, CancellationToken cancellationToken)
    {
        context.RequireTransaction();
        await context.Database.ExecuteSqlAsync($"""
            DELETE FROM identity."NotificationReads" WHERE "UserId" = {userId}
            """, cancellationToken);
    }

    /// <summary>
    /// Sin <c>FOR UPDATE</c>: mt_app no edita estas filas, solo las lee, suma y borra. Dos limpiezas a la vez se esperan
    /// en el borrado y la segunda saltea lo que ya no está.
    /// </summary>
    public Task<int> DeleteExpiredAsync(DateTime beforeUtc, int batchSize, CancellationToken cancellationToken)
    {
        context.RequireTransaction();
        return context.Database.ExecuteSqlAsync($"""
            DELETE FROM identity."NotificationReads" WHERE "Id" IN (
                SELECT "Id" FROM identity."NotificationReads" WHERE "ReadAtUtc" < {beforeUtc}
                ORDER BY "ReadAtUtc", "Id" LIMIT {batchSize})
            """, cancellationToken);
    }
}
