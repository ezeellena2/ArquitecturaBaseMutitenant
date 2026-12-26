namespace ArquitecturaBaseMultitenant.Application.Models.StructuredData;

/// <summary>Forma ofrecible con su descripción y preguntas, sin valores de respuestas ni de catálogos dinámicos.</summary>
public sealed record StructuredFormOfferCandidate(
    Guid DefinitionId, Guid VersionId, string Name, string? OfferWhen, IReadOnlyList<StructuredOfferQuestion> Questions)
{
    public const int MaxPerTurn = 100;
    public override string ToString() => nameof(StructuredFormOfferCandidate);
}

public sealed record StructuredOfferQuestion(Guid FieldId, string Label, StructuredQuestionType Type, bool Required)
{
    public override string ToString() => nameof(StructuredOfferQuestion);
}

/// <summary>Tema generalizado por el agente. El canal aporta las identidades para contar sin duplicados.</summary>
public sealed record StructuredMissingForm(Guid TurnId, Guid ChannelConversationId, string Topic, string Description)
{
    public Guid? ReporterId { get; init; }
    public DateTime? AskedAtUtc { get; init; }

    public override string ToString() => nameof(StructuredMissingForm);
}

/// <summary>Un formulario que ya existe y se completa únicamente en la app.</summary>
public sealed record StructuredAppOnlyForm(Guid DefinitionId, string Name)
{
    public override string ToString() => nameof(StructuredAppOnlyForm);
}

public enum StructuredSuggestionMode
{
    Assistant,
    Always,
}

public sealed record StructuredRecordSuggestion(Guid DefinitionId, Guid VersionId, StructuredSuggestionMode Mode,
    IReadOnlyList<StructuredCapturedValue> Prefill)
{
    public Guid SuggestionId { get; init; }
    public string? Name { get; init; }
    public int? VersionNumber { get; init; }
    public IReadOnlyDictionary<Guid, string>? PrefillLabels { get; init; }
    public override string ToString() => nameof(StructuredRecordSuggestion);
}

public sealed record StructuredProposedValue(Guid FieldId, string Value, bool Corrected)
{
    public Guid? ItemId { get; init; }
    public override string ToString() => nameof(StructuredProposedValue);
}
