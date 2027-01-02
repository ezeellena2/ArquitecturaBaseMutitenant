using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>Contenido privado cifrado por organización. El chat expone una proyección autorizada de estos datos.</summary>
public sealed record WhatsAppAssistantActionDetails(string? Text, string? Why, IReadOnlyList<ConversationAgentUsedField>? Used,
    IReadOnlyList<SealedWhatsAppConversationButton>? Buttons = null, string? CaseName = null, string? ReasonCode = null)
{
    public WhatsAppFormSuggestionPayload? FormSuggestion { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Guid? AuthoringQuestionFor { get; init; }

    /// <summary>El formulario «Solo en la app» cuyo enlace lleva el texto.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Guid? AppOnlyFormId { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public WhatsAppDocumentMenu? DocumentMenu { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public WhatsAppResponseMenu? ResponseMenu { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public WhatsAppPersonDetails? Person { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public WhatsAppPersonNotice? PersonNotice { get; init; }

    internal string Write() => JsonSerializer.Serialize(WithBoundedUsedFields());

    public static WhatsAppAssistantActionDetails? Read(string? json)
    {
        if (json is null) return null;
        try { return JsonSerializer.Deserialize<WhatsAppAssistantActionDetails>(json)?.WithBoundedUsedFields(); }
        catch (JsonException) { return null; }
    }

    private WhatsAppAssistantActionDetails WithBoundedUsedFields() => Used is { Count: > ConversationAgentContractLimits.MaxUsedFields }
        ? this with { Used = [.. Used.Take(ConversationAgentContractLimits.MaxUsedFields)] } : this;

    public override string ToString() => nameof(WhatsAppAssistantActionDetails);
}

public sealed record WhatsAppFormSuggestionPayload(Guid VersionId, string Name, StructuredSuggestionMode Mode,
    IReadOnlyList<StructuredCapturedValue> Prefill)
{
    public int? VersionNumber { get; init; }
    public IReadOnlyDictionary<Guid, string>? PrefillLabels { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public StructuredDocumentOfferReference? SourceDocument { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public StructuredDocumentBatchRow? Spreadsheet { get; init; }
    public override string ToString() => nameof(WhatsAppFormSuggestionPayload);
}

/// <summary>Solo guarda referencias del menú ofrecido. El texto para contestar se lee del bot al elegir.</summary>
public sealed record WhatsAppDocumentMenu(Guid FileId, Guid? CompanyId, Guid? TeamId, StructuredRecipient Sender,
    IReadOnlyList<WhatsAppDocumentMenuOption> Options)
{
    public override string ToString() => nameof(WhatsAppDocumentMenu);
}

public sealed record WhatsAppDocumentMenuOption(Guid Id, string Label, Guid? TeamId)
{
    public override string ToString() => nameof(WhatsAppDocumentMenuOption);
}

/// <summary>Identifica el destino de cada sugerencia histórica de formulario.</summary>
public static class WhatsAppFormSuggestionKind
{
    public const string Operator = "OperatorFormSuggestion";
    public const string DocumentOperator = "OperatorDocumentSuggestion";
    public const string Assistant = "AssistantFormSuggestion";

    internal static string For(StructuredSuggestionMode mode) => mode == StructuredSuggestionMode.Always ? Operator : Assistant;
}

public sealed record SealedWhatsAppConversationButton(string Text, Guid? DefinitionId = null, Guid? VersionId = null)
{
    public override string ToString() => nameof(SealedWhatsAppConversationButton);
}
