namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

/// <summary>Motivo sellado del mensaje de documentos. No contiene el nombre ni los valores del archivo.</summary>
public enum WhatsAppDocumentActionReasonKind
{
    DocumentProposed,
    DocumentAskedAmbiguous,
    DocumentAskedUnknown,
}
