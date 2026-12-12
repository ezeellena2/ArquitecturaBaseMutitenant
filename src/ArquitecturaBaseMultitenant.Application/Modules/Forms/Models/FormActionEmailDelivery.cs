using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>Lo que la cola confirmó del correo mientras conserva la fila y al consolidarla para su borrado.</summary>
public static class FormActionEmailDelivery
{
    /// <summary>El canal no pudo abrir el PDF adjunto o el mapa al despachar, por ejemplo con Formularios apagado.</summary>
    public const string AttachmentUnavailableCode = "Email.Attachment.Unavailable";

    public static bool IsRetryableFailure(string? code) => code is "Email.Smtp.NotSent" or "Email.Smtp.CredentialsRejected"
        or "Email.Smtp.RecipientRejected" or "Email.Smtp.Rejected";

    public static FormActionRecipientDeliveryRow Read(OutboxStatus status, string? code, bool awaitingRetry = false) =>
        status switch
        {
            OutboxStatus.Sent => new(FormActionRecipientState.Sent, null, null),
            OutboxStatus.Uncertain => new(FormActionRecipientState.Unconfirmed, code, null),
            OutboxStatus.Failed when code == StructuredActionErrors.NoLongerInRoleCode =>
                new(FormActionRecipientState.NotApplicable, FormActionRecipient.NoLongerInRoleFailureCode, null),
            OutboxStatus.Failed when code == StructuredActionErrors.RecordNotCurrentCode =>
                new(FormActionRecipientState.NotApplicable, null, null),
            OutboxStatus.Failed when !awaitingRetry => new(FormActionRecipientState.Failed, code ?? "SendFailed", null),
            OutboxStatus.Cancelled => new(FormActionRecipientState.Failed, code ?? "SendFailed", null),
            _ => new(FormActionRecipientState.Pending, null, null),
        };
}
