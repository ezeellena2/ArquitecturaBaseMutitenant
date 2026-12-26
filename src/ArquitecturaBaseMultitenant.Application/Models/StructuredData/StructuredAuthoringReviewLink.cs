using ArquitecturaBaseMultitenant.Application.Models.Auth;

namespace ArquitecturaBaseMultitenant.Application.Models.StructuredData;

public static class StructuredAuthoringReviewLink
{
    public const string OrganizationFormsPath = ReturnUrls.OrganizationFormsPath;

    public static string For(StructuredAuthoringKind kind, Guid id, Guid organizationId)
    {
        var path = kind == StructuredAuthoringKind.Form ? OrganizationFormsPath : OrganizationFormsPath + "/catalogos";
        return FormattableString.Invariant($"{path}/{id:D}?tenant={organizationId:D}");
    }

    /// <summary>La pantalla donde se carga una respuesta de ese formulario.</summary>
    public static string ForLoading(Guid formId, Guid organizationId) =>
        FormattableString.Invariant($"{OrganizationFormsPath}/{formId:D}/cargar?tenant={organizationId:D}");

    public static string ForCatalogImport(Guid id, Guid organizationId, StructuredAuthoringProposal proposal) =>
        WithImportSource(For(StructuredAuthoringKind.Catalog, id, organizationId), proposal);

    public static string WithImportSource(string reviewPath, StructuredAuthoringProposal proposal) =>
        reviewPath + FormattableString.Invariant($"&importTurn={proposal.TurnId:D}&importProposal={proposal.Id:D}");
}
