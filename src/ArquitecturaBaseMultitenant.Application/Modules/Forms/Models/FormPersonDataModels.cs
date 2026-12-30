using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.OrganizationUsers;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>
/// Los topes de los datos de las personas (E16) que publica el contrato y controla <c>GrowingCollectionContractTests</c>.
/// </summary>
public static class FormPersonDataLimits
{
    /// <summary>Datos activos de una organización (105): los dados de baja no cuentan.</summary>
    public const int MaxActive = FormPersonDataDefinition.MaxActive;
    /// <summary>Los nombres de formularios que trae «Lo usan» de un dato en el listado.</summary>
    public const int MaxUsedByNames = 5;
}

/// <summary>El filtro de estado del listado de los datos de las personas (E16).</summary>
public enum FormPersonDataStatusFilter
{
    All,
    Active,
    Inactive,
}

/// <summary>
/// El listado de los datos de las personas (E16); <see cref="PagedRequest.Search"/> busca por el nombre o la clave, y sin
/// <see cref="PagedRequest.Sort"/> siguen en su posición (264).
/// </summary>
public sealed record ListFormPersonDataRequest : PagedRequest
{
    public static readonly IReadOnlyCollection<string> SortableFields = ["name", "key", "type", "catalogName", "status"];

    public FormPersonDataStatusFilter? Status { get; init; }
}

/// <summary>
/// Un dato de las personas en el listado (E16): <see cref="UsedBy"/> trae hasta cinco nombres de formularios que lo usan
/// (<c>null</c> sin <c>forms.read</c>) y <see cref="UsedByCount"/>, cuántos son; <see cref="ValueCount"/>, cuántas personas lo tienen.
/// </summary>
public sealed record FormPersonDataRow(Guid Id, string Key, string Name, FormPersonDataType Type, Guid? CatalogId,
    string? CatalogName, bool IsActive, IReadOnlyList<string>? UsedBy, int UsedByCount, int ValueCount, uint Version)
{
    public override string ToString() => nameof(FormPersonDataRow);
}

/// <summary>
/// Una pregunta que filtra con el dato según quien lo recibe, en el borrador o en la versión activa de un formulario (E16): lo que
/// nombra <c>InUse</c>, como <see cref="FormCatalogFieldUsageRow"/> en un campo de un catálogo.
/// </summary>
public sealed record FormPersonDataUsageRow(Guid PersonDataId, FormCatalogFieldUsage Usage)
{
    public override string ToString() => nameof(FormPersonDataUsageRow);
}

/// <summary>El alta de un dato de las personas (E16): la clave nace del nombre en la pantalla y queda fija al guardar (130).</summary>
public sealed record CreateFormPersonDataRequest(string? Name, string? Key, FormPersonDataType? Type, Guid? CatalogId)
{
    public override string ToString() => nameof(CreateFormPersonDataRequest);
}

/// <summary>
/// Guardar un dato de las personas con la versión leída (E16): la clave no viaja, porque no cambia. Cambiar el tipo o el catálogo
/// de un dato con valores pide <see cref="ConfirmValueRemoval"/>.
/// </summary>
public sealed record UpdateFormPersonDataRequest(Guid Id, string? Name, FormPersonDataType? Type, Guid? CatalogId, bool? IsActive,
    uint? Version, bool? ConfirmValueRemoval)
{
    public override string ToString() => nameof(UpdateFormPersonDataRequest);
}

/// <summary>Una lista para elegir de los datos de las personas (E16): paginada, con búsqueda por el nombre y en su orden.</summary>
public sealed record ListFormPersonDataLookupsRequest : PagedRequest;

/// <summary>Un catálogo a mano activo que puede ser la fuente de un dato (E16, precisión 2), con sus opciones activas.</summary>
public sealed record FormPersonDataCatalogRow(Guid Id, string Name, int OptionsCount)
{
    public override string ToString() => nameof(FormPersonDataCatalogRow);
}

/// <summary>Un dato activo de tipo catálogo, para «Dato de la persona» de un filtro según quien lo recibe (E16).</summary>
public sealed record FormPersonDataOptionRow(Guid Id, string Name, Guid? CatalogId)
{
    public override string ToString() => nameof(FormPersonDataOptionRow);
}

/// <summary>Una opción activa de la fuente de un dato, para cargarlo en la ficha de una persona (E16).</summary>
public sealed record FormPersonDataChoiceRow(Guid Id, string Text)
{
    public override string ToString() => nameof(FormPersonDataChoiceRow);
}

/// <summary>
/// La tabla de valores de las personas (E16): <see cref="Status"/> es el estado de la persona, como en Usuarios. Con
/// <c>sort=attribute</c> ordena por el dato <see cref="SortAttributeId"/> (264).
/// </summary>
public sealed record ListFormPersonDataValuesRequest : PagedRequest
{
    public static readonly IReadOnlyCollection<string> SortableFields = ["name", "attribute"];

    public OrganizationUserState? Status { get; init; }
    public Guid? SortAttributeId { get; init; }
}

/// <summary>
/// El valor de un dato de una persona al leerlo (E16, precisión 1): <see cref="Value"/> es el texto o la identidad de la opción,
/// y <see cref="Label"/>, lo que se muestra; <see cref="Inactive"/> marca una opción dada de baja, que se conserva.
/// </summary>
public sealed record FormPersonDataValueResponse(string Value, string Label, bool Inactive)
{
    public override string ToString() => nameof(FormPersonDataValueResponse);
}

/// <summary>
/// Una persona en la tabla de valores (E16), sin correo: <see cref="Values"/> va por la identidad de cada dato que tiene, y
/// <see cref="Version"/> es <c>null</c> si todavía no tiene valores guardados.
/// </summary>
public sealed record FormPersonDataValuesRow(Guid MemberId, string Name, IReadOnlyList<string> Roles, OrganizationUserState Status,
    IReadOnlyDictionary<Guid, FormPersonDataValueResponse> Values, uint? Version)
{
    public override string ToString() => nameof(FormPersonDataValuesRow);
}

/// <summary>
/// Un dato activo de la organización con su fuente (E16): las columnas de la tabla de valores, la pestaña «Datos», el dato que
/// ordena la tabla y los campos de la acción del asistente que carga los datos de una persona, por su <see cref="Key"/>.
/// <see cref="CatalogId"/> es <c>null</c> en uno de texto.
/// </summary>
public sealed record FormPersonDataActiveRow(Guid Id, string Name, FormPersonDataType Type, Guid? CatalogId, string Key)
{
    public uint Version { get; init; }

    public override string ToString() => nameof(FormPersonDataActiveRow);
}

/// <summary>Un dato activo de la organización, en la pestaña «Datos» de la ficha de una persona (E16).</summary>
public sealed record FormPersonDataDefinitionItem(Guid Id, string Name, FormPersonDataType Type)
{
    public override string ToString() => nameof(FormPersonDataDefinitionItem);
}

/// <summary>
/// La pestaña «Datos» de una persona (E16): los datos activos de la organización, sus valores por la identidad del dato y la
/// versión de su fila, <c>null</c> si todavía no tiene.
/// </summary>
public sealed record FormMemberPersonDataResponse(IReadOnlyList<FormPersonDataDefinitionItem> Definitions,
    IReadOnlyDictionary<Guid, FormPersonDataValueResponse> Values, uint? Version)
{
    public override string ToString() => nameof(FormMemberPersonDataResponse);
}

/// <summary>
/// Guardar los valores de una persona por delta (E16): un dato ausente se conserva y <c>null</c> lo limpia; un texto va tal cual y
/// uno de catálogo, con la identidad de su opción. <see cref="Version"/> es <c>null</c> si todavía no tiene fila.
/// </summary>
public sealed record UpdateMemberPersonDataRequest(Guid MemberId, IReadOnlyDictionary<Guid, string?>? Values, uint? Version)
{
    public override string ToString() => nameof(UpdateMemberPersonDataRequest);
}
