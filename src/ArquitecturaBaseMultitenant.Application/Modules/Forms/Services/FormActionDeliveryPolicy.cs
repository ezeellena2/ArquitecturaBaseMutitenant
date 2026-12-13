using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal static class FormActionDeliveryPolicy
{
    internal static FormActionRecipientDeliveryRow ReadWhatsApp(StructuredActionState state) => state is
    { State: StructuredActionDeliveryState.Failed, FailureCode: StructuredActionErrors.RecordNotCurrentCode }
        ? new(FormActionRecipientState.NotApplicable, null, state.ReviewedAtUtc, state.ReviewedBy)
        : new(state.State switch
        {
            StructuredActionDeliveryState.Sent => FormActionRecipientState.Sent,
            StructuredActionDeliveryState.Delivered => FormActionRecipientState.Delivered,
            StructuredActionDeliveryState.Read => FormActionRecipientState.Read,
            StructuredActionDeliveryState.Failed when state.FailureCode == StructuredActionErrors.NoLongerInRoleCode =>
                FormActionRecipientState.NotApplicable,
            StructuredActionDeliveryState.Failed => FormActionRecipientState.Failed,
            StructuredActionDeliveryState.Unconfirmed => FormActionRecipientState.Unconfirmed,
            _ => FormActionRecipientState.Pending,
        }, state.State == StructuredActionDeliveryState.Failed ? FailureCode(state.FailureCode) : null,
        state.ReviewedAtUtc, state.ReviewedBy);

    internal static string FailureCode(string? code) => code switch
    {
        StructuredActionErrors.NoConversationCode => "NoConversation",
        StructuredActionErrors.WindowClosedCode or "WhatsApp.Send.WindowClosed" => "WindowClosed",
        StructuredActionErrors.TemplateUnavailableCode => "TemplateUnavailable",
        StructuredActionErrors.NoLongerInRoleCode => FormActionRecipient.NoLongerInRoleFailureCode,
        _ => "SendFailed",
    };
}
