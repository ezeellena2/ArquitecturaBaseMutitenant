namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

public sealed record FormEntryCatalogRow(FormCatalogStoredRow Catalog, FormCatalogPresentationRow? Presentation);

public sealed record FormEntryCatalogOptionsQuery(Guid Id, Guid CatalogId, string? Match, string[] FieldKeys)
{
    public override string ToString() => nameof(FormEntryCatalogOptionsQuery);
}

public sealed record FormEntryCatalogOptionsRow(Guid Id, int Total, FormCatalogStoredItemRow? SingleOption);
