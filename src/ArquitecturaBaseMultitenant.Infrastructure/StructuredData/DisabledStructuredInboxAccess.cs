using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;

namespace ArquitecturaBaseMultitenant.Infrastructure.StructuredData;

internal sealed class DisabledStructuredInboxAccess : IStructuredInboxAccess
{
    public Task<bool> CanAttendAsync(StructuredConversationInbox inbox, CancellationToken ct) => Task.FromResult(false);
}
