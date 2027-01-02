using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Users;
namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;

/// <summary>Lee las conversaciones del Asistente, sus mensajes y a quién nombran: siempre las de su dueño, en su acceso.</summary>
public interface IAssistantConversationReader
{
    Task<AssistantConversationSummaryResponse?> FindByIdAsync(Guid ownerUserId, Access access, Guid conversationId, CancellationToken ct);
    Task<CursorResult<AssistantConversationSummaryResponse>> ListAsync(Guid ownerUserId, Access access, AssistantConversationListRequest request, CancellationToken ct);
    Task<CursorResult<AssistantMessageResponse>> ListMessagesAsync(Guid ownerUserId, Access access, Guid conversationId, AssistantMessageListRequest request, CancellationToken ct);
    /// <summary>
    /// La conversación que ese chat abrió desde <paramref name="sinceUtc"/>, mientras lo último se haya preguntado por ahí: si la persona
    /// la siguió en la app, o se llenó, empieza otra.
    /// </summary>
    Task<AssistantChannelConversationRow> FindChannelConversationAsync(Guid ownerUserId, LinkedPersonOrigin origin, DateTime sinceUtc, CancellationToken ct);
    Task<bool> ExistsAttachmentAsync(Guid ownerUserId, Access access, Guid conversationId, Guid attachmentId, CancellationToken ct);
    Task<Guid[]> ListConversationSubjectsAsync(Guid ownerUserId, Access access, Guid conversationId, CancellationToken ct);
    Task<AssistantConversationSubjectsRow> ListConversationAllSubjectsAsync(Guid ownerUserId, Access access, Guid conversationId, CancellationToken ct);
    Task<IReadOnlyDictionary<Guid, Guid[]>> ListPageSubjectsAsync(Guid ownerUserId, Access access, IReadOnlyList<Guid> conversationIds, CancellationToken ct);
    Task<IReadOnlyDictionary<Guid, AssistantConversationSubjectsRow>> ListPageAllSubjectsAsync(Guid ownerUserId, Access access, IReadOnlyList<Guid> conversationIds, CancellationToken ct);
    Task<IReadOnlyList<string>> ListSubjectLabelsAsync(Guid ownerUserId, Access access, Guid conversationId, IReadOnlyCollection<Guid> subjectIds, CancellationToken ct);
}
