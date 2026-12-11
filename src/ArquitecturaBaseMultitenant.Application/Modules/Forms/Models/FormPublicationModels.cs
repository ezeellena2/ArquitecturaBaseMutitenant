using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>
/// Lo que muestra el diálogo «Publicar en WhatsApp» (E14, §5 y T25): no escribe nada y devuelve el <see cref="ContentHash"/> del
/// borrador guardado que luego exige <c>POST …/publications</c> (T8). <see cref="Warnings"/> son los avisos de los filtros por
/// destinatario (E16), que no frenan. <see cref="NextRecordNumber"/> es la próxima respuesta, armada como su número visible
/// (<c>REL-000013</c>): al reactivar un formulario dado de baja, la numeración sigue (E17). <see cref="Reactivates"/> dice si publicar
/// esto reactiva uno dado de baja: el diálogo pasa a «Reactivar» y lo devuelve en <c>reactivate</c> al publicar (revisión de la E17).
/// </summary>
public sealed record PublicationCheckResponse(string ContentHash, bool CanPublish, int NextVersionNumber, bool HasConnectedNumber,
    bool HasAccountWithoutFlow, IReadOnlyList<FormPublicationIssueResponse> Issues,
    IReadOnlyList<FormPublicationChangeResponse> Changes, IReadOnlyList<FormPublicationWarningResponse> Warnings,
    string NextRecordNumber, bool Reactivates,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? ComponentCount = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool AppOnly = false)
{
    public override string ToString() => nameof(PublicationCheckResponse);
}

/// <summary>
/// Un problema detectado al comprobar o al publicar (E14, T24 y T26): apunta a una pregunta (<see cref="FieldId"/>), una opción
/// (<see cref="ChoiceId"/>), un título de sección (<see cref="TitleId"/>) o al formulario entero.
/// </summary>
public sealed record FormPublicationIssueResponse(Guid? FieldId, Guid? TitleId, Guid? ChoiceId, string Path, string Code,
    int? Limit, int? Length,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Reason = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Minimum = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool WhatsApp = false);

/// <summary>Un cambio del borrador respecto de la versión activa, para «Qué se publica» (E14, §5).</summary>
public sealed record FormPublicationChangeResponse(FormPublicationChangeKind Kind, Guid FieldId, string Label)
{
    public override string ToString() => nameof(FormPublicationChangeResponse);
}

/// <summary>La respuesta 202 al iniciar o repetir con la misma clave una publicación en WhatsApp (E14, §5).</summary>
public sealed record FormPublicationAcceptedResponse(Guid PublicationId, FormPublicationState State);

/// <summary>El estado detallado de una publicación (E14, §5 y decisión 175), en el detalle del formulario y en las rutas de publicación.</summary>
public sealed record FormPublicationResponse(Guid Id, FormPublicationState State, int VersionNumber, string? FlowName,
    string? ErrorCode, IReadOnlyList<FormPublicationIssueResponse>? Issues, string? RequestedBy = null)
{
    public override string ToString() => nameof(FormPublicationResponse);
}

/// <summary>El enlace interactivo temporal de la vista oficial de Meta (E14, §5 y decisión 176).</summary>
public sealed record FormPreviewLinkResponse(string Url, DateTime ExpiresAtUtc)
{
    public override string ToString() => nameof(FormPreviewLinkResponse);
}

/// <summary>Trabajo técnico listo en <c>platform.FormPublicationWorks</c> para el worker de publicación (E14, B5).</summary>
public sealed record FormPublicationWorkRow(Guid PublicationId, ExecutionActor Actor);

/// <summary>Publicación abierta de una organización por reencolar al habilitar el módulo <c>forms</c> (KAN-427, KAN-472).</summary>
public sealed record FormPublicationOpenWorkRow(Guid Id, DateTime? NextCheckAtUtc);

/// <summary>
/// Lo que reclama una fase del worker de publicación antes de hablar con el canal fuera de toda UoW (E14, §6.4):
/// cuando <see cref="IsCheckOnly"/> es <c>true</c>, solo verifica el estado (<c>GetPublicationAsync</c>) sin repetir un POST.
/// <see cref="LeaseExpiresAtUtc"/> es el vencimiento del lease tomado, que el worker renueva mientras el canal trabaja.
/// </summary>
public sealed record FormPublicationExecution(Guid PublicationId, bool IsCheckOnly, StructuredFormVersion? Version,
    DateTime LeaseExpiresAtUtc)
{
    public override string ToString() => nameof(FormPublicationExecution);
}
