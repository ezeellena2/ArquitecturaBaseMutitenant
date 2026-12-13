using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormAuthoringGuard(ICurrentUser user, IPermissionService permissions, IFeatureService features)
{
    public Guid? BusinessActor => user.Access == Access.Business ? user.UserId : null;

    public Task<bool> IsEnabledAsync(CancellationToken ct) => features.IsEnabledAsync("forms", ct);

    public Task<IReadOnlyList<string>> ListPermissionsAsync(Guid actor, CancellationToken ct) =>
        permissions.GetOrganizationPermissionsAsync(actor, ct);

    public static bool CanRead(IReadOnlyList<string> granted, StructuredAuthoringKind kind) =>
        granted.Contains(ReadPermission(kind), StringComparer.Ordinal);

    public static bool CanManage(IReadOnlyList<string> granted, StructuredAuthoringKind kind) =>
        granted.Contains(ManagePermission(kind), StringComparer.Ordinal);

    public static bool CanUseOwnProposal(IReadOnlyList<string> granted, StructuredAuthoringKind kind) =>
        CanManage(granted, kind) && (kind != StructuredAuthoringKind.CatalogImport || CanRead(granted, kind));

    private static string ReadPermission(StructuredAuthoringKind kind) =>
        kind == StructuredAuthoringKind.Form ? Permissions.Forms.Read : Permissions.Forms.CatalogsRead;

    private static string ManagePermission(StructuredAuthoringKind kind) =>
        kind == StructuredAuthoringKind.Form ? Permissions.Forms.Manage : Permissions.Forms.CatalogsManage;
}
