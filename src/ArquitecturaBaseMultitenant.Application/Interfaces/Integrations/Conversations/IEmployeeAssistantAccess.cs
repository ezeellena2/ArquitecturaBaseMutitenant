namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;

/// <summary>El Asistente comprueba la habilitación y el acceso vigente de la persona en la organización activa.</summary>
public interface IEmployeeAssistantAccess
{
    Task<bool> CanUseAsync(Guid userId, CancellationToken ct);
}
