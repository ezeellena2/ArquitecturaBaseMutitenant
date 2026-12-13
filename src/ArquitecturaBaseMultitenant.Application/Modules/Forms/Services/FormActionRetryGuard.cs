using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormActionRetryGuard(FormActionModuleGuard module, FormActionRoleGuard roles,
    IEnumerable<IFormActionEffect> effects, IEnumerable<IFormActionRecipientRetryChannel> channels,
    IFormRecordDocumentRepository documents, ICurrentUser currentUser, IPermissionService permissions)
{
    private readonly HashSet<FormRuleActionKind> _effectKinds = effects.Select(effect => effect.Kind).ToHashSet();
    private readonly Dictionary<FormActionRecipientChannel, IFormActionRecipientRetryChannel> _channels =
        channels.ToDictionary(channel => channel.Channel);

    internal async Task<Guid?> FindActorAsync(CancellationToken ct) =>
        currentUser is { UserId: { } userId, Access: Access.Business }
        && await permissions.HasPermissionAsync(userId, Permissions.Forms.RulesManage, ct) ? userId : null;

    internal Task<bool> IsModuleEnabledAsync(CancellationToken ct) => module.IsEnabledAsync(ct);
    internal bool HasEffect(FormRuleActionKind kind) => _effectKinds.Contains(kind);
    internal IFormActionRecipientRetryChannel? FindChannel(FormActionRecipientChannel channel) => _channels.GetValueOrDefault(channel);

    internal async Task<bool> LockRecipientsAsync(FormRecord record, CancellationToken ct)
    {
        if (record.LocationAccountId is null) return true;
        foreach (var channel in _channels.Values)
            if (!await channel.LockRetryAsync(record, ct)) return false;
        return true;
    }

    internal static bool IsCurrent(FormRecord record) => record.SupersededAtUtc is null && record.VoidedAtUtc is null;

    internal const string ExecutionFailedCode = "ExecutionFailed";
    internal const string NoPdfCode = "NoPdf";

    internal static bool IsFailedApproval(FormActionExecution execution) => execution is
    { Kind: FormRuleActionKind.RequestApproval, State: FormActionExecutionState.Failed, FailureCode: "RoleWithoutMembers" };

    /// <summary>Una acción que se rindió por una falla técnica se puede volver a correr a pedido: nada suyo quedó confirmado.</summary>
    internal static bool IsTechnicalFailure(FormActionExecution execution) => execution is
    { State: FormActionExecutionState.Failed, FailureCode: ExecutionFailedCode };

    /// <summary>
    /// «Reintentar» sobre un «Armar el PDF» en duda lo vuelve a armar en lugar de solo consultar: si sus copias ya quedaron, el
    /// armado las encuentra y termina, porque se vinculan una sola vez bajo el bloqueo de la respuesta; si no, las arma.
    /// </summary>
    internal static bool RebuildsOnRetry(FormActionExecution execution) => execution.Kind == FormRuleActionKind.BuildPdf;

    internal async Task<bool> HasApprovalDecidersAsync(FormRecord record, FormRuleAction? definition, CancellationToken ct) =>
        definition is { Kind: FormRuleActionKind.RequestApproval, RoleId: { } roleId }
        && (await roles.CheckApprovalAsync(roleId, record, definition.SubmitterMayDecide == true, ct)).Failure is null;

    /// <summary>
    /// Un aviso que quedó sin PDF se reintenta solo cuando el «Armar el PDF» anterior de su regla ya lo dejó, por ejemplo después de
    /// reintentarlo; antes daría la misma falla. Lo mismo un correo que la cola no pudo despachar porque no abrió su PDF, por
    /// ejemplo con Formularios apagado: se reintenta cuando el PDF vuelve a estar (el módulo encendido lo comprueba quien reintenta).
    /// </summary>
    internal async Task<bool> CanRetryRecipientAsync(FormActionRecipient recipient, FormActionRecipientDeliveryRow delivery,
        FormActionExecution execution, CancellationToken ct)
    {
        if (!HasDestination(recipient) || !_channels.ContainsKey(recipient.Channel)) return false;
        if (delivery is { State: FormActionRecipientState.Failed, FailureCode: NoPdfCode }
            || recipient.Channel == FormActionRecipientChannel.Email
            && delivery is { State: FormActionRecipientState.Failed, FailureCode: FormActionEmailDelivery.AttachmentUnavailableCode })
            return await documents.HasAttachmentSourceAsync(execution, ct);
        return CanRetryDelivery(recipient.Channel, delivery);
    }

    private static bool CanRetryDelivery(FormActionRecipientChannel channel, FormActionRecipientDeliveryRow delivery) => delivery.State switch
    {
        FormActionRecipientState.Failed => delivery.FailureCode is "WindowClosed" or "TemplateUnavailable" or "NoConversation" or "SendFailed"
            || (channel == FormActionRecipientChannel.Email && FormActionEmailDelivery.IsRetryableFailure(delivery.FailureCode)),
        FormActionRecipientState.Unconfirmed => channel == FormActionRecipientChannel.Email || delivery.ReviewedAtUtc.HasValue,
        _ => false,
    };

    private static bool HasDestination(FormActionRecipient recipient) => recipient.Kind switch
    {
        FormActionRecipientKind.Member => recipient.UserId.HasValue,
        FormActionRecipientKind.Contact => recipient.ContactId.HasValue,
        FormActionRecipientKind.Address => recipient.Address is not null,
        _ => false,
    };
}
