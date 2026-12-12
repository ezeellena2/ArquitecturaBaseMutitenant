using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Common.Conversations;

/// <summary>Las validaciones de la pantalla de configuración, sin persistencia.</summary>
public interface IConversationAgentConfigurationPolicy
{
    Error? Validate(ConversationAgentConfig request);
}
