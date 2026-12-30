namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

/// <summary>Retira los permisos privados y compartidos en la transacción que termina la membresía.</summary>
public interface IWhatsAppAssistantAccessRepository
{
    Task RevokeAsync(Guid userId, Guid periodId, CancellationToken ct);
}
