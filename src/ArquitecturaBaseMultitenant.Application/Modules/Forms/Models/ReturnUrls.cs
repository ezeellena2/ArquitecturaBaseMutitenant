using ArquitecturaBaseMultitenant.Application.Models.StructuredData;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>Rutas del front propias del módulo Formularios.</summary>
internal static class ReturnUrls
{
    public const string OrganizationFormsPath = StructuredAuthoringReviewLink.OrganizationFormsPath;
    public const string DocumentsPath = OrganizationFormsPath + "/documentos";

    public static string Document(Guid id) => FormattableString.Invariant($"{DocumentsPath}?documento={id:D}");

    /// <summary>La pantalla completa de una respuesta, que también abre quien la cargó.</summary>
    public static string OwnRecord(Guid formId, Guid recordId) =>
        FormattableString.Invariant($"{OrganizationFormsPath}/{formId:D}/respuestas/{recordId:D}/completa");

    public static string AuthoringReview(StructuredAuthoringKind kind, Guid id, Guid organizationId) =>
        StructuredAuthoringReviewLink.For(kind, id, organizationId);
}
