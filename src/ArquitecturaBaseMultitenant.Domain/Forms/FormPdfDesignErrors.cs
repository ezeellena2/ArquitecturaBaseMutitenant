using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

public static class FormPdfDesignErrors
{
    public static readonly Error Invalid = Error.Validation("Forms.PdfDesign.Invalid", "Check this part of the design.");
    public static readonly Error PdfNotFound = Error.NotFound("Forms.Record.PdfNotFound", "This response has no PDF.");
}
