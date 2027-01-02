using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;

namespace ArquitecturaBaseMultitenant.Application.Models.AssistantActions;

/// <summary>
/// Una acción declarada por su área (ADR 0068 §2): crea, edita o elimina un registro en una pantalla que ya existe y que
/// guarda por una ruta que ya existe. Es un dato: no tiene código que escriba. Cambiar sus campos es una versión nueva.
/// </summary>
public sealed record AssistantActionDefinition
{
    /// <summary>El id sin versión, como <c>users.invite</c>: área y verbo, en minúsculas.</summary>
    public required string Id { get; init; }

    public required int Version { get; init; }

    public required AssistantActionKind Kind { get; init; }

    /// <summary>El requisito de la ruta que guarda, copiado de su atributo.</summary>
    public required AssistantActionRequirement Requirement { get; init; }

    /// <summary>La clave del módulo que prende la acción, si es de un módulo; <c>null</c> en el núcleo.</summary>
    public string? Module { get; init; }

    /// <summary>
    /// Los otros módulos que también pide la ruta que guarda (su <c>[FeatureGate]</c> con todos), como el asistente para dar de
    /// alta un asistente de WhatsApp: sin cualquiera de ellos, la acción no se ofrece ni se aplica.
    /// </summary>
    [JsonIgnore]
    public IReadOnlyList<string> AlsoRequires { get; init; } = [];

    /// <summary>Todos los módulos que tienen que estar prendidos: <see cref="Module"/> y <see cref="AlsoRequires"/>.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> Modules => Module is null ? AlsoRequires : [Module, .. AlsoRequires];

    /// <summary>La ruta que guarda, con su verbo: <c>POST api/users/invitations</c>.</summary>
    public required string SaveRoute { get; init; }

    public required AssistantActionConfirmation Confirmation { get; init; }

    /// <summary>Dónde se confirma la propuesta: con un botón en el chat o abriendo la pantalla completa.</summary>
    public required AssistantActionConfirmIn ConfirmIn { get; init; }

    /// <summary>Por qué canales se ofrece y se ejecuta esta acción.</summary>
    public required CapabilityExposure Exposure { get; init; }

    /// <summary>La clave declarada de la pantalla donde se confirma o se ve esta acción.</summary>
    public required string Screen { get; init; }

    public AssistantActionEffect Effect { get; init; } = AssistantActionEffect.None;

    /// <summary>Para editar o eliminar: la lectura de la pantalla que encuentra el registro.</summary>
    public AssistantActionTarget? Target { get; init; }

    /// <summary>Los campos salen de la definición del destino (lo armado como dato, 0068 «Consecuencias»): no hay campos fijos.</summary>
    public bool FieldsFromTarget { get; init; }

    /// <summary>El campo exterior de una edición con columnas que la fuente resuelve según el destino.</summary>
    [JsonIgnore]
    public AssistantActionField? DynamicItemsField { get; init; }

    public IReadOnlyList<AssistantActionField> Fields { get; init; } = [];

    /// <summary>
    /// Si se puede revisar en la vista común de otro programa, que se arma con esta misma declaración. Se prende por acción: una
    /// definición nueva no queda habilitada por el solo hecho de poder dibujarla.
    /// </summary>
    [JsonIgnore]
    public bool HasView { get; init; }

    /// <summary>El campo que elige la empresa: el que nombra el requisito o, si no nombra ninguno, el registro <c>company</c>.</summary>
    [JsonIgnore]
    public string? CompanyFieldName => Requirement.CompanyField
        ?? Fields.SingleOrDefault(item => item is { Name: "company", Type: AssistantActionFieldType.Record })?.Name;

    /// <summary>El id con versión, como <c>users.invite@1</c>: sella la acción y arma sus textos.</summary>
    [JsonIgnore]
    public string Key => $"{Id}@{Version}";
}

/// <summary>La clase de una acción.</summary>
public enum AssistantActionKind
{
    Create,
    Edit,
    Remove,
    /// <summary>Otra, como dar de baja o reactivar.</summary>
    Other,
}

/// <summary>Cómo se confirma: el diálogo, la página sin guardar o la confirmación de quitar de esa pantalla.</summary>
public enum AssistantActionConfirmation
{
    Dialog,
    Page,
    RemoveConfirmation,
}

/// <summary>Dónde confirma la persona una propuesta: con un botón en la conversación o abriendo la pantalla completa.</summary>
public enum AssistantActionConfirmIn
{
    /// <summary>Botón de confirmación directo en el chat o en WhatsApp (si no sube a pantalla al resolver).</summary>
    Chat,
    /// <summary>Abre la pantalla completa precargada para revisar y confirmar.</summary>
    Screen,
}

/// <summary>El efecto fuera del sistema que tiene guardar (lista cerrada): la pantalla lo avisa antes de guardar.</summary>
public enum AssistantActionEffect
{
    None,
    /// <summary>Guardar le manda un mensaje a alguien, como una invitación o un aviso por correo.</summary>
    SendsMessage,
    /// <summary>Guardar cambia lo publicado en WhatsApp, como dejar de ofrecer un formulario y deprecar sus Flows en Meta.</summary>
    ChangesWhatsApp,
}

/// <summary>La lectura de la pantalla que encuentra el registro de una acción que edita o elimina.</summary>
public sealed record AssistantActionTarget(string ReadRoute);
