using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;

namespace ArquitecturaBaseMultitenant.Application.Models.StructuredData;

public enum StructuredAuthoringKind
{
    [JsonStringEnumMemberName("form")] Form,
    [JsonStringEnumMemberName("catalog")] Catalog,
    [JsonStringEnumMemberName("catalogImport")] CatalogImport,
}

public enum StructuredAuthoringChannel
{
    Home,
    WhatsApp,
}

/// <summary>El turno y la persona se sellan en el servidor; no vienen del modelo.</summary>
public sealed record StructuredAuthoringProposal(Guid Id, Guid TurnId, Guid RequestedByUserId, DateTime RequestedAtUtc,
    StructuredAuthoringChannel Channel, StructuredAuthoringKind Kind, JsonElement Content, JsonElement Draft, Guid? CatalogId = null)
{
    public StructuredAuthoringSpreadsheet? Spreadsheet { get; init; }
    public IReadOnlyDictionary<string, int>? SpreadsheetColumns { get; init; }
    public bool? SpreadsheetHasHeaderRow { get; init; }
    public override string ToString() => nameof(StructuredAuthoringProposal);
}

/// <summary>Identidades selladas por Assistant y acotadas al mensaje que subió la planilla.</summary>
public sealed record StructuredAuthoringSpreadsheet(Guid OwnerId, Guid ConversationId, Guid MessageId, Guid AttachmentId);

public sealed record StructuredAuthoringFile(string FileName, Stream Content)
{
    public override string ToString() => nameof(StructuredAuthoringFile);
}

public sealed record StructuredAuthoringOutcome(Guid ProposalId, Guid CreatedId, StructuredAuthoringKind Kind);
public sealed record StructuredAuthoringStateCheck(Guid ProposalId, StructuredAuthoringKind Kind, Guid? CatalogId);
public sealed record StructuredAuthoringAvailability(Guid ProposalId, Guid? CreatedId = null, StructuredAuthoringUnavailable? Unavailable = null)
{
    public bool CanReadCatalogNames { get; init; }
    public bool CanReadTemplates { get; init; }
}

public enum StructuredAuthoringUnavailable { Module, Permission, Target }

public sealed record StructuredAuthoringRead(StructuredAuthoringKind Kind, int Page, string? Search = null)
{
    public override string ToString() => nameof(StructuredAuthoringRead);
}

public sealed record StructuredAuthoringSnapshot(JsonElement Items, bool HasMore)
{
    public override string ToString() => nameof(StructuredAuthoringSnapshot);
}

public sealed record StructuredAuthoringRequest(StructuredAuthoringKind Kind, JsonElement Arguments)
{
    public StructuredAuthoringSpreadsheetInput? Spreadsheet { get; init; }
    public StructuredAuthoringExampleOffer? Example { get; init; }
    public override string ToString() => nameof(StructuredAuthoringRequest);
}

public sealed record StructuredAuthoringSpreadsheetInput(Guid AttachmentId, StructuredAuthoringSpreadsheetSample Sample);

public sealed record StructuredAuthoringPreparedExample(string? Text, IReadOnlyList<StructuredDocumentTemplate> Templates)
{
    public override string ToString() => nameof(StructuredAuthoringPreparedExample);
}

/// <summary>Origen y candidatos de plantilla que este claim envió al proveedor. No proviene de los argumentos de la herramienta.</summary>
public sealed record StructuredAuthoringExampleOffer(Guid AttachmentId, IReadOnlyList<Guid> TemplateIds);

/// <summary>El único contenido de las planillas que se incorpora al contexto del modelo.</summary>
public sealed record StructuredAuthoringSpreadsheetSample(IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<string?>> Rows, int Total)
{
    public override string ToString() => nameof(StructuredAuthoringSpreadsheetSample);
}

public sealed record StructuredAuthoringDraft(StructuredAuthoringKind Kind, JsonElement Content, JsonElement Draft, Guid? CatalogId = null)
{
    public string? CorrectedPrefix { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? ExampleAttachmentId { get; init; }
    /// <summary>Únicamente para la vista privada de la propuesta. El historial del modelo usa solo Content.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? ExamplePreview { get; init; }
    /// <summary>Etiquetas ya autorizadas durante la preparación. Solo se proyectan con permiso de lectura vigente.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<Guid, string>? CatalogNames { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<Guid>? ChangedQuestionIds { get; init; }
    public Guid? SpreadsheetAttachmentId { get; init; }
    /// <summary>Mensaje original sellado por el servidor cuando la planilla se reutiliza en el Inicio.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Guid? SpreadsheetMessageId { get; init; }
    public IReadOnlyDictionary<string, int>? SpreadsheetColumns { get; init; }
    public bool? SpreadsheetHasHeaderRow { get; init; }

    public override string ToString() => nameof(StructuredAuthoringDraft);
}

public enum StructuredAuthoringDeclineReason
{
    Permission,
    Existing,
}

public sealed record StructuredAuthoringDecline(StructuredAuthoringKind Kind, StructuredAuthoringDeclineReason Reason, Guid? ExistingId);
