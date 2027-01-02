using ArquitecturaBaseMultitenant.Application.Models.Idempotency;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>Confirma que el documento se volvió a abrir, sin su contenido ni el plazo que pueda tener después.</summary>
public static class FormDocumentReopenReceipts
{
    public const string ReferenceKind = "action.document.reopen";

    public static IdempotentReplayResponse Saved(Guid documentId) =>
        IdempotentReplayResponse.Json(ReferenceKind, documentId, 200, new { saved = true });
}
