namespace ArquitecturaBaseMultitenant.Api.Tenancy;

/// <summary>
/// La acción responde aunque la organización no esté disponible (<see cref="TenantAvailabilityFilter"/>). Solo para lo que hace
/// falta para salir de ella y no lee ni cambia sus datos. Es una lista cerrada: la fija <c>AccessDeclarationTests</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class IgnoresTenantAvailabilityAttribute(string reason) : Attribute
{
    public string Reason { get; } = reason;
}
