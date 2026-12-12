using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormWhatsAppSettlementWriter(IFormActionRecipientRepository recipients, FormActionPlanBuilder plan,
    FormActionDeliveryHistoryWriter history)
    : IStructuredActionSettlementObserver
{
    public async Task ObserveAsync(StructuredActionState state, CancellationToken ct)
    {
        var incoming = FormActionDeliveryPolicy.ReadWhatsApp(state);
        foreach (var recipient in await recipients.LockWhatsAppDeliveriesAsync(state.Key, ct))
        {
            var reviewed = incoming.State == FormActionRecipientState.Unconfirmed && incoming.ReviewedAtUtc is not null;
            if (reviewed) await history.RecordReviewAsync(recipient, incoming, ct);
            recipient.UpdateDelivery(incoming.State, reviewed ? FormActionRecipient.ReviewedFailureCode : incoming.FailureCode);
            if (!reviewed && incoming.State is FormActionRecipientState.Failed or FormActionRecipientState.Unconfirmed)
                await plan.EnqueueAsync(new FormActionReadyRow(recipient.ExecutionId, FormActionExecutionState.Failed), ct);
        }
    }
}
