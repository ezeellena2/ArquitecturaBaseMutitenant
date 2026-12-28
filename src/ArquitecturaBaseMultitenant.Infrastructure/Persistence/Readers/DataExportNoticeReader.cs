using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>El destinatario de una exportación se vuelve a validar por la cuenta que originó el correo global.</summary>
internal sealed class DataExportNoticeReader(ApplicationDbContext context) : IDataExportNoticeReader
{
    public Task<Guid?> FindOwnerAsync(Guid messageId, DateTime nowUtc, CancellationToken ct) =>
        context.OutboxMessages.AsNoTracking()
            .Where(message => message.Id == messageId && message.Channel == OutboxChannel.Email && message.TenantId == null
                && (message.Status == OutboxStatus.Pending || message.Status == OutboxStatus.Failed)
                && message.NextAttemptAtUtc != null && message.DiscardAfterUtc > nowUtc)
            .Select(message => message.UserId)
            .SingleOrDefaultAsync(ct);
}
