using System.Text.Json;

namespace ArquitecturaBaseMultitenant.Application.Models.AssistantActions;

/// <summary>Lo que escribió el modelo para un campo, sin resolver: un texto, una lista o las operaciones de editar.</summary>
public sealed record AssistantActionInput(string Field, JsonElement Value);

/// <summary>Una acción sin resolver: la acción, el destino como lo escribió el modelo y sus valores.</summary>
public sealed record AssistantActionDraft(AssistantActionDefinition Action, string? Target, IReadOnlyList<AssistantActionInput> Values)
{
    /// <summary>El MCP usa ids exactos para el destino y la empresa, en vez de buscarlos por nombre.</summary>
    public Guid? TargetId { get; init; }
    public Guid? CompanyId { get; init; }

    /// <summary>Una acción de MCP requiere referencias inequívocas porque se ejecuta directamente.</summary>
    public bool RequireExactReferences { get; init; }

    /// <summary>
    /// Un borrador que se revisa en la vista común: puede estar incompleto y nombra lo elegido por su identificador. La fuente
    /// conserva lo válido y devuelve en <see cref="AssistantActionResolution.Issues"/> el motivo de lo que no.
    /// </summary>
    public bool ForReview { get; init; }
}

/// <summary>Un campo resuelto: lo que escribió el modelo, el id permitido y la duda («Revisá»), nunca un nombre.</summary>
public sealed record AssistantActionResolvedValue(string Field, JsonElement Written, JsonElement? Resolved, string? Doubt);

/// <summary>Identidad y versión de una referencia que condiciona el cambio, sin nombres ni valores de la cuenta.</summary>
public sealed record AssistantActionReference(string Kind, Guid Id, uint Version);

/// <summary>Una acción resuelta: el destino y la versión que tenía al resolver (editar y eliminar) y cada campo.</summary>
public sealed record AssistantActionResolution(
    AssistantActionDefinition Action, Guid? TargetId, uint? BaseVersion, IReadOnlyList<AssistantActionResolvedValue> Values)
{
    /// <summary>
    /// Las cuentas de las personas que nombra (el destino o un <c>Record</c> de una persona): quedan como sujetos del mensaje, y
    /// si una se da de baja, la propuesta queda «ya no disponible» (ADR 0068 §8). Las conoce solo la fuente.
    /// </summary>
    public Guid? CompanyId { get; init; }

    public IReadOnlyList<Guid> SubjectUserIds { get; init; } = [];
    public IReadOnlyList<AssistantActionSubjectLabel> SubjectLabels { get; init; } = [];
    /// <summary>Límites enteros previos autorizados por la fuente. No se toman del texto de la propuesta.</summary>
    internal IReadOnlyDictionary<string, int>? PreviousNumbers { get; init; }
    public bool NeedsScreen { get; init; }
    public IReadOnlyList<AssistantActionReference> References { get; init; } = [];

    /// <summary>Solo en un borrador <see cref="AssistantActionDraft.ForReview"/>: la ruta de cada dato rechazado con su código.</summary>
    public IReadOnlyDictionary<string, string[]>? Issues { get; init; }
}

/// <summary>Etiqueta visible de una persona incluida al resolver una acción (KAN-51).</summary>
public sealed record AssistantActionSubjectLabel(Guid UserId, string Label);

/// <summary>
/// El destino de una propuesta como está ahora: su id, su nombre leído del servidor y su versión. <c>Detail</c> es el dato que
/// lo distingue de otro con el mismo nombre (el correo de una persona) o, al borrar, lo que se va con él; null si el nombre ya alcanza.
/// </summary>
public sealed record AssistantActionTargetView(Guid Id, string Label, uint Version, string? Detail = null);

/// <summary>
/// Un valor de una propuesta como lo dibuja la pantalla: un campo simple con su valor (el id, si es una opción o un registro),
/// un elemento de un <c>Choices</c> como <c>{op, id}</c> y una fila de un <c>Items</c> como <c>{op, key, row?}</c>, cada uno
/// con su nombre leído del servidor y su duda.
/// </summary>
public sealed record AssistantActionValueView(string Field, JsonElement Value, string? Label, string? Doubt)
{
    public string? FieldName { get; init; }
    public string? Before { get; init; }

    /// <summary>En una fila, el nombre de cada opción o registro que propone, por columna. Nunca su identificador.</summary>
    public IReadOnlyDictionary<string, string>? RowLabels { get; init; }
}

/// <summary>Una propuesta guardada, vuelta a resolver con los permisos de ahora: el destino de ahora y lo que se muestra.</summary>
public sealed record AssistantActionReview(AssistantActionTargetView? Target, IReadOnlyList<AssistantActionValueView> Values)
{
    /// <summary>Lo que se pidió no se puede repetir en un canal que lee otra persona. Solo la fuente lo sabe.</summary>
    public bool IsPrivate { get; init; }

    /// <summary>Antes de marcar Aplicada, el área debe comprobar el guardado bajo bloqueo.</summary>
    internal bool RequiresWriteGuard { get; init; }

    public string? Effect { get; init; }
    public bool NeedsScreen { get; init; }
    public IReadOnlyList<AssistantActionReference> References { get; init; } = [];

    /// <summary>El detalle del área para leer antes de confirmar: qué va a poder hacer la persona o qué se va al quitar.</summary>
    public IReadOnlyList<string> Details { get; init; } = [];

    /// <summary>
    /// Cómo está hoy cada campo que se puede corregir, con la misma forma que lo propuesto. Un <c>Choices</c> lleva un
    /// <c>{op: "add", id}</c> por elegido. Un campo sin lectura no figura: la vista muestra solo lo propuesto.
    /// </summary>
    public IReadOnlyList<AssistantActionValueView> Current { get; init; } = [];
}

/// <summary>Una página de opciones de un <c>Choice</c> o un <c>Choices</c>, con la búsqueda y el valor del campo del que depende.</summary>
public sealed record AssistantActionChoiceRequest(
    AssistantActionDefinition Action, string Field, string? Search, int Page, string? DependsOnValue)
{
    /// <summary>El registro elegido en el campo del que depende, por su identificador: la vista no vuelve a buscarlo por nombre.</summary>
    public Guid? DependsOnId { get; init; }
}

/// <summary>Una opción de una definición: su id y su nombre.</summary>
public sealed record AssistantActionChoiceRow(string Id, string Name);

/// <summary>
/// Las claves de duda («Revisá») que publican las fuentes en cada valor resuelto; el front las traduce. Son códigos, no
/// textos: el núcleo no guarda el texto.
/// </summary>
public static class AssistantActionDoubts
{
    /// <summary>
    /// Hay más de una opción parecida al texto: queda la igual, o la primera por nombre, y la persona la revisa. En el destino
    /// no hay duda: con varias personas parecidas, la fuente lo rechaza con esta clave y el modelo pregunta.
    /// </summary>
    public const string Similar = "Assistant.Action.Doubt.Similar";
}
