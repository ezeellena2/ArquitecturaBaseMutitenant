using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>
/// Un mensaje de formulario del chat con la sesión que lo acompaña, tal como lo lee la conversación: alcanza para decidir qué muestra su
/// tarjeta antes de enriquecerla con la respuesta guardada (E14, §6.8 y B10).
/// </summary>
public sealed record WhatsAppFormMessageRow(
    Guid MessageId,
    WhatsAppMessageDirection Direction,
    Guid? FlowSessionId,
    string? SessionFormName,
    int? SessionVersionNumber,
    WhatsAppFlowSessionState? SessionState,
    DateTime? SessionExpiresAtUtc,
    string? SessionRecordNumber,
    string? SessionErrorCode,
    string? SessionErrorFieldLabel,
    Guid? SessionResponseMessageId,
    bool OutboundFormTextCleared,
    int? ExpectedFileCount = null,
    bool RetryingFiles = false,
    WhatsAppFlowLocationState? LocationState = null)
{
    public override string ToString() => nameof(WhatsAppFormMessageRow);
}
