namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;

public interface IStructuredNoticeDeliveryGuard
{
    /// <summary>Comprueba la respuesta y la cuenta asociada, dentro de la organización persistida en la fila de la cola.</summary>
    Task<bool> CanDeliverLocationAsync(Guid recordId, Guid? locationAccountId, CancellationToken ct);
}
