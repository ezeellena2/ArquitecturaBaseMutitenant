using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Una conversación vive en su organización o en Plataforma, según el acceso: quien la escribe la busca acá, sin elegir la tabla.</summary>
internal sealed class AssistantConversationResolver(IAssistantConversationRepository conversations, IPlatformAssistantConversationRepository platform)
{
    internal async Task<IAssistantConversation?> FindAsync(Guid owner, Access access, Guid id, uint? version, CancellationToken ct) =>
        access == Access.Platform ? await platform.GetByIdAsync(owner, id, version, ct) : await conversations.GetByIdAsync(owner, access, id, version, ct);

    internal void Remove(IAssistantConversation row)
    {
        if (row is PlatformAssistantConversation global) platform.Remove(global);
        else conversations.Remove((AssistantConversation)row);
    }
}
