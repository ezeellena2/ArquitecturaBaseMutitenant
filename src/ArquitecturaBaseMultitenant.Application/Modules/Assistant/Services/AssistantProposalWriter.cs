using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Guarda la propuesta con el mensaje del turno y reemplaza solo la acción que corrige (ADR 0068 §8).
/// </summary>
internal sealed class AssistantProposalWriter(IAssistantProposalRepository proposals, ICurrentUser user,
    IStructuredAuthoring authoring, IAssistantAttachmentRepository attachments, TimeProvider clock, AssistantAccessPolicy access,
    IAssistantTurnRepository turns, AssistantHomeAuthoringPolicy homeAuthoring)
{
    private Guid Owner => user.UserId ?? throw new InvalidOperationException("A session is required.");
    private Domain.Users.Access Access => user.Access ?? throw new InvalidOperationException("An access is required.");
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    /// <summary>Una propuesta por turno. Conserva las otras propuestas de la conversación aunque sean de la misma acción.</summary>
    internal async Task<Result> SaveAsync(IAssistantTurn turn, AssistantActionToolData accepted, CancellationToken ct)
    {
        if (accepted is not { Outcome: AssistantActionToolData.Accepted, ProposalId: { } id, Resolution: { } resolution })
            throw new InvalidOperationException("Only an accepted proposal is saved.");
        if (await proposals.ExistsForMessageAsync(Access, turn.ConversationId, turn.AssistantMessageId, ct)) return AssistantErrors.ActionOnePerTurn;
        // Comparar después del lock conserva la clave de un intento que estaba en marcha.
        foreach (var previous in await proposals.LockNewAsync(Access, turn.ConversationId, [AssistantProposal.ActionKind], ct))
            if (previous.OwnerUserId == Owner && AssistantProposalCorrectionPolicy.Corrects(previous, resolution)) previous.Replace();
        var values = AssistantTurnJson.Serialize(new AssistantProposalValues(accepted.WrittenTarget, resolution.Values));
        var seal = new AssistantProposalSeal(turn.Id, resolution.Action.Key, resolution.TargetId, resolution.BaseVersion,
            resolution.NeedsScreen || resolution.Action.ConfirmIn != AssistantActionConfirmIn.Chat
            || resolution.Values.Count > AssistantActionLimits.MaxChatFields || resolution.Values.Any(value => value.Doubt is not null),
            resolution.References)
        { PreviousNumbers = resolution.PreviousNumbers };
        var sealedJson = AssistantTurnJson.Serialize(seal);
        proposals.Add(Access == Domain.Users.Access.Platform
            ? PlatformAssistantProposal.Create(id, turn.ConversationId, turn.AssistantMessageId, Owner, resolution.Action.Id,
                resolution.Action.Version, values, resolution.TargetId, resolution.BaseVersion, Now, sealedJson)
            : AssistantProposal.Create(id, turn.ConversationId, turn.AssistantMessageId, Owner, resolution.Action.Id,
                resolution.Action.Version, values, resolution.TargetId, resolution.BaseVersion, Now, sealedJson));
        return Result.Success();
    }

    /// <summary>Una lectura posterior a la propuesta eleva únicamente la de este turno.</summary>
    internal async Task RequireScreenAsync(IAssistantTurn turn, CancellationToken ct)
    {
        var rows = await proposals.LockNewAsync(Access, turn.ConversationId, [AssistantProposal.ActionKind], ct);
        var row = rows.SingleOrDefault(item => item.MessageId == turn.AssistantMessageId && item.OwnerUserId == Owner);
        if (row?.SealedJson is not { } json) return;
        var seal = AssistantTurnJson.Restore<AssistantProposalSeal>(json);
        if (seal.TurnId == turn.Id && !seal.NeedsScreen)
            row.RequireScreen(turn.AssistantMessageId, AssistantTurnJson.Serialize(seal with { NeedsScreen = true }));
    }

    internal async Task<Result> SaveAuthoringAsync(IAssistantTurn turn, Guid id, StructuredAuthoringDraft accepted, CancellationToken ct)
    {
        if (Access != Domain.Users.Access.Business) return AssistantErrors.ProposalNotFound;
        if (accepted.ExampleAttachmentId is { } exampleId)
        {
            var example = await attachments.GetAsync(Owner, Access, turn.ConversationId, exampleId, ct);
            if (accepted.Kind != StructuredAuthoringKind.Form || accepted.ExamplePreview is null
                || example is not { MessageId: { } bound } || bound != turn.UserMessageId
                || !StructuredAuthoringExampleMedia.Supports(example.MediaType))
                return AssistantErrors.AttachmentNotFound;
        }
        if (accepted.Kind == StructuredAuthoringKind.CatalogImport
            && (accepted.CatalogId is null || accepted.SpreadsheetAttachmentId is null)) return AssistantErrors.ProposalNotFound;
        if (accepted.SpreadsheetAttachmentId is { } attachmentId)
        {
            var row = await attachments.GetAsync(Owner, Access, turn.ConversationId, attachmentId, ct);
            if (row is not { MessageId: { } messageId }
                || AssistantAuthoringSpreadsheetPolicy.SafeFileName(row.MediaType) is null) return AssistantErrors.AttachmentNotFound;
            if (messageId != turn.UserMessageId)
            {
                if (await turns.GetWorkAsync(turn.Id, false, ct) is not { } work) return AssistantErrors.AttachmentNotFound;
                var prior = await homeAuthoring.ReadSpreadsheetSourceAsync(turn, work, ct);
                if (prior.IsFailure) return prior.Error;
                if (prior.Value != new AssistantContinuedSpreadsheet(attachmentId, messageId)) return AssistantErrors.AttachmentNotFound;
            }
            accepted = accepted with
            {
                Content = AssistantAuthoringSpreadsheetPolicy.MarkImportSource(accepted.Content),
                SpreadsheetMessageId = messageId == turn.UserMessageId ? null : messageId,
            };
        }
        if (await proposals.ExistsForMessageAsync(Access, turn.ConversationId, turn.AssistantMessageId, ct)) return AssistantErrors.ActionOnePerTurn;
        var kind = accepted.Kind switch
        {
            StructuredAuthoringKind.Form => AssistantProposal.FormKind,
            StructuredAuthoringKind.Catalog => AssistantProposal.CatalogKind,
            StructuredAuthoringKind.CatalogImport => AssistantProposal.CatalogImportKind,
            _ => throw new ArgumentOutOfRangeException(nameof(accepted)),
        };
        var correction = accepted.Kind == StructuredAuthoringKind.Form && await turns.GetWorkAsync(turn.Id, false, ct) is
        { AuthoringHandoffKind: AssistantHomeAuthoringKind.Continue, AuthoringHandoffProposalId: { } corrected } ? corrected : (Guid?)null;
        var previous = await proposals.LockNewAsync(Access, turn.ConversationId, AssistantProposal.ReplacementKinds(kind), ct);
        // El recibo de Forms ya aplicado no se reemplaza. Los locks de las propuestas y el recibo se consultan en la misma unidad.
        var outcomes = await authoring.GetOutcomesAsync([.. previous.Select(row => row.Id)], ct);
        if (outcomes.IsFailure) return outcomes.Error;
        string[] required = accepted.Kind switch
        {
            StructuredAuthoringKind.Form => [Permissions.Forms.Manage],
            StructuredAuthoringKind.Catalog => [Permissions.Forms.CatalogsManage],
            StructuredAuthoringKind.CatalogImport => [Permissions.Forms.CatalogsManage, Permissions.Forms.CatalogsRead],
            _ => throw new InvalidOperationException("Unknown authoring proposal."),
        };
        var appliedIds = outcomes.Value.Select(row => row.ProposalId).ToHashSet();
        if (correction is { } origin)
        {
            var original = previous.SingleOrDefault(row => row.Id == origin && row.Kind == AssistantProposal.FormKind
                && row.OwnerUserId == Owner && turn.ContextMessageIds.Contains(row.MessageId));
            if (original?.Content is not { } raw || appliedIds.Contains(origin)) return AssistantErrors.ProposalNotFound;
            var ids = authoring.ChangedFormQuestionIds(AssistantTurnJson.Restore<StructuredAuthoringDraft>(raw), accepted);
            accepted = accepted with { ChangedQuestionIds = ids.Count == 0 ? null : ids };
        }
        if (!await access.CanExecuteAsync(Access, required, null, ct, "forms")) return AccessErrors.Wrong;
        foreach (var row in previous)
            if (!appliedIds.Contains(row.Id)) row.Replace();
        proposals.Add(AssistantProposal.CreateAuthoring(id, turn.ConversationId, turn.AssistantMessageId, Owner,
            kind, AssistantTurnJson.Serialize(accepted), Now));
        return Result.Success();
    }
}
