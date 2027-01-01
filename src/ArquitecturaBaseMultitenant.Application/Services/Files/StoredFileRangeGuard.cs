using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Services.Files;

/// <summary>Delega la doble comprobación del vínculo al servicio de archivos. Nunca convierte un rango en una descarga.</summary>
internal sealed class StoredFileRangeGuard(IStoredFileService files) : IFileRangeReader
{
    public async Task<Result<StoredFileResponse>> OpenAsync(StoredFileRange range, CancellationToken ct)
    {
        if (!await range.HasGrantAsync(ct)) return range.NotFound;
        var opened = await files.OpenAsync(range.Use, range.Target, StoredFileVariant.Content, ct);
        if (opened.IsFailure) return opened.Error;

        var file = opened.Value;
        var transferred = false;
        try
        {
            if (file.Delivery != StoredFileDelivery.InlineWithRanges || !file.Content.CanRead) return range.NotFound;
            if (!file.Content.CanSeek)
            {
                if (file.Content is not INativeFileRangeSource source) return range.NotFound;
                file = file with { Content = new StoredFileRangeStream(file.Content, source) };
            }
            if (file.Content.Length < 0 || !await range.HasGrantAsync(ct)) return range.NotFound;

            ct.ThrowIfCancellationRequested();
            transferred = true;
            return file;
        }
        finally
        {
            if (!transferred) await file.Content.DisposeAsync();
        }
    }
}
