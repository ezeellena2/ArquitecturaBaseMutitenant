using ArquitecturaBaseMultitenant.Application.Models.StructuredData;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;

/// <summary>Recibe el estado de un aviso dentro de la transacción y organización que lo confirmaron.</summary>
public interface IStructuredActionSettlementObserver
{
    Task ObserveAsync(StructuredActionState state, CancellationToken ct);
}
