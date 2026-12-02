using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

/// <summary>
/// Suelta, en la organización del alcance activo, los chats que tenía tomados una cuenta que Plataforma suspendió (KAN-82).
/// Lo llama el observador de la suspensión, una organización por vez y después del commit de la suspensión.
/// </summary>
public interface IWhatsAppAccountSuspensionService
{
    Task<Result> ReleaseTakenChatsAsync(Guid userId, CancellationToken cancellationToken);
}
