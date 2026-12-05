namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;

/// <summary>
/// Escribe el Excel de las respuestas de un formulario (.xlsx con ClosedXML; E15, B8). Solo traslada celdas: qué columnas van, en
/// qué idioma y con qué formato lo decide el caso de uso. Un texto que empieza con <c>=</c>, <c>+</c>, <c>-</c> o <c>@</c> queda
/// literal. Application no referencia ClosedXML.
/// </summary>
public interface IFormRecordSpreadsheet
{
    /// <summary>Una planilla de una hoja: los encabezados y las filas que van llegando, cada celda con su tipo de Excel.</summary>
    Task<byte[]> WriteAsync(FormRecordSheetLayout layout, IAsyncEnumerable<IReadOnlyList<FormRecordCell>> rows, CancellationToken ct);
}

/// <summary>El nombre de la hoja y sus encabezados, en el idioma del pedido.</summary>
public sealed record FormRecordSheetLayout(string Name, IReadOnlyList<string> Headers)
{
    public override string ToString() => nameof(FormRecordSheetLayout);
}

/// <summary>
/// Una celda: un texto, un número, una fecha, una fecha y hora o un sí/no. <see cref="Format"/> es el formato de Excel del número, la
/// fecha o la fecha y hora; sin nada, la celda queda vacía.
/// </summary>
public sealed record FormRecordCell(string? Text, decimal? Number = null, DateOnly? Date = null, DateTime? Timestamp = null,
    bool? Boolean = null, string? Format = null)
{
    public static FormRecordCell Blank { get; } = new((string?)null);

    public override string ToString() => nameof(FormRecordCell);
}
