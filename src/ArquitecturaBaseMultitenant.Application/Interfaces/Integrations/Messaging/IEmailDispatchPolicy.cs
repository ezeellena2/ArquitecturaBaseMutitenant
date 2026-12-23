namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

/// <summary>Un aviso con política explícita se revalida ante cada intento, incluida la reentrega.</summary>
public interface IEmailDispatchPolicy
{
    string Key { get; }
    Task<bool> AllowsAsync(Guid messageId, Guid? organizationId, string destination, CancellationToken ct);
}
