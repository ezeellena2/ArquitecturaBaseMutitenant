namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;

public interface IStructuredNoticeDeliveryGuard
{
    /// <summary>Relee el rol de organización y la membresía activa en el alcance de la fila de salida.</summary>
    Task<bool> CanDeliverToRoleMemberAsync(Guid roleId, Guid userId, CancellationToken ct);

    /// <summary>Comprueba la respuesta y la cuenta asociada, dentro de la organización persistida en la fila de la cola.</summary>
    Task<bool> CanDeliverLocationAsync(Guid recordId, Guid? locationAccountId, CancellationToken ct);

    /// <summary>Si la respuesta del aviso sigue vigente (ni anulada ni reemplazada), en la organización de la fila de la cola.</summary>
    Task<bool> IsRecordCurrentAsync(Guid recordId, CancellationToken ct);
}
