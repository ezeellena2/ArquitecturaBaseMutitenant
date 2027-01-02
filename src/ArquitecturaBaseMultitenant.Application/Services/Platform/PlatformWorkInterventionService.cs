using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>
/// Toma, cierra o concilia un caso, y vuelve a pedir el borrado de un lote. Cada acción relee el caso con el bloqueo tomado, compara la versión
/// que vio el operador y guarda su evento en la misma transacción.
/// </summary>
internal sealed class PlatformWorkInterventionService(WorkCaseResolver cases, WorkCaseScopeVerifier seals,
    IWorkCaseFollowUpRepository followUps, WorkCaseFollowUpBuilder builder, IFileBatchRepository files, PlatformWorkAuditWriter audit,
    IMessageQueue queue, IRequestValidator validator, IUnitOfWork unitOfWork, TimeProvider clock,
    ILogger<PlatformWorkInterventionService> logger) : IPlatformWorkInterventionService
{
    private const string FilesFunction = WorkCaseFollowUpBuilder.FilesFunction;
    private const int RetentionDays = 90;
    private const int PurgeBatch = 500;
    private static readonly TimeSpan PreviewLifetime = TimeSpan.FromMinutes(5);

    public Task<Result<WorkCaseFollowUpResponse>> TakeAsync(string? scope, string caseRef, FollowWorkCaseRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<WorkCaseFollowUpResponse>(logger, clock, "TakeStuckWorkCase", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            return await ChangeAsync(scope, caseRef, request.Version!.Value, holderOnly: false, (followUp, row, nowUtc) =>
            {
                var taken = audit.RecordCase(SecurityEventType.WorkCaseTaken, followUp.OrganizationId, row.FunctionKey, row.Id, request.Reason!);
                followUp.Take(taken.Id, nowUtc);
                return Result.Success();
            }, ct);
        });

    public Task<Result<WorkCaseFollowUpResponse>> ReleaseAsync(string? scope, string caseRef, FollowWorkCaseRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<WorkCaseFollowUpResponse>(logger, clock, "ReleaseStuckWorkCase", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            return await ChangeAsync(scope, caseRef, request.Version!.Value, holderOnly: true, (followUp, row, nowUtc) =>
            {
                audit.RecordCase(SecurityEventType.WorkCaseReleased, followUp.OrganizationId, row.FunctionKey, row.Id, request.Reason!);
                followUp.Release(nowUtc);
                return Result.Success();
            }, ct);
        });

    public Task<Result<WorkCaseFollowUpResponse>> ReconcileAsync(string? scope, string caseRef, ReconcileWorkCaseRequest request,
        CancellationToken ct) =>
        OperationLog.RunAsync<WorkCaseFollowUpResponse>(logger, clock, "ReconcileStuckWorkCase", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            return await ChangeAsync(scope, caseRef, request.Version!.Value, holderOnly: true, (followUp, row, nowUtc) =>
            {
                // Solo anota la prueba. No reenvía ni toca la entrega: el resultado dudoso sigue escrito donde estaba.
                if (row.State != WorkState.Review) return Result.Failure(WorkCaseErrors.NotApplicable);
                var resolved = audit.RecordCase(SecurityEventType.WorkCaseReconciled, followUp.OrganizationId, row.FunctionKey, row.Id,
                    request.Reason!, request.Outcome);
                followUp.Resolve(request.Outcome!.Value, resolved.Id, nowUtc);
                return Result.Success();
            }, ct);
        });

    public Task<Result<WorkCaseRecoveryPreviewResponse>> PreviewRecoveryAsync(string? scope, string caseRef, CancellationToken ct) =>
        OperationLog.RunAsync<WorkCaseRecoveryPreviewResponse>(logger, clock, "PreviewFileRecovery", async () =>
        {
            var entered = await cases.EnterAsync(scope, PlatformPermissions.Jobs.Recover, ct);
            if (entered.IsFailure) return entered.Error;
            using var lease = entered.Value;
            var found = await cases.FindAsync(lease.Scope, caseRef, 0, 1, ct);
            if (found.IsFailure) return found.Error;
            var row = found.Value.Evidence.Case;
            if (row.FunctionKey != FilesFunction || lease.Scope.TenantId is not { } tenantId) return WorkCaseErrors.NotApplicable;
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            var batch = await files.ReadAsync(tenantId, row.Id, StuckWorkPolicy.Window(nowUtc), ct);
            var expiresAtUtc = nowUtc + PreviewLifetime;
            return new WorkCaseRecoveryPreviewResponse(batch.Recoverable.Count, batch.InUse, batch.Busy, batch.Recoverable.Count == 0
                ? null : seals.Seal(lease.Scope, new WorkCasePreview(row.Id, Fingerprint(batch.Recoverable), expiresAtUtc)), expiresAtUtc);
        });

    public Task<Result<WorkCaseRecoveryResponse>> RecoverAsync(string? scope, string caseRef, RecoverWorkCaseRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<WorkCaseRecoveryResponse>(logger, clock, "RecoverFileDeletion", async () =>
        {
            ArgumentNullException.ThrowIfNull(request);
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            var entered = await cases.EnterAsync(scope, PlatformPermissions.Jobs.Recover, ct);
            if (entered.IsFailure) return entered.Error;
            using var lease = entered.Value;
            if (lease.Scope.TenantId is not { } tenantId || seals.Open<WorkCaseKey>(lease.Scope, caseRef) is not { CaseFunction: FilesFunction } key)
                return WorkCaseErrors.NotFound;
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            if (seals.Open<WorkCasePreview>(lease.Scope, request.Preview) is not { } preview || preview.PreviewCaseId != key.CaseId
                || preview.ExpiresAtUtc <= nowUtc) return WorkCaseErrors.Changed;

            return await unitOfWork.ExecuteInTransactionAsync<Result<WorkCaseRecoveryResponse>>(async token =>
            {
                // El segundo operador espera acá y encuentra el pedido nuevo: los archivos ya no están disponibles y su vista no coincide.
                await followUps.LockAsync(key.CaseId, token);
                var batch = await files.ReadAsync(tenantId, key.CaseId, StuckWorkPolicy.Window(nowUtc), token);
                if (Fingerprint(batch.Recoverable) != preview.Files) return WorkCaseErrors.Changed;
                var claimed = await files.ClaimAsync(tenantId, batch.Recoverable, nowUtc, token);
                if (claimed.Count != batch.Recoverable.Count) return WorkCaseErrors.Changed;
                audit.RecordCase(SecurityEventType.WorkCaseRecovered, tenantId, FilesFunction, key.CaseId, request.Reason!, requested: claimed.Count);
                await queue.SendAsync(new DeleteStoredFiles(tenantId, claimed), token);
                return new WorkCaseRecoveryResponse(claimed.Count);
            }, CommitPolicy.OnSuccess, ct);
        });

    private async Task<Result<WorkCaseFollowUpResponse>> ChangeAsync(string? scope, string caseRef, int version, bool holderOnly,
        Func<WorkCaseFollowUp, WorkCaseRow, DateTime, Result> change, CancellationToken ct)
    {
        var entered = await cases.EnterAsync(scope, PlatformPermissions.Jobs.Review, ct);
        if (entered.IsFailure) return entered.Error;
        using var lease = entered.Value;
        var tenantId = lease.Scope.TenantId;
        var located = await cases.LocateAsync(lease.Scope, caseRef, ct);
        if (located.IsFailure) return located.Error;
        var (function, caseId) = located.Value;
        return await unitOfWork.ExecuteInTransactionAsync<Result<WorkCaseFollowUpResponse>>(async token =>
        {
            await followUps.LockAsync(caseId, token);
            if (await cases.ReadAsync(lease.Scope, function.Key, caseId, 0, 1, token) is not { Case: var row }) return WorkCaseErrors.NotFound;
            var current = await followUps.FindAsync(tenantId, row.FunctionKey, row.Id, token);
            if ((current?.Revision ?? 0) != version) return WorkCaseErrors.Changed;
            if (holderOnly && !await builder.IsMineAsync(current, token)) return WorkCaseErrors.NotTaken;

            var nowUtc = clock.GetUtcNow().UtcDateTime;
            var followUp = current ?? WorkCaseFollowUp.For(tenantId, row.FunctionKey, row.Id);
            var changed = change(followUp, row, nowUtc);
            if (changed.IsFailure) return changed.Error;
            if (current is null) followUps.Add(followUp);
            await followUps.DeleteExpiredAsync(nowUtc.AddDays(-RetentionDays), PurgeBatch, token);
            // Quien actúa es siempre el que lo tiene, o nadie si lo soltó: su evento todavía no está en la base para leerlo.
            return new WorkCaseFollowUpResponse(followUp.Revision, followUp.TakenEventId is not null, followUp.TakenEventId is not null,
                followUp.TakenAtUtc, followUp.Outcome, followUp.ResolvedAtUtc);
        }, CommitPolicy.OnSuccess, ct);
    }

    private static string Fingerprint(IReadOnlyList<Guid> ids) =>
        Convert.ToHexString(SHA256.HashData([.. ids.Order().SelectMany(id => id.ToByteArray())]));
}
