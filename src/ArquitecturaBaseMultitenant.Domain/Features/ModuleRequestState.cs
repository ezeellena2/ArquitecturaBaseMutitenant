namespace ArquitecturaBaseMultitenant.Domain.Features;

/// <summary>Estado del pedido, independiente de la vigencia del módulo.</summary>
public enum ModuleRequestState
{
    Pending = 1,
    Approved,
    Rejected,
    Canceled,
}
