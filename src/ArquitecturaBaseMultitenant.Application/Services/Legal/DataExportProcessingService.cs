using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Legal;

/// <summary>Procesa referencias de la cola global. Repetir una entrega no crea otro archivo ni vuelve a avisar.</summary>
internal sealed class DataExportProcessingService(IDataExportPreparationService preparation, IFileIntake intake,
    DataExportWriter writer, IDataExportRepository exports, ILoginMethodRepository methods, StoredFileWriter files,
    IMessageQueue queue, IUnitOfWork unitOfWork, TimeProvider clock, ILogger<DataExportProcessingService> logger)
    : IDataExportProcessingService
{
    public Task<Result> ConsumeAsync(PrepareDataExport message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "PrepareDataExport", async () =>
        {
            var result = await preparation.ClaimAsync(message.ExportId, ct);
            if (result.IsFailure) return result.Error;
            if (result.Value is not { } claim) return Result.Success();

            VerifiedFile file;
            try
            {
                file = await intake.StoreDataExportAsync((json, token) => writer.WriteAsync(claim, json, token), ct);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                // Una baja entre dos fuentes cancela el documento completo, incluso si después se anuló.
                var current = await exports.GetAsync(claim.ExportId, ct);
                if (current is null || current.State == Domain.Legal.DataExportState.Revoked) return Result.Success();
                throw;
            }
            // Si se desconoce el resultado del commit, el diario conserva la copia hasta reconciliarla.
            var published = await preparation.PublishAsync(claim, file, ct);
            if (published.IsSuccess && published.Value) await intake.ConfirmAsync(file, ct);
            else await intake.DiscardAsync(file, ct);
            return published.IsSuccess ? Result.Success() : published.Error;
        });

    public Task GiveUpAsync(PrepareDataExport message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "FailDataExport", async () =>
        {
            var hint = await exports.GetAsync(message.ExportId, ct);
            if (hint is null) return Result.Success();
            return await unitOfWork.ExecuteInTransactionAsync(async innerCt =>
            {
                await methods.LockUserAsync(hint.UserId, innerCt);
                var export = await exports.GetForUpdateAsync(hint.Id, innerCt);
                export?.Fail();
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);
        });

    public Task<Result> ConsumeAsync(ExpireDataExport message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "ExpireDataExport", async () =>
        {
            var hint = await exports.GetAsync(message.ExportId, ct);
            if (hint?.FileId is null) return Result.Success();
            return await unitOfWork.ExecuteInTransactionAsync(async innerCt =>
            {
                await methods.LockUserAsync(hint.UserId, innerCt);
                var export = await exports.GetForUpdateAsync(hint.Id, innerCt);
                var nowUtc = clock.GetUtcNow().UtcDateTime;
                if (export?.DetachExpiredFile(nowUtc) is { } fileId)
                {
                    await files.ReleaseAsync([fileId], innerCt);
                    if (export.State == Domain.Legal.DataExportState.Revoked) exports.Remove(export);
                }
                else if (export?.FileId is not null && export.ExpiresAtUtc is { } due && due > nowUtc)
                    await queue.SendAtAsync(message, due, nowUtc, innerCt);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);
        });

    public Task<Result<Guid?>> ResumeAsync(DateTime startedAtUtc, Guid? after, CancellationToken ct) =>
        OperationLog.RunQuietAsync<Guid?>(logger, clock, "ResumeDataExports", async () =>
        {
            const int pageSize = 100;
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            var pending = await exports.ListPendingAsync(startedAtUtc, after, pageSize, ct);
            if (pending.Count == 0) return Result.Success<Guid?>(null);
            return await unitOfWork.ExecuteInTransactionAsync(async innerCt =>
            {
                foreach (var export in pending)
                {
                    if (export.FileId is null)
                        await queue.SendAsync(new PrepareDataExport(export.Id), innerCt);
                    else
                    {
                        var due = export.State == Domain.Legal.DataExportState.Revoked ? nowUtc : export.ExpiresAtUtc ?? nowUtc;
                        await queue.SendAtAsync(new ExpireDataExport(export.Id), due, nowUtc, innerCt);
                    }
                }
                return Result.Success<Guid?>(pending.Count == pageSize ? pending[^1].Id : null);
            }, CommitPolicy.OnSuccess, ct);
        });
}
