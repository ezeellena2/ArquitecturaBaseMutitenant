using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Errores al exportar respuestas de un formulario a Excel (E15); los textos están en FormsTexts.</summary>
public static class FormRecordExportErrors
{
    public const string TooManyCode = "Forms.RecordExport.TooMany";
    public static readonly Error TooMany = Error.Conflict(TooManyCode,
        "The limit is 10,000 responses. Narrow the table filters.");

    public const string TooManyRowsCode = "Forms.RecordExport.TooManyRows";
    public static readonly Error TooManyRows = Error.Conflict(TooManyRowsCode,
        "The Excel file would have more than 100,000 rows, one per item. Narrow the filters or remove the block from the columns.");

    public const string BusyCode = "Forms.RecordExport.Busy";
    public static readonly Error Busy = Error.Conflict(BusyCode,
        "You already have an export in progress. Wait for it to finish.");

    public const string TimedOutCode = "Forms.RecordExport.TimedOut";
    public static readonly Error TimedOut = Error.ServiceUnavailable(TimedOutCode,
        "We couldn't build the file. Try again.");

    public const string TooManyAtOnceCode = "Forms.RecordExport.TooManyAtOnce";
    public static Error TooManyAtOnce(int retryAfter) => Error.TooManyRequests(TooManyAtOnceCode,
        "There are too many exports in progress. Try again in a moment.",
        new Dictionary<string, object?> { ["retryAfter"] = retryAfter });
}
