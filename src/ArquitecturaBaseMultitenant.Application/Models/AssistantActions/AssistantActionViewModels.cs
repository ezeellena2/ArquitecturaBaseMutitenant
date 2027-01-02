using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Application.Models.AssistantActions;

/// <summary>Lo que llega a revisar la vista común: el destino y los datos, por nombre o por identificador, aunque falte algo.</summary>
public sealed record AssistantActionReviewInput(AssistantActionDefinition Action, string? Target, Guid? TargetId,
    IReadOnlyList<AssistantActionInput> Values)
{
    /// <summary>Los motivos de una revisión anterior que siguen sin corregir, por campo: no se olvidan al volver a revisar.</summary>
    public IReadOnlyDictionary<string, string> Issues { get; init; } = new Dictionary<string, string>();
}

/// <summary>
/// Una acción preparada sin guardar: lo resuelto por identificador con sus versiones, lo que se muestra y qué falta corregir.
/// <c>Inputs</c> nombra cada dato por su identificador, así corregir uno no vuelve a buscar los demás.
/// </summary>
public sealed record AssistantActionPrepared(AssistantActionResolution Resolution, AssistantActionReview Review,
    IReadOnlyList<AssistantActionField> Fields, IReadOnlyList<AssistantActionInput> Inputs, IReadOnlyDictionary<string, string> Issues);

/// <summary>
/// La vista de una acción como la fija <c>docs/contracts/mcp-views.json</c> (K1). Ningún estado autoriza a guardar, y no lleva
/// claves, comprobantes ni direcciones.
/// </summary>
public sealed record AssistantActionView(string State)
{
    public const int CurrentVersion = 1;
    public const string Ready = "ready";
    public const string NeedsReview = "review";
    public const string Done = "done";
    public const string Blocked = "blocked";
    public const string Unconfirmed = "unconfirmed";

    public int ViewVersion { get; } = CurrentVersion;
    public AssistantActionViewProposal? Proposal { get; init; }
    public IReadOnlyList<AssistantActionViewIssue>? Issues { get; init; }
    public string? Summary { get; init; }
    public string? Reason { get; init; }
    /// <summary>Cómo está ahora lo que no se sabe si se guardó. Nunca dice que se hizo.</summary>
    public string? CurrentSummary { get; init; }
}

/// <summary>La propuesta que dibuja la vista: lo que va a pasar, sobre qué y con qué datos, todo en el idioma de quien la mira.</summary>
public sealed record AssistantActionViewProposal(string Id, int Version, string Title, string Button, string Effect, string ConfirmIn,
    IReadOnlyList<AssistantActionViewField> Fields, IReadOnlyList<AssistantActionViewValue> Values)
{
    public DateTime? ExpiresAtUtc { get; init; }
    public string? ConnectionName { get; init; }
    public AssistantActionViewTarget? Target { get; init; }
    public IReadOnlyList<string>? Details { get; init; }
}

/// <summary>El destino, con su nombre y el dato que lo distingue. Su identificador y su versión no salen a la vista.</summary>
public sealed record AssistantActionViewTarget(string Label, string? Detail);

/// <summary>Un campo de la acción con su nombre visible y los límites que ya declara.</summary>
public sealed record AssistantActionViewField(string Name, string Type, bool Required, string FieldName)
{
    public int? MaxLength { get; init; }
    public int? MaxItems { get; init; }
    public decimal? Minimum { get; init; }
    public decimal? Maximum { get; init; }
    public string? DependsOn { get; init; }
    public string? ItemKey { get; init; }
    public IReadOnlyList<AssistantActionViewField>? ItemFields { get; init; }
}

/// <summary>Un dato propuesto, u operación de una lista, con los nombres autorizados de lo que elige.</summary>
public sealed record AssistantActionViewValue(string Field, [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] JsonElement Value)
{
    public string? FieldName { get; init; }
    public string? Label { get; init; }
    public string? Doubt { get; init; }
    public string? Before { get; init; }
    public IReadOnlyDictionary<string, string>? RowLabels { get; init; }
}

/// <summary>Algo para corregir antes de seguir, en su campo o general.</summary>
public sealed record AssistantActionViewIssue(string Code, string Message)
{
    public string? Field { get; init; }
}

/// <summary>Cómo está hoy un campo que se puede corregir: los elegidos con su nombre o el valor simple.</summary>
public sealed record AssistantActionViewControl
{
    public IReadOnlyList<AssistantActionViewOption>? Selected { get; init; }
    public JsonElement? Current { get; init; }
}

/// <summary>Una opción ya elegida, con el identificador que espera la corrección y su nombre.</summary>
public sealed record AssistantActionViewOption(string Value, string Label);

/// <summary>La vista lista para entregar y, aparte, cómo está hoy cada campo.</summary>
public sealed record AssistantActionViewResult(AssistantActionView View, IReadOnlyDictionary<string, AssistantActionViewControl> Controls);

/// <summary>Los motivos propios de la vista. Los demás son los códigos de error del área.</summary>
public static class AssistantActionViewIssues
{
    public const string Required = "AssistantActions.View.Required";
    public const string NoChanges = "AssistantActions.View.NoChanges";
    public const string Similar = "AssistantActions.View.Similar";
    /// <summary>La clave de un motivo general, que no es de ningún campo.</summary>
    public const string General = "";
}
