using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Limpia las imágenes antes de la transacción. Vincula las capturas y el único video ya verificado al guardar el pedido.</summary>
internal sealed partial class HelpdeskCaptureWriter(IFileStorageStatus storage, IFileIntake intake, StoredFileWriter files,
    IHelpdeskRequestRepository requests, IHelpdeskVideoRepository videos, IHelpdeskVideoAttachmentRepository attachments,
    ILogger<HelpdeskCaptureWriter> logger)
{
    internal bool Available => storage.IsConfigured;

    internal async Task<HelpdeskVideoLimitsResponse?> VideoLimitsAsync(CancellationToken ct) =>
        HelpdeskVideoLimitsResponse.From(await videos.LimitsAsync(ct), Available);

    internal Task<Guid?> ConsumeVideoAsync(Guid grantId, HelpdeskMemberAccess member, CancellationToken ct) =>
        attachments.ConsumeAsync(grantId, HelpdeskVideoUploadGuard.Owner(member), ct);

    internal Error? Check(IReadOnlyList<HelpdeskCapture> captures, HelpdeskSettingsResponse? settings)
    {
        if (captures.Count == 0) return null;
        if (!Available) return HelpdeskRequestErrors.FilesUnavailable;
        if (captures.Count > (settings?.MaxCaptures ?? HelpdeskSettingsLimits.DefaultCaptures))
            return HelpdeskRequestErrors.TooManyFiles;
        var maxBytes = ByteLimit(settings);
        foreach (var capture in captures)
        {
            if (capture.PartName != "files[]" || capture.Length <= 0) return HelpdeskRequestErrors.FileTypeNotAllowed;
            if (capture.Length > maxBytes) return HelpdeskRequestErrors.FileTooLarge;
        }
        return null;
    }

    internal async Task<Error?> PrepareAsync(IReadOnlyList<HelpdeskCapture> captures, HelpdeskSettingsResponse? settings,
        List<VerifiedFile> received, CancellationToken ct)
    {
        if (Check(captures, settings) is { } invalid) return invalid;
        var hashes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var capture in captures)
        {
            ct.ThrowIfCancellationRequested();
            var declared = new DeclaredFile(capture.FileName, capture.MediaType, capture.Length, capture.ExpectedSha256);
            await using var stream = capture.OpenRead();
            var result = await intake.IntakeAsync(HelpdeskCapture.Use, stream, declared, ByteLimit(settings), ct);
            if (result.File is not { } file)
                return result.Rejection == FileIntakeRejection.TooLarge
                    ? HelpdeskRequestErrors.FileTooLarge : HelpdeskRequestErrors.FileTypeNotAllowed;
            received.Add(file);
            if (!hashes.Add(file.Sha256)) return HelpdeskRequestErrors.DuplicateFile;
        }
        return null;
    }

    internal void Link(Guid requestId, IReadOnlyList<VerifiedFile> received, Guid? videoFileId)
    {
        for (var position = 0; position < received.Count; position++)
        {
            var stored = files.Add(received[position]);
            requests.AddCapture(HelpdeskRequestFile.Create(requestId, stored.Id, position));
        }

        if (videoFileId is { } video)
            requests.AddCapture(HelpdeskRequestFile.Create(requestId, video, received.Count));
    }

    internal async Task FinishAsync(IReadOnlyList<VerifiedFile> received, bool committed)
    {
        foreach (var file in received)
        {
            try
            {
                if (committed) await intake.ConfirmAsync(file, CancellationToken.None);
                else await intake.DiscardAsync(file, CancellationToken.None);
            }
            catch (Exception exception)
            {
                // El diario del núcleo vuelve a comprobar el vínculo. No cambia el resultado del pedido.
                LogPendingFile(logger, exception.GetType().Name);
            }
        }
    }

    private static long ByteLimit(HelpdeskSettingsResponse? settings) =>
        (long)(settings?.MaxCaptureMegabytes ?? HelpdeskSettingsLimits.DefaultCaptureMegabytes) * HelpdeskCapture.BytesPerMiB;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Helpdesk file pending in the storage journal ({ExceptionType})")]
    private static partial void LogPendingFile(ILogger logger, string exceptionType);
}
