using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Valida las propuestas y sus recibos contra el turno y distingue una oferta mezclada sin interpretar texto libre.</summary>
internal static class AssistantChannelProposalPolicy
{
    private static readonly ConversationProposedAction IgnoreAction = new(null, ConversationActionKind.Ignore, null, null, null, [], []);
    internal static readonly ConversationProposal Ignore = new([IgnoreAction]);

    internal static readonly string IgnoreReceipt = JsonSerializer.Serialize(Ignore, AssistantChannelTurnBuilder.Json);

    // Solo identifica una ráfaga descartada. Nunca permite reconstruir ni aplicar una propuesta.
    internal static Guid? DiscardId(ConversationTurn turn, bool manual)
    {
        if (manual || turn.BurstDueAtUtc is not { Kind: DateTimeKind.Utc } dueAtUtc) return null;
        var identity = new { purpose = "channel-discard", turn.ChannelId, turn.ChannelConversationId, turn.TurnId, dueAtUtc };
        var digest = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(identity, AssistantChannelTurnBuilder.Json));
        return new Guid(digest.AsSpan(0, 16));
    }

    // El documento llega solo y conserva el ID y la fecha del mensaje. Las ráfagas conservan su vencimiento.
    internal static string? RecoveryKey(ConversationTurn turn, ConversationAgentConfig agent, bool manual)
    {
        var due = turn.BurstDueAtUtc;
        if (due is null && turn.Messages is [{ IsIncoming: true, Kind: ConversationInputKind.Document } document])
            due = document.AtUtc;
        if (due is not { Kind: DateTimeKind.Utc } dueAtUtc
            || turn.Messages.LastOrDefault(message => message.IsIncoming)?.Id != turn.TurnId) return null;
        var input = new
        {
            turn = turn with { TraceParent = null },
            dueAtUtc,
            manual,
            agentId = agent.Identity?.Id,
            agent.Version,
            agent.KnowledgeVersion,
        };
        return Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input, AssistantChannelTurnBuilder.Json)));
    }

    internal static ConversationProposal? Parse(string? text, ConversationTurn turn, ConversationAgentConfig config) =>
        Parse(text, turn, config, out _);

    internal static ConversationProposal? Parse(string? text, ConversationTurn turn, ConversationAgentConfig config, out bool mixedOffer,
        string culture = "", string? time = null, DateOnly? localDate = null) =>
        Read(text, turn, config, receipt: false, out mixedOffer, culture, time, localDate);

    // La copia autenticada ya pasó el límite del proveedor. El escape JSON puede ampliar su representación
    // sin cambiar la respuesta. Se revalidan igualmente las acciones y el contexto actual del canal.
    internal static ConversationProposal? Restore(string text, ConversationTurn turn, ConversationAgentConfig config) =>
        Restore(text, turn, config, out _);

    internal static ConversationProposal? Restore(string text, ConversationTurn turn, ConversationAgentConfig config,
        out bool noAction, DateOnly? localDate = null) =>
        Read(text, turn, config, receipt: true, out noAction, localDate: localDate);

    private static ConversationProposal? Read(string? text, ConversationTurn turn, ConversationAgentConfig config,
        bool receipt, out bool noAction, string culture = "", string? time = null, DateOnly? localDate = null)
    {
        noAction = false;
        if (string.IsNullOrWhiteSpace(text) || (!receipt && text.Length > TextLimits.LegalDocument)) return null;
        ConversationProposal? supplied;
        try { supplied = JsonSerializer.Deserialize<ConversationProposal>(text, AssistantChannelTurnBuilder.Json); }
        catch (JsonException) { return null; }

        if (supplied?.Actions is not { Count: >= 1 and <= 3 } actions) return null;
        if (actions.Count > 1 && actions.Any(item => item?.Kind == ConversationActionKind.OfferForm))
        {
            noAction = true;
            return null;
        }

        return Validate(supplied, turn, config, receipt, culture, time, localDate);
    }

    private static ConversationProposal? Validate(ConversationProposal supplied, ConversationTurn turn, ConversationAgentConfig config,
        bool receipt, string culture, string? time, DateOnly? localDate)
    {
        var actions = supplied.Actions;
        var message = AssistantChannelTurnBuilder.LastInput(turn);
        var cases = ConversationCasePolicy.WithOfferedForms(
            ConversationCasePolicy.ActiveCases(config, turn.Inbox, message?.Kind), turn.Candidates).ToDictionary(item => item.Id);
        var available = turn.AllowedActions.Where(item => ConversationCasePolicy.Allows(config, turn.Inbox, item.Kind))
            .Select(item => item.Kind).ToHashSet();
        var candidates = turn.Candidates.DistinctBy(item => item.DefinitionId).ToDictionary(item => item.DefinitionId);
        var output = new List<ConversationProposedAction>(actions.Count);
        foreach (var item in actions)
        {
            if (item is null || !available.Contains(item.Kind)) return null;
            if (!MatchesContract(item, cases, candidates)) return null;
            var clean = CleanAction(item, candidates, cases);
            if (receipt)
            {
                // Un recibo autenticado jamás se convierte en otra acción, tampoco el descarte de una oferta mixta.
                if (!AssistantChannelResolutionPolicy.CanRestore(clean, message, config.Knowledge, localDate)) return null;
                output.Add(clean);
                continue;
            }
            var resolved = AssistantChannelResolutionPolicy.Resolve(clean, message,
                item.CaseId is { } id ? cases[id] : null, config.Knowledge,
                available.Contains(ConversationActionKind.AnswerFromKnowledge), actions.Count == 1 && supplied.UnansweredTopic is not null,
                culture, time, localDate);
            if (resolved is null) return null;
            output.Add(resolved);
        }

        return new ConversationProposal(output, CleanTopic(supplied.MissingForm, turn))
        {
            UnansweredTopic = output.Any(action => action.Kind is ConversationActionKind.Handoff or ConversationActionKind.AnswerFromKnowledge)
                ? CleanTopic(supplied.UnansweredTopic, turn) : null,
        };
    }

    private static bool MatchesContract(ConversationProposedAction item, Dictionary<Guid, ConversationAgentCase> cases,
        Dictionary<Guid, StructuredFormOfferCandidate> candidates)
    {
        if (item.CaseId is { } caseId && (!cases.TryGetValue(caseId, out var currentCase) || currentCase.Action.Kind != item.Kind))
            return false;
        if (item.Kind is ConversationActionKind.ExactReply or ConversationActionKind.AskButtons && item.CaseId is null) return false;
        if (item.Kind is ConversationActionKind.OfferForm)
        {
            if (item.DefinitionId is not { } definition || !candidates.ContainsKey(definition)) return false;
            if (item.CaseId is { } declared && cases[declared].Action.FormId != definition) return false;
        }
        else if (item.DefinitionId is not null) return false;
        return true;
    }

    private static ConversationProposedAction CleanAction(ConversationProposedAction item,
        Dictionary<Guid, StructuredFormOfferCandidate> candidates,
        Dictionary<Guid, ConversationAgentCase> cases)
    {
        var used = item.Used?.Where(field => field is not null && candidates.TryGetValue(field.FormId, out var form)
            && (field.FieldId is null || form.Questions.Any(question => question.FieldId == field.FieldId)))
            .DistinctBy(field => (field.FormId, field.FieldId)).Select(field => CanonicalLabel(field, candidates[field.FormId])).ToArray() ?? [];
        IReadOnlyList<StructuredCapturedValue> prefill = [];
        if (item.DefinitionId is { } target)
        {
            var questions = candidates[target].Questions.ToDictionary(question => question.FieldId);
            prefill = item.Prefill?.Where(value => value is not null && questions.ContainsKey(value.FieldId))
                .DistinctBy(value => value.FieldId).Select(value => CleanPrefill(value, questions[value.FieldId].Type))
                .OfType<StructuredCapturedValue>().ToArray() ?? [];
        }
        var reply = item.Kind == ConversationActionKind.ExactReply && item.CaseId is { } exact
            ? cases[exact].Action.Text : item.Reply;
        return item with { Reply = reply, Used = used, Prefill = prefill };
    }

    private static StructuredCapturedValue? CleanPrefill(StructuredCapturedValue value, StructuredQuestionType type) =>
        type switch
        {
            StructuredQuestionType.ShortText or StructuredQuestionType.LongText when !string.IsNullOrWhiteSpace(value.Text)
                && value.Text.Length <= TextLimits.LongText => new(value.FieldId, Text: value.Text),
            StructuredQuestionType.Number when value.Number is not null => new(value.FieldId, Number: value.Number),
            StructuredQuestionType.Date when value.Date is not null => new(value.FieldId, Date: value.Date),
            StructuredQuestionType.YesNo when value.Bool is not null => new(value.FieldId, Bool: value.Bool),
            StructuredQuestionType.Choice when value.Choices is [{ } chosen] && chosen.ChoiceId != Guid.Empty =>
                new(value.FieldId, Choices: [new(chosen.ChoiceId, string.Empty, chosen.CatalogId)]),
            _ => null,
        };

    private static ConversationAgentUsedField CanonicalLabel(ConversationAgentUsedField used, StructuredFormOfferCandidate form) =>
        used with { Label = used.FieldId is { } id ? form.Questions.First(question => question.FieldId == id).Label : form.Name };

    private static StructuredMissingForm? CleanTopic(StructuredMissingForm? topic, ConversationTurn turn)
    {
        if (topic is null || string.IsNullOrWhiteSpace(topic.Topic) || topic.Topic.Length > TextLimits.OrganizationName ||
            string.IsNullOrWhiteSpace(topic.Description) || topic.Description.Length > TextLimits.Description) return null;

        var text = topic.Topic + " " + topic.Description;
        if (text.Any(char.IsControl) || text.Contains('@', StringComparison.Ordinal) ||
            text.Contains("://", StringComparison.Ordinal) || text.Count(char.IsDigit) >= 7 ||
            turn.Messages.Any(message => message.IsIncoming && message.Text.Trim() is { Length: >= 12 } raw &&
                text.Contains(raw, StringComparison.OrdinalIgnoreCase))) return null;

        var title = TextNormalizer.CleanName(topic.Topic);
        var description = TextNormalizer.CleanName(topic.Description);
        if (title is null || description is null || AssistantTopicPrivacyPolicy.CopiesPersonName(title, description, turn.Messages)) return null;
        return new StructuredMissingForm(turn.TurnId, turn.ChannelConversationId, title, description);
    }
}
