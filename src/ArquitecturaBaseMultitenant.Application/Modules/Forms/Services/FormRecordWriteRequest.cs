using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Captura validada por el canal, con la clave de idempotencia solo para una carga web.</summary>
internal sealed record FormRecordWriteRequest(StructuredRecordCapture Capture, Guid? WebKey = null)
{
    public string Channel => WebKey is null ? FormRecord.WhatsAppChannel : FormRecord.WebChannel;
    public FormReviewedDocumentCapture? ReviewedDocument { get; init; }
    public FormDocumentCaptureSource? AutomaticDocument { get; init; }

    public override string ToString() => nameof(FormRecordWriteRequest);
}
