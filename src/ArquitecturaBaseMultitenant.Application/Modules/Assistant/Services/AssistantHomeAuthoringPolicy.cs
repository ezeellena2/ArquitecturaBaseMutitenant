using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools.Business;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantHomeAuthoringPolicy(AssistantAuthoringTools tools, IAssistantConfigurationPolicy configuration,
    IAssistantProposalRepository proposals, AssistantProposalHistoryBuilder history, IOptions<AssistantOptions> options,
    IAssistantAttachmentRepository? attachments = null, IAssistantOperationsReader? operations = null)
{
    internal async Task<IReadOnlySet<string>> OfferAsync(ExecutionActor actor, CancellationToken ct)
    {
        if (actor is not { Access: Access.Business, TenantId: not null }) return new HashSet<string>(StringComparer.Ordinal);
        var offered = await tools.HomeOfferedAsync(ct);
        if (offered.Count == 0) return offered;
        // Hasta el primer guardado de Funcionamiento manda la configuración de arranque: instalar no prende el armado.
        var configured = operations is not null && (await operations.ReadAsync(ct)).HasStoredPolicy
            ? (await configuration.ResolveAuthoringAsync(ct)).IsSuccess
            : options.Value.Authoring.HomeHandoffWritesEnabled && !string.IsNullOrWhiteSpace(options.Value.Authoring.ProviderModelId);
        return configured ? offered : new HashSet<string>(StringComparer.Ordinal);
    }

    internal async Task<Result<AssistantHomeAuthoringSelection>> ChooseAsync(AssistantTurn turn, AssistantTurnWork work,
        AssistantHomeAuthoringKind kind, CancellationToken ct)
    {
        if (work is not { EngineVersion: >= AssistantTurnWork.HomeAuthoringHandoffEngineVersion, OwnerUserId: { } owner }
            || AssistantHomeAuthoringTool.ReadSealed(turn.ReadOfferedActions()) is not { Count: > 0 }) return AccessErrors.Wrong;

        var previous = kind == AssistantHomeAuthoringKind.Continue
            ? await FindPreviousAsync(turn, owner, work.Access, ct)
            : null;
        var keys = await LiveKeysAsync(turn, work, kind, previous, ct);
        if (keys.Count == 0) return AccessErrors.Wrong;
        var config = await configuration.ResolveAuthoringAsync(ct);
        if (config.IsFailure) return config.Error;
        var ownKey = work.Funding == AssistantKeyFunding.OwnKey;
        if ((config.Value.Mode == AssistantMode.OwnKey) != ownKey) return AssistantErrors.SettingsNotConfigured;
        var handoff = new AssistantHomeAuthoringHandoff(kind, previous, config.Value.Model.Id, config.Value.Model.ProviderModelId,
            config.Value.Effort.ToString());
        return new AssistantHomeAuthoringSelection(handoff, config.Value);
    }

    internal Task<IReadOnlySet<string>> ReadToolsAsync(AssistantTurn turn, AssistantTurnWork work, CancellationToken ct) =>
        work.AuthoringHandoffKind is { } kind
            ? LiveKeysAsync(turn, work, kind, work.AuthoringHandoffProposalId, ct)
            : Task.FromResult<IReadOnlySet<string>>(AssistantAuthoringTools.ReadSealed(turn.ReadOfferedActions()));

    internal async Task<bool> CanContinueAsync(AssistantTurn turn, AssistantTurnWork work, CancellationToken ct) =>
        work.OwnerUserId is { } owner && await FindPreviousAsync(turn, owner, work.Access, ct) is { } previous
            && (await LiveKeysAsync(turn, work, AssistantHomeAuthoringKind.Continue, previous, ct)).Count > 0;

    private async Task<IReadOnlySet<string>> LiveKeysAsync(AssistantTurn turn, AssistantTurnWork work, AssistantHomeAuthoringKind kind,
        Guid? previous, CancellationToken ct)
    {
        var required = await ToolForAsync(work, kind, previous, ct, turn);
        var offered = AssistantHomeAuthoringTool.ReadSealed(turn.ReadOfferedActions());
        var live = await tools.HomeOfferedAsync(ct);
        if (required is null || !offered.Contains(required) || !live.Contains(required))
            return new HashSet<string>(StringComparer.Ordinal);
        return offered.Where(key => live.Contains(key) && (key == required
            || key is AssistantAuthoringTools.ReadForms or AssistantAuthoringTools.ReadCatalogs)).ToHashSet(StringComparer.Ordinal);
    }

    private async Task<string?> ToolForAsync(AssistantTurnWork work, AssistantHomeAuthoringKind kind, Guid? previous, CancellationToken ct,
        AssistantTurn? turn = null)
    {
        if (kind == AssistantHomeAuthoringKind.Form) return AssistantAuthoringTools.ProposeForm;
        if (kind == AssistantHomeAuthoringKind.Catalog) return AssistantAuthoringTools.ProposeCatalog;
        if (kind != AssistantHomeAuthoringKind.Continue || previous is not { } prior || work.OwnerUserId is not { } owner) return null;
        // Si este turno ya selló la corrección, su resultado se devuelve al modelo con permisos vigentes sobre la propuesta nueva.
        var current = prior;
        if (turn is not null && work.AuthoringHandoffProposalId == prior)
        {
            var sealedForReply = await proposals.ListByMessagesAsync(owner, work.Access, turn.ConversationId, [turn.AssistantMessageId], ct);
            current = sealedForReply.SingleOrDefault()?.Id ?? prior;
        }
        if (await history.CurrentAsync(owner, work.Access, current, ct) is not { State: AssistantProposalState.New } available)
            return null;
        return available.Kind switch
        {
            AssistantProposalKind.Form => AssistantAuthoringTools.ProposeForm,
            AssistantProposalKind.Catalog or AssistantProposalKind.CatalogImport => AssistantAuthoringTools.ProposeCatalog,
            _ => null,
        };
    }

    internal async Task<Result<AssistantContinuedSpreadsheet?>> ReadSpreadsheetSourceAsync(IAssistantTurn turn, AssistantTurnWork work,
        CancellationToken ct)
    {
        if (work.AuthoringHandoffKind != AssistantHomeAuthoringKind.Continue || work.AuthoringHandoffProposalId is not { } id
            || work.OwnerUserId is not { } owner || work.Access != Access.Business)
            return Result.Success<AssistantContinuedSpreadsheet?>(null);
        var prior = await proposals.FindAsync(owner, work.Access, id, ct);
        if (prior is not { State: AssistantProposalStatus.New, Content: { } written } || prior.ConversationId != turn.ConversationId
            || !turn.ContextMessageIds.Contains(prior.MessageId)) return AssistantErrors.ProposalNotFound;

        var draft = AssistantTurnJson.Restore<StructuredAuthoringDraft>(written);
        if (draft.SpreadsheetAttachmentId is not { } attachmentId) return Result.Success<AssistantContinuedSpreadsheet?>(null);
        if (await ToolForAsync(work, AssistantHomeAuthoringKind.Continue, prior.Id, ct) != AssistantAuthoringTools.ProposeCatalog)
            return AccessErrors.Wrong;
        if (attachments is null || await attachments.GetAsync(owner, work.Access, turn.ConversationId, attachmentId, ct) is not
            { MessageId: { } original } file || AssistantAuthoringSpreadsheetPolicy.SafeFileName(file.MediaType) is null
            || draft.SpreadsheetMessageId is { } sealedMessage && sealedMessage != original)
            return AssistantErrors.AttachmentNotFound;
        return new AssistantContinuedSpreadsheet(attachmentId, original);
    }

    private async Task<Guid?> FindPreviousAsync(AssistantTurn turn, Guid owner, Access access, CancellationToken ct)
    {
        var entries = await proposals.ListByMessagesAsync(owner, access, turn.ConversationId, turn.ContextMessageIds, ct);
        var latest = entries.Where(row => AssistantProposal.IsAuthoringKind(row.Kind))
            .OrderByDescending(row => row.CreatedAtUtc).ThenByDescending(row => row.Id).FirstOrDefault();
        return latest is { State: AssistantProposalStatus.New, Content: not null } ? latest.Id : null;
    }
}

internal sealed record AssistantContinuedSpreadsheet(Guid AttachmentId, Guid MessageId);

internal sealed record AssistantHomeAuthoringSelection(AssistantHomeAuthoringHandoff Handoff, AssistantRuntimeConfiguration Configuration);
