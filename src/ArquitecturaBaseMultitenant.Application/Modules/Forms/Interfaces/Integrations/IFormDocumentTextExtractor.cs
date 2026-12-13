using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;

/// <summary>Prepara una copia ya verificada por su contenido para el circuito local de documentos.</summary>
public interface IFormDocumentTextExtractor
{
    Task<FormDocumentPreparation> PrepareAsync(Stream content, string mediaType, bool fromWhatsApp, int maxPdfPages, CancellationToken ct);
}

public sealed record FormDocumentPreparation(string? Text = null, FormCatalogSheetRead? Sheet = null, int? PageCount = null,
    FormDocumentUnreadReason? UnreadReason = null, bool PdfReadLimitExceeded = false, bool SpreadsheetRowsExceeded = false)
{
    public override string ToString() => nameof(FormDocumentPreparation);
}
