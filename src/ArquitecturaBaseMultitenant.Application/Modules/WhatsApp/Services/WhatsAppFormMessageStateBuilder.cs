using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Decide qué muestra la tarjeta de un formulario en el chat a partir de su mensaje y su sesión (E14, §6.8 y B10): un formulario mandado
/// queda «Esperando», «Respondido» o «Sin respuesta» cuando venció sin que llegara nada; una respuesta queda «Guardando», «Guardada»,
/// «Rechazada», «Tarde» o «No reconocida». La respuesta guardada la completa después <see cref="WhatsAppFormCardBuilder"/>.
/// </summary>
public static class WhatsAppFormMessageStateBuilder
{
    public static WhatsAppChatMessageFormResponse Build(WhatsAppFormMessageRow row, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.Direction == WhatsAppMessageDirection.Outbound)
        {
            var outboundState = row.SessionState == WhatsAppFlowSessionState.Completed
                ? WhatsAppMessageFormState.Answered
                : row.SessionState == WhatsAppFlowSessionState.Expired
                    || (row.SessionState == WhatsAppFlowSessionState.Pending
                        && row.SessionResponseMessageId is null
                        && row.SessionExpiresAtUtc is { } expiresAtUtc
                        && expiresAtUtc <= nowUtc)
                    ? WhatsAppMessageFormState.Unanswered
                    : WhatsAppMessageFormState.Waiting;

            return new WhatsAppChatMessageFormResponse(
                SessionId: row.FlowSessionId,
                FormName: row.SessionFormName,
                VersionNumber: row.SessionVersionNumber,
                State: outboundState,
                ErrorCode: null,
                ErrorFieldLabel: null,
                DisplayNumber: null,
                Values: null,
                CanReadValues: false);
        }

        if (row.FlowSessionId is null || row.SessionState is null)
        {
            return new WhatsAppChatMessageFormResponse(
                SessionId: null,
                FormName: null,
                VersionNumber: null,
                State: WhatsAppMessageFormState.Unrecognized,
                ErrorCode: null,
                ErrorFieldLabel: null,
                DisplayNumber: null,
                Values: null,
                CanReadValues: false);
        }

        return row.SessionState.Value switch
        {
            WhatsAppFlowSessionState.Pending or WhatsAppFlowSessionState.Receiving => new WhatsAppChatMessageFormResponse(
                row.FlowSessionId,
                row.SessionFormName,
                row.SessionVersionNumber,
                row.SessionState == WhatsAppFlowSessionState.Receiving ? WhatsAppMessageFormState.Receiving : WhatsAppMessageFormState.Saving,
                ErrorCode: null,
                ErrorFieldLabel: null,
                DisplayNumber: null,
                Values: null,
                CanReadValues: false)
            {
                FileCount = row.SessionState == WhatsAppFlowSessionState.Receiving ? row.ExpectedFileCount : null,
                Retrying = row.SessionState == WhatsAppFlowSessionState.Receiving && row.RetryingFiles ? true : null,
            },
            WhatsAppFlowSessionState.Expired => new WhatsAppChatMessageFormResponse(
                row.FlowSessionId,
                row.SessionFormName,
                row.SessionVersionNumber,
                WhatsAppMessageFormState.Late,
                ErrorCode: row.SessionErrorCode ?? WhatsAppErrors.FlowSessionExpiredCode,
                ErrorFieldLabel: null,
                DisplayNumber: null,
                Values: null,
                CanReadValues: false),
            WhatsAppFlowSessionState.Rejected => new WhatsAppChatMessageFormResponse(
                row.FlowSessionId,
                row.SessionFormName,
                row.SessionVersionNumber,
                WhatsAppMessageFormState.Rejected,
                ErrorCode: row.SessionErrorCode,
                ErrorFieldLabel: row.SessionErrorFieldLabel,
                DisplayNumber: null,
                Values: null,
                CanReadValues: false),
            _ => new WhatsAppChatMessageFormResponse(
                row.FlowSessionId,
                row.SessionFormName,
                row.SessionVersionNumber,
                WhatsAppMessageFormState.Saved,
                ErrorCode: row.OutboundFormTextCleared ? WhatsAppErrors.MessageUnavailableCode : null,
                ErrorFieldLabel: null,
                DisplayNumber: row.SessionRecordNumber,
                Values: null,
                CanReadValues: false),
        };
    }
}
