using System.Net.Http.Headers;
using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Inbound;

/// <summary>Recibe los archivos fuera de la unidad de trabajo. El sink toma su custodia al recibir la captura verificada.</summary>
internal sealed partial class WhatsAppFlowFileCapture(
    IWhatsAppMediaClient media,
    IFileIntake intake,
    WhatsAppChannelCredentials credentials,
    IStructuredRecordSink sink,
    TimeProvider clock,
    ILogger<WhatsAppFlowFileCapture> logger)
{
    private static readonly TimeSpan DownloadBudget = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan ClosingMargin = TimeSpan.FromSeconds(5);

    public async Task<Result<StructuredRecordReceipt>> CaptureAsync(
        WhatsAppPendingFlowCapture pending, WhatsAppPendingFlowFiles work, CancellationToken ct)
    {
        var remaining = work.LeaseUntilUtc - clock.GetUtcNow().UtcDateTime - ClosingMargin;
        var current = work.Items[0];
        if (remaining <= TimeSpan.Zero) return DownloadFailed(current);
        using var deadline = new CancellationTokenSource(remaining < DownloadBudget ? remaining : DownloadBudget, clock);
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline.Token);

        var staged = new List<StructuredCapturedFile>(work.Items.Count);
        var handedOver = false;
        try
        {
            if (work.IsResume)
            {
                var fingerprints = work.Items.Select(value => new StructuredRecordFileFingerprint(
                    value.FieldId, value.Position, value.Sha256, value.FileName)).ToArray();
                var replay = await sink.TryReplayAsync(pending.Capture, fingerprints, budget.Token);
                if (replay.IsFailure) return replay.Error;
                if (replay.Value is { } receipt) return receipt;
            }

            var channel = await credentials.FindRowAsync(work.ChannelId, work.PhoneNumberId, budget.Token);
            if (channel is null || channel.OrganizationId != pending.OrganizationId || channel.PhoneNumberId != work.PhoneNumberId
                || credentials.Unprotect(channel)?.Token is not { Length: > 0 } token)
                return DownloadFailed(current);

            var bytesRemaining = StructuredAnswerRules.MaxFileBytesPerResponse;
            foreach (var file in work.Items)
            {
                current = file;
                var limit = Math.Min(work.MaxFileBytes, bytesRemaining);
                if (limit <= 0) return Rejected(file);
                var downloaded = await media.DownloadAsync(file.MediaId, work.PhoneNumberId, token,
                    (body, downloadCt) => StageAsync(body, file, limit, staged, downloadCt), budget.Token);
                if (downloaded.Outcome != WhatsAppMediaOutcome.Success) return DownloadFailed(file);
                if (downloaded.Value is not true) return Rejected(file);
                bytesRemaining -= staged[^1].File.ByteLength;
            }

            budget.Token.ThrowIfCancellationRequested();
            handedOver = true;
            return await sink.CaptureAsync(pending.Capture with { Files = staged }, budget.Token);
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !ct.IsCancellationRequested && !handedOver)
        {
            return DownloadFailed(current);
        }
        catch (CryptographicException) when (!handedOver)
        {
            return DownloadFailed(current);
        }
        finally
        {
            if (!handedOver) await DiscardAsync(staged, pending.SessionId);
        }
    }

    private async Task<bool> StageAsync(WhatsAppMediaDownload body, WhatsAppFlowFileReference file, long limit,
        List<StructuredCapturedFile> staged, CancellationToken ct)
    {
        if (body.Id != file.MediaId || body.ByteLength <= 0 || body.ByteLength > limit
            || !MediaTypeHeaderValue.TryParse(body.MediaType, out var type)
            || !string.Equals(type.MediaType, file.MediaType, StringComparison.OrdinalIgnoreCase)
            || FileSha256.Decode(body.Sha256) is not { } actualHash
            || FileSha256.Decode(file.Sha256) is not { } expectedHash
            || !CryptographicOperations.FixedTimeEquals(actualHash, expectedHash))
            return false;

        var declared = new DeclaredFile(file.FileName, file.MediaType, body.ByteLength, file.Sha256);
        var outcome = await intake.IntakeAsync(StructuredAnswerRules.RecordFileUse, body.Content, declared, limit, ct);
        if (outcome.File is not { } stored) return false;
        staged.Add(new StructuredCapturedFile(file.FieldId, file.Position, stored));
        return true;
    }

    private async Task DiscardAsync(List<StructuredCapturedFile> staged, Guid sessionId)
    {
        foreach (var file in staged)
        {
            try { await intake.DiscardAsync(file.File, CancellationToken.None); }
            catch (IOException) { LogDiscardDeferred(logger, sessionId); }
            catch (UnauthorizedAccessException) { LogDiscardDeferred(logger, sessionId); }
        }
    }

    private static Error DownloadFailed(WhatsAppFlowFileReference file) => Error.ServiceUnavailable(
        StructuredAnswerRules.FileDownloadFailedCode, "The file could not be downloaded.", Field(file));

    private static Error Rejected(WhatsAppFlowFileReference file) => Error.Validation(
        StructuredAnswerRules.FileRejectedCode, "The file does not match the response.", Field(file));

    private static Dictionary<string, object?> Field(WhatsAppFlowFileReference file) => new()
    {
        ["fieldId"] = file.FieldId,
        ["fieldLabel"] = file.FieldLabel,
    };

    [LoggerMessage(Level = LogLevel.Warning, Message = "File cleanup for WhatsApp Flow session {SessionId} was deferred to the journal.")]
    private static partial void LogDiscardDeferred(ILogger logger, Guid sessionId);
}
