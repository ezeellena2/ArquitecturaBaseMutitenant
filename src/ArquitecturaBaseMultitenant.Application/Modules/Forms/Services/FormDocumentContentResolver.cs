using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed record FormDocumentContent(StructuredDocumentContent? Model, string? Sha256,
    FormDocumentUnreadReason? UnreadReason, int? PageCount, FormCatalogSheetRead? Sheet, bool PdfReadLimitExceeded = false,
    bool SpreadsheetRowsExceeded = false) : IAsyncDisposable
{
    public ValueTask DisposeAsync() => Model is StructuredDocumentBinary binary ? binary.Content.DisposeAsync() : ValueTask.CompletedTask;
    public override string ToString() => nameof(FormDocumentContent);
}

/// <summary>Abre sólo el uso de Formularios retenido para este documento. No recibe claves ni rutas del canal.</summary>
internal sealed class FormDocumentContentResolver(IStoredFileReader files, IFileStore storage, IFormDocumentTextExtractor extractor)
{
    private static FormDocumentContent Unreadable() => new(null, null, FormDocumentUnreadReason.Unreadable, null, null);

    internal async Task<FormDocumentContent> ReadAsync(Guid documentId, Guid fileId, int maxPdfPages, CancellationToken ct)
    {
        var target = new StoredFileReadTarget(fileId, documentId);
        if (await files.FindRetainedAsync(FormDocument.FileUse, target, ct) is not { } file || file.Sha256 is not { Length: TextLimits.FileSha256 } digest)
            return Unreadable();
        await using var source = await storage.OpenReadAsync(file.StorageKey, ct);
        if (source is null) return Unreadable();
        var prepared = await extractor.PrepareAsync(source, file.MediaType, fromWhatsApp: true, maxPdfPages, ct);
        if (prepared.UnreadReason is { } reason)
            return new(null, null, reason, prepared.PageCount, null, prepared.PdfReadLimitExceeded, prepared.SpreadsheetRowsExceeded);

        var hash = digest.ToLowerInvariant();
        if (prepared.Text is { } text) return new(new StructuredDocumentText(text), hash, null, prepared.PageCount, null);
        if (prepared.Sheet is { } sheet) return new(null, hash, null, prepared.PageCount, sheet);

        var binary = await storage.OpenReadAsync(file.StorageKey, ct);
        return binary is null ? Unreadable()
            : new(new StructuredDocumentBinary(file.MediaType, binary), hash, null, prepared.PageCount, null);
    }
}
