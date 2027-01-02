using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>
/// Guarda en el servidor una acción que la persona ya confirmó en su canal, con el servicio de la ruta de siempre. Cada intento
/// lleva la misma clave: el comprobante confirmado se mira antes que la versión y nunca repite el efecto. Rechaza lo que exige
/// pantalla y vuelve a autorizar al dueño, la organización, el módulo y el permiso antes de guardar y al entregar.
/// </summary>
public interface IAssistantActionSaveInvoker
{
    /// <summary>Guarda lo que mostró la propuesta, por sus identificadores. No vuelve a buscar por los nombres.</summary>
    Task<Result<AssistantActionSaved>> SaveAsync(AssistantActionResolution confirmed, IdempotentRequest request, CancellationToken ct);

    /// <summary>El comprobante de ese intento, sin escribir; <c>null</c> si todavía no se guardó.</summary>
    Task<Result<AssistantActionSaved?>> RecoverAsync(AssistantActionResolution confirmed, IdempotentRequest request, CancellationToken ct);
}
