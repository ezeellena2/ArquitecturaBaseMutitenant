using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormRecordWorkflowService(IFormRecordWorkflowReader reader, IFormRuleRepository rules,
    IFormActionRecipientRepository recipients, IStructuredRecordActionChannel whatsApp, FormRecordWorkflowBuilder builder,
    TimeProvider clock, ILogger<FormRecordWorkflowService> logger) : IFormRecordWorkflowService
{
    public Task<Result<FormRecordWorkflowResponse>> GetAsync(Guid formId, Guid recordId, CancellationToken ct) =>
        OperationLog.RunAsync<FormRecordWorkflowResponse>(logger, clock, "GetFormRecordWorkflow", async () =>
        {
            if (await reader.FindAsync(formId, recordId, ct) is not { } row) return FormRecordErrors.NotFound;
            var revision = row.Record.RuleSetId is { } id ? await rules.FindByIdAsync(id, ct) : null;
            var deliveries = await ReadDeliveriesAsync(row.Recipients, ct);
            return await builder.BuildAsync(row, revision, deliveries, ct);
        });

    private async Task<IReadOnlyDictionary<Guid, FormActionRecipientDeliveryRow>> ReadDeliveriesAsync(
        IReadOnlyList<FormActionRecipient> destinations, CancellationToken ct)
    {
        var deliveries = new Dictionary<Guid, FormActionRecipientDeliveryRow>();
        foreach (var (id, row) in await recipients.ReadEmailDeliveriesAsync(MessageIds(destinations, FormActionRecipientChannel.Email), ct))
            deliveries.Add(id, row);
        var whatsAppIds = MessageIds(destinations, FormActionRecipientChannel.WhatsApp);
        if (whatsAppIds.Length == 0) return deliveries;

        foreach (var state in await whatsApp.ReadStatesAsync(whatsAppIds, ct))
            deliveries.TryAdd(state.Key, FormActionDeliveryPolicy.ReadWhatsApp(state));
        return deliveries;
    }

    private static Guid[] MessageIds(IReadOnlyList<FormActionRecipient> recipients, FormActionRecipientChannel channel) =>
        [.. recipients.Where(row => row.Channel == channel).Select(row => row.OutboxMessageId).OfType<Guid>().Distinct()];
}
