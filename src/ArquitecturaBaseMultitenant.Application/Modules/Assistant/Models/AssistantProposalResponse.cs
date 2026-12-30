using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

/// <summary>
/// La propuesta de un turno (ADR 0068 §8 y §9), leída por id desde la pantalla que la confirma. El estado y los nombres se
/// calculan en cada lectura, con los permisos de ese momento y en la empresa de la acción; nunca se guardan. <c>BaseVersion</c>
/// es la versión del registro cuando la IA preparó la propuesta: si difiere de <c>Target.Version</c>, cambió desde entonces.
/// </summary>
public sealed record AssistantProposalResponse(Guid Id, Guid ConversationId, AssistantProposalKind Kind, string Action, int Version,
    AssistantProposalState State, AssistantProposalUnavailableReason? UnavailableReason, IReadOnlyList<AssistantProposalValueResponse> Values,
    AssistantProposalTargetResponse? Target, uint? BaseVersion, string? AppliedLocation)
{
    public string? Title { get; init; }
    public string? Button { get; init; }
    public string? Effect { get; init; }
    public string? ConfirmIn { get; init; }
    public DateTime? ExpiresAtUtc { get; init; }
}

/// <summary>Un valor propuesto: el campo, el valor resuelto, su nombre leído del servidor y la clave de texto de la duda («Revisá»).</summary>
public sealed record AssistantProposalValueResponse(string Field, JsonElement Value, string? Label, string? Doubt)
{
    public string? FieldName { get; init; }
    public string? Before { get; init; }
}

/// <summary>El registro de una propuesta que edita o elimina, como está ahora, y el dato que lo distingue de otro del mismo nombre.</summary>
public sealed record AssistantProposalTargetResponse(Guid Id, string Label, uint Version, string? Detail);

/// <summary>
/// Lo que el mensaje del historial y del SSE dice de su propuesta, con su estado guardado (nueva, reemplazada o aplicada); lo
/// demás, también «no disponible» y «Sin confirmar», lo calcula el GET de la propuesta.
/// </summary>
public sealed record AssistantMessageProposalResponse(Guid Id, AssistantProposalKind Kind,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Action,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Version, AssistantProposalState State)
{
    /// <summary>El turno sellado de autoría, visible solo para su dueño autorizado.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? TurnId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? Content { get; init; }

    /// <summary>Preguntas agregadas o modificadas con respecto a la propuesta anterior que se corrigió.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<Guid>? ChangedQuestionIds { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AssistantProposalUnavailableReason? UnavailableReason { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? CreatedId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? CatalogId { get; init; }

    [JsonIgnore]
    internal IReadOnlyDictionary<Guid, string>? CatalogNames { get; init; }

    [JsonIgnore]
    internal JsonElement? ExamplePreview { get; init; }

    public override string ToString() => nameof(AssistantMessageProposalResponse);

    public StructuredAuthoringStateCheck? AuthoringCheck() => Kind switch
    {
        AssistantProposalKind.Form => new(Id, StructuredAuthoringKind.Form, CatalogId),
        AssistantProposalKind.Catalog => new(Id, StructuredAuthoringKind.Catalog, CatalogId),
        AssistantProposalKind.CatalogImport => new(Id, StructuredAuthoringKind.CatalogImport, CatalogId),
        _ => null,
    };

    public AssistantMessageProposalResponse PresentPublic(StructuredAuthoringAvailability visibility, IStructuredAuthoring authoring)
    {
        var shown = Present(visibility);
        if (shown.Kind != AssistantProposalKind.Form || shown.Content is not { } form) return shown;
        return shown with
        {
            Content = authoring.ProjectFormPreview(form, visibility.CanReadCatalogNames ? CatalogNames : null,
                ExamplePreview, visibility.CanReadTemplates),
            CatalogNames = null,
            ExamplePreview = null,
        };
    }

    public AssistantMessageProposalResponse Present(StructuredAuthoringAvailability visibility)
    {
        if (visibility.Unavailable is { } failure)
        {
            var reason = failure switch
            {
                StructuredAuthoringUnavailable.Permission => AssistantProposalUnavailableReason.Permission,
                StructuredAuthoringUnavailable.Module => AssistantProposalUnavailableReason.Module,
                StructuredAuthoringUnavailable.Target => AssistantProposalUnavailableReason.Target,
                _ => throw new ArgumentOutOfRangeException(nameof(visibility)),
            };
            return this with
            {
                State = AssistantProposalState.Unavailable,
                UnavailableReason = reason,
                Content = null,
                CreatedId = null,
                CatalogId = null,
                TurnId = null,
                ChangedQuestionIds = null,
                CatalogNames = null,
                ExamplePreview = null,
            };
        }
        return visibility.CreatedId is { } destination ? this with { State = AssistantProposalState.Applied, CreatedId = destination, TurnId = null } : this;
    }

    public static AssistantMessageProposalResponse From(Guid id, string action, int version, AssistantProposalStatus state) =>
        From(id, AssistantProposal.ActionKind, action, version, null, state);

    public static AssistantMessageProposalResponse From(Guid id, string kind, string? action, int? version, string? content,
        AssistantProposalStatus state)
    {
        var wireKind = kind switch
        {
            AssistantProposal.ActionKind => AssistantProposalKind.Action,
            AssistantProposal.FormKind => AssistantProposalKind.Form,
            AssistantProposal.CatalogKind => AssistantProposalKind.Catalog,
            AssistantProposal.CatalogImportKind => AssistantProposalKind.CatalogImport,
            _ => throw new InvalidOperationException("Unknown assistant proposal kind."),
        };
        var shown = state switch
        {
            AssistantProposalStatus.Replaced => AssistantProposalState.Replaced,
            AssistantProposalStatus.Applied => AssistantProposalState.Applied,
            _ => AssistantProposalState.New,
        };
        if (content is null) return new(id, wireKind, action, version, shown);
        var authoring = AssistantTurnJson.Restore<StructuredAuthoringDraft>(content);
        return new(id, wireKind, null, null, shown)
        {
            Content = authoring.Content,
            CatalogId = authoring.CatalogId,
            ChangedQuestionIds = authoring.ChangedQuestionIds,
            CatalogNames = authoring.CatalogNames,
            ExamplePreview = authoring.ExamplePreview,
        };
    }
}

/// <summary>La clave del intento de guardar desde una propuesta, para el encabezado Idempotency-Key de la ruta que guarda.</summary>
public sealed record AssistantProposalAttemptResponse(string IdempotencyKey);

/// <summary>El aviso de que la pantalla guardó: la versión nueva del registro, al editar.</summary>
public sealed record AssistantProposalAppliedRequest(uint? Version);

public enum AssistantProposalKind
{
    [JsonStringEnumMemberName("action")] Action,
    [JsonStringEnumMemberName("form")] Form,
    [JsonStringEnumMemberName("catalog")] Catalog,
    [JsonStringEnumMemberName("catalogImport")] CatalogImport,
}

public enum AssistantProposalState
{
    [JsonStringEnumMemberName("new")] New,
    [JsonStringEnumMemberName("replaced")] Replaced,
    [JsonStringEnumMemberName("applied")] Applied,
    [JsonStringEnumMemberName("unconfirmed")] Unconfirmed,
    [JsonStringEnumMemberName("unavailable")] Unavailable,
}

/// <summary>Por qué una propuesta ya no está disponible: sin el permiso, sin el módulo, de otra versión, sin destino o sin la cuenta.</summary>
public enum AssistantProposalUnavailableReason
{
    [JsonStringEnumMemberName("permission")] Permission,
    [JsonStringEnumMemberName("module")] Module,
    [JsonStringEnumMemberName("version")] Version,
    [JsonStringEnumMemberName("target")] Target,
    [JsonStringEnumMemberName("subject")] Subject,
}
