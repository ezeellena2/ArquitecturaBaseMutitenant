using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Una respuesta recién escrita trae las preguntas y el tope sellados para validar sus archivos.</summary>
internal sealed record FormRecordWriteOutcome(FormStoredRecordSnapshotRow Snapshot,
    IReadOnlyList<FormDraftQuestion>? NewQuestions = null, int MaxFileBytes = 0)
{
    public FormDocumentCaptureFileRow? RetainedDocument { get; init; }

    public override string ToString() => nameof(FormRecordWriteOutcome);
}
