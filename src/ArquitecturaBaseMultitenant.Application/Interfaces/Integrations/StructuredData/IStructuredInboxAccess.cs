using ArquitecturaBaseMultitenant.Application.Models.StructuredData;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;

/// <summary>Autoriza a la persona actual para atender la bandeja del canal en la organización firmada.</summary>
public interface IStructuredInboxAccess
{
    Task<bool> CanAttendAsync(StructuredConversationInbox inbox, CancellationToken ct);

    /// <summary>Revalida una cuenta previamente sellada por la organización en un trabajo de fondo.</summary>
    Task<bool> CanAttendAsync(Guid authorizedAccountId, StructuredConversationInbox inbox, CancellationToken ct) => Task.FromResult(false);
}
