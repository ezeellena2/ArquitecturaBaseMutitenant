using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Identity.Deletion;

/// <summary>
/// Saca de la cola lo pendiente de una cuenta al pedir o ejecutar su baja, para que no se envíe después, y solo el aviso que la anunció
/// al cancelarla. Al ejecutarla actúa sobre el tramo global de la transacción del worker.
/// </summary>
internal sealed class OutboxDeletionParticipant(ApplicationDbContext database) : AccountDeletionParticipant
{
    /// <summary>El aviso se encola en la misma transacción que fija la fecha del pedido, un momento después.</summary>
    private static readonly TimeSpan RequestNoticeWindow = TimeSpan.FromMinutes(1);

    public override Task OnRequestedAsync(AccountDeletionContext context, CancellationToken ct) => ExecuteAsync(context, ct);

    /// <summary>
    /// «Pediste borrar tu cuenta» en reintento saldría después de «Cancelaste el borrado», que se encola tras los participantes. Es el
    /// aviso sin organización (<c>AccountNotice.IsAboutDeletion</c>) que se encoló junto con el pedido. Lo demás que le llegó durante la
    /// gracia sigue, porque la cuenta se queda: la invitación de una organización, un código o un aviso de «Recuperar mi cuenta».
    /// </summary>
    public override Task OnCancelledAsync(AccountDeletionContext context, CancellationToken ct) => CancelAsync(context, onlyRequestNotice: true, ct);

    public override Task ExecuteAsync(AccountDeletionContext context, CancellationToken ct) => CancelAsync(context, onlyRequestNotice: false, ct);

    private async Task CancelAsync(AccountDeletionContext context, bool onlyRequestNotice, CancellationToken ct)
    {
        if (context.TenantId is not null) return;
        database.RequireTransaction();
        var requestedAtUtc = context.RequestedAtUtc ?? context.NowUtc;
        var messages = await database.OutboxMessages.FromSqlInterpolated($"""
            SELECT * FROM platform."OutboxMessages"
            WHERE "UserId" = {context.UserId} AND "Status" NOT IN ('Sent', 'Cancelled')
              AND (NOT {onlyRequestNotice} OR ("TenantId" IS NULL AND "Priority" = {(short)OutboxPriority.Notice}
                AND "CreatedAtUtc" BETWEEN {requestedAtUtc} AND {requestedAtUtc + RequestNoticeWindow}))
            ORDER BY "Id" FOR UPDATE
            """).ToArrayAsync(ct);
        foreach (var message in messages)
        {
            // El DbContext puede tener Pending y un lease anteriores al bloqueo SQL.
            await database.Entry(message).ReloadAsync(ct);
            message.Cancel(context.NowUtc);
        }
    }
}
