namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

public sealed record FormCorrectionCatalogOptionRow(Guid CatalogId, Guid Id, string FieldValuesJson)
{
    public override string ToString() => nameof(FormCorrectionCatalogOptionRow);
}

/// <summary>
/// Una opción de la fuente de un campo «De un catálogo» (E13), como la usa ese campo: su identidad, su código, su texto, su posición y
/// si está activa, sin su detalle, su valor ni los valores de sus propios campos. La proyecta el lector en la consulta: resolver,
/// mostrar, exportar u ordenar por una opción de la fuente no trae el jsonb de sus valores.
/// </summary>
public sealed record FormCatalogOptionRow(Guid Id, string Code, string CodeNormalized, string Text, int Position, bool IsActive)
{
    public override string ToString() => nameof(FormCatalogOptionRow);
}

public sealed record FormCatalogOptionTextRow(Guid CatalogId, Guid Id, string Text)
{
    public bool IsActive { get; init; }

    public override string ToString() => nameof(FormCatalogOptionTextRow);
}
