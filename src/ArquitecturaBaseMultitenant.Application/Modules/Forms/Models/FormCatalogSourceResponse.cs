using ArquitecturaBaseMultitenant.Application.Common.Pagination;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>Motivos por los que el selector de clientes o la vista previa de un catálogo llegan vacíos por falta de permiso (KAN-158, KAN-159).</summary>
public static class FormCatalogSourceRestrictions
{
    public const string CustomersPermissionRequired = "Forms.Catalog.CustomersPermissionRequired";
    public const string MembersPreviewPermissionRequired = "Forms.Catalog.MembersPreviewPermissionRequired";
}

/// <summary>La definición de la fuente «Miembros» (§4): su versión y el catálogo cerrado de columnas y operadores.</summary>
public sealed record FormCatalogSourceResponse(int Version, IReadOnlyList<FormCatalogSourceColumn> Columns);

public sealed record FormCatalogSourceColumn(string Key, FormCatalogColumnType Type, IReadOnlyList<string> Operators, bool CanDetail, bool CanSort);

/// <summary>Una persona de ejemplo, sin correo, con los nombres de sus empresas y sus roles (vacíos sin <c>users.read</c>, KAN-159).</summary>
public sealed record FormCatalogSampleMemberRow(Guid MemberId, string Name, IReadOnlyList<string> Companies, IReadOnlyList<string> Roles);

/// <summary>Un cliente de ejemplo de Clientes, sin teléfono (C12).</summary>
public sealed record FormCatalogSampleContactRow(Guid ContactId, string Name);

/// <summary>
/// Página de clientes de ejemplo de Clientes, sin teléfono (C12). Sin <c>whatsapp.customers</c>, llega vacía con
/// <see cref="RestrictedReason"/> (KAN-158), sin 403, para que la pantalla siga andando y diga por qué.
/// </summary>
public sealed record FormCatalogSampleContactsResponse(IReadOnlyList<FormCatalogSampleContactRow> Items, int Page, int PageSize,
    int TotalCount, int TotalPages, bool HasPrevious, bool HasNext, string? RestrictedReason = null)
{
    public static FormCatalogSampleContactsResponse FromPage(PagedResult<FormCatalogSampleContactRow> page) =>
        new(page.Items, page.Page, page.PageSize, page.TotalCount, page.TotalPages, page.HasPrevious, page.HasNext);

    public static FormCatalogSampleContactsResponse Restricted(int page, int pageSize, string reason) =>
        new([], page, pageSize, 0, 0, false, false, reason);
}

/// <summary>Una etiqueta que usan los contactos de la organización, con cuántos la tienen (C12).</summary>
public sealed record FormCatalogTagRow(string Name, int Contacts);
