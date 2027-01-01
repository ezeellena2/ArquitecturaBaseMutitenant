using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Acceso interno al registro de consumo. Sin llamadas externas ni elección de titular por el cliente.</summary>
internal interface IOpenRouterUsageRepository
{
    /// <summary>
    /// Releer juntos ámbito actual, tarifa autorizada, asiento y presupuesto del mismo período.
    /// El intento identifica la búsqueda. Obtener el vínculo y los importes de datos propios del servidor.
    /// Sin reservar ni renovar. Si falta autorización o solo hay acceso técnico de conciliación, devolver null.
    /// </summary>
    Task<OpenRouterUsageLedger?> ReadAsync(OpenRouterUsageAttempt attempt, CancellationToken ct);

    /// <summary>
    /// Bloquear operación (también ausente), cupo del actor y presupuesto del titular hasta el commit.
    /// En clasificación bloquear el mes y después el día UTC de Plataforma. Una operación existente
    /// conserva el día y mes de la reserva, incluso ante cambios de fecha, reintentos y conciliación.
    /// Releer bajo bloqueo el ámbito vigente y la tarifa con su máximo autorizado hasta la toma.
    /// Para conciliar, exigir acceso técnico al asiento original aunque ya no haya permiso para otra llamada.
    /// Ante ámbito desconocido devolver null.
    /// </summary>
    Task<OpenRouterUsageLedger?> LockAsync(OpenRouterUsageAttempt attempt, CancellationToken ct);

    /// <summary>
    /// Releer autorización contable y comprobante local bajo bloqueo de la referencia en su cuenta.
    /// Exigir unicidad al guardar. Sin datos verificables devolver null. No consultar al proveedor.
    /// </summary>
    Task<OpenRouterReceiptReading?> LockReceiptAsync(OpenRouterUsageAttempt attempt, CancellationToken ct);

    /// <summary>Guardar juntos operación y totales, incluidos ambos períodos de clasificación.
    /// Contar el cupo una vez desde la reserva, devolverlo
    /// al liberar sin toma y nunca volver a contarlo al conciliar. Excluir las liberadas de las lecturas de B5.</summary>
    void Set(OpenRouterUsageEntry entry, OpenRouterUsageBudget budget);
}
