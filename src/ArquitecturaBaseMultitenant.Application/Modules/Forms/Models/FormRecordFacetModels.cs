using ArquitecturaBaseMultitenant.Application.Common.Pagination;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>
/// Los conteos de las dimensiones visibles de «Filtros» (<c>POST /api/organization/forms/{id}/records/facets</c>, E15, B6 y
/// precisión 7): <see cref="Dimensions"/> son <c>company</c>, <c>respondent</c>, <c>version</c>, <c>received</c> o
/// <c>field:&lt;id&gt;</c>, y sin ninguna devuelve solo el total. Los filtros son privados: nunca salen en <see cref="ToString"/>.
/// </summary>
public sealed record FormRecordFacetsRequest(FormRecordFiltersInput? Filters, IReadOnlyList<string?>? Dimensions)
{
    public override string ToString() => nameof(FormRecordFacetsRequest);
}

/// <summary>
/// Una página de las opciones de una dimensión, con su búsqueda (<c>POST /api/organization/forms/{id}/records/facet-options</c>,
/// E15, B6): la usa «Mostrar N más» cuando la dimensión tiene más de 20 opciones o vienen del servidor. No ordena por columnas.
/// </summary>
public sealed record FormRecordFacetOptionsRequest : PagedRequest
{
    public FormRecordFiltersInput? Filters { get; init; }

    public string? Dimension { get; init; }

    public override string ToString() => nameof(FormRecordFacetOptionsRequest);
}

/// <summary>Los nombres de las dimensiones de las facetas de la planilla (E15, §Contrato).</summary>
public static class FormRecordFacetKeys
{
    public const string Company = "company";
    public const string Respondent = "respondent";
    public const string Version = "version";
    public const string Received = "received";
    public const string Channel = FormRecordSortFields.Channel;
    public const string FieldPrefix = "field:";
}

/// <summary>Qué filtro cuenta una dimensión de las facetas: el que ignora al contar sus opciones (E15, B6).</summary>
public enum FormRecordFacetKind
{
    Company,
    Respondent,
    Version,
    Received,
    Channel,
    Field,
}

/// <summary>
/// Una dimensión de las facetas ya decidida contra el esquema fijo del pedido (E15, B6): su clave canónica, qué filtro ignora y, si es
/// una pregunta, la pregunta del esquema (con las versiones en que existía, para <c>notAsked</c>).
/// </summary>
public sealed record FormRecordFacetDimension(string Key, FormRecordFacetKind Kind, FormRecordSchemaQuestion? Question = null)
{
    public Guid? FieldId => Question?.FieldId;

    public override string ToString() => nameof(FormRecordFacetDimension);
}

/// <summary>
/// Lo que pagina el lector en SQL (E15, B6): las empresas, las personas o las opciones de una pregunta de catálogo que aparecen en
/// alguna respuesta del formulario. <see cref="OnlyIds"/> y <see cref="OnlyContactIds"/> acotan a lo que encontró buscar por nombre
/// (empresas o cuentas, y clientes); <see cref="LabelSearch"/> busca en la etiqueta sellada de una opción de catálogo.
/// <see cref="ManualCatalogId"/> es el catálogo a mano de la pregunta, cuyas opciones dadas de baja o borradas son <c>retired</c>, y
/// <see cref="CatalogMissing"/> dice que el catálogo ya no existe: todas sus opciones son <c>retired</c>.
/// </summary>
public sealed record FormRecordFacetOptionsQuery(
    FormRecordFacetDimension Dimension,
    IReadOnlySet<Guid>? OnlyIds = null,
    IReadOnlySet<Guid>? OnlyContactIds = null,
    string? LabelSearch = null,
    Guid? ManualCatalogId = null,
    bool CatalogMissing = false)
{
    public override string ToString() => nameof(FormRecordFacetOptionsQuery);
}

/// <summary>
/// Una opción de una dimensión paginada en SQL, con cuántas respuestas la tienen ignorando su propio filtro (E15, B6). Una empresa o
/// una opción de catálogo es <see cref="Id"/>; «Sin empresa» es <see cref="Id"/> en <c>null</c>; una persona es su cuenta o, con
/// <see cref="IsContact"/>, el contacto del cliente. <see cref="Label"/> es la última etiqueta sellada de una opción de catálogo.
/// </summary>
public sealed record FormRecordFacetOptionRow(Guid? Id, bool IsContact, string? Label, bool Retired, int Count)
{
    public override string ToString() => nameof(FormRecordFacetOptionRow);
}

/// <summary>
/// Una empresa o una persona que aparece en alguna respuesta del formulario (E15, B6): buscarla por nombre busca entre estas. Una
/// persona es su cuenta o, con <see cref="IsContact"/>, el contacto del cliente; «Sin empresa» no viene.
/// </summary>
public sealed record FormRecordFacetIdRow(Guid Id, bool IsContact)
{
    public override string ToString() => nameof(FormRecordFacetIdRow);
}

/// <summary>Cuántas respuestas tiene cada versión, opción propia o valor de sí o no, sin el filtro de su dimensión (E15, B6).</summary>
public sealed record FormRecordFacetCountRow(Guid? Id, bool? Bool, int Count, string? Channel = null)
{
    public override string ToString() => nameof(FormRecordFacetCountRow);
}

/// <summary>
/// Los conteos de una pregunta ignorando sus propias condiciones (E15, B6 y decisión 143): <see cref="Total"/> las respuestas que
/// cumplen lo demás, <see cref="Answered"/> las que la respondieron y <see cref="NotAsked"/> las de una versión que no la tenía.
/// <see cref="Unanswered"/>, como la condición <c>unanswered</c>, también cuenta las que no la tenían.
/// </summary>
public sealed record FormRecordFieldCounts(int Total, int Answered, int NotAsked)
{
    public int Unanswered => Total - Answered;

    public override string ToString() => nameof(FormRecordFieldCounts);
}

/// <summary>Un rango de recepción en UTC, con fin exclusivo.</summary>
public sealed record FormRecordReceivedRange(DateTime FromUtc, DateTime ToUtc)
{
    public override string ToString() => nameof(FormRecordReceivedRange);
}

/// <summary>Los tres rangos de «Recibida» en la zona de quien mira (precisión 8): hoy, los últimos siete días y este mes.</summary>
public sealed record FormRecordReceivedRanges(FormRecordReceivedRange Today, FormRecordReceivedRange Last7Days,
    FormRecordReceivedRange ThisMonth)
{
    public override string ToString() => nameof(FormRecordReceivedRanges);
}

/// <summary>Cuántas respuestas caen en cada rango de «Recibida», ignorando su propio filtro (E15, B6).</summary>
public sealed record FormRecordReceivedCounts(int Today, int Last7Days, int ThisMonth)
{
    public override string ToString() => nameof(FormRecordReceivedCounts);
}

/// <summary>
/// Lo que comparten las facetas de un pedido (E15, B6): el esquema fijo, los filtros decididos, las dimensiones pedidas y, si se pide
/// <c>received</c>, sus rangos en la zona de quien mira.
/// </summary>
public sealed record FormRecordFacetScope(FormRecordSchema Schema, FormRecordQuery Query,
    IReadOnlyList<FormRecordFacetDimension> Dimensions, FormRecordReceivedRanges? Received)
{
    public override string ToString() => nameof(FormRecordFacetScope);
}
