namespace ArquitecturaBaseMultitenant.Application.Models.Messaging;

/// <summary>Si la organización administra el método de ingreso, solo habilita su propio espacio.</summary>
public sealed record ServiceRequestContactRow(Guid ChatId, ServiceRequestContact Contact, Guid? ManagedByTenantId)
{
    public override string ToString() => nameof(ServiceRequestContactRow);
}
