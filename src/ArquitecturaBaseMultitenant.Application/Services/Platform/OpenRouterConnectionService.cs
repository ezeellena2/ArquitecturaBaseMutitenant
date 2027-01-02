using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>La prueba de una candidata no cambia la conexión. Solo el guardado auditado bajo bloqueo la sustituye.</summary>
internal sealed class OpenRouterConnectionService(IOpenRouterConnectionRepository repository, IOpenRouterAccountClient client,
    IOpenRouterConnectionProofStore proofs, IPayloadProtector protector, OpenRouterConnectionGuard guard,
    PlatformSettingsAuditWriter audit, IRequestValidator validator, IUnitOfWork work, TimeProvider clock,
    ILogger<OpenRouterConnectionService> logger) : IOpenRouterConnectionService
{
    public Task<Result<OpenRouterConnectionResponse>> GetAsync(CancellationToken ct) =>
        OperationLog.RunAsync<OpenRouterConnectionResponse>(logger, clock, "GetOpenRouterConnection", async () =>
        {
            var access = await guard.AuthorizeAsync(false, ct);
            if (access.IsFailure) return access.Error;
            return await StatusAsync(access.Value, ct);
        });

    public Task<Result<OpenRouterConnectionTestResponse>> TestAsync(TestOpenRouterConnectionRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<OpenRouterConnectionTestResponse>(logger, clock, "TestOpenRouterConnection", async () =>
        {
            var access = await guard.AuthorizeAsync(true, ct);
            if (access.IsFailure) return access.Error;
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;

            var (version, connection) = await repository.ReadAsync(ct);
            if (version != request.Version) return RequestErrors.ConcurrencyConflict;
            var candidate = request.ApiKey;
            if (candidate is null && connection is null) return RequestErrors.InvalidRequest;
            var key = candidate ?? protector.TryUnprotect(connection!.ProtectedKey, PlatformOpenRouterConnection.ProtectionScope);
            if (key is not null && !PlatformOpenRouterConnection.IsUsableKey(key)) return RequestErrors.InvalidRequest;

            var actor = access.Value;
            var allowed = await guard.AuthorizeAsync(true, ct, actor);
            if (allowed.IsFailure) return allowed.Error;
            var validity = key is null ? null : await client.CheckAsync(key, ct);
            var tested = clock.GetUtcNow().UtcDateTime;
            var success = validity?.IsValidAt(tested) == true;
            Guid? testId = null;
            if (candidate is null)
            {
                var recorded = await work.ExecuteInTransactionAsync<Result>(
                    token => RecordCurrentTestAsync(actor, version, tested, success, token), CommitPolicy.OnSuccess, ct);
                if (recorded.IsFailure) return recorded.Error;
            }
            else
            {
                var issued = await IssueProofAsync(actor, version, candidate, tested, success ? validity : null, ct);
                if (issued.IsFailure) return issued.Error;
                testId = issued.Value;
            }

            var delivery = await guard.AuthorizeAsync(true, ct, actor);
            if (delivery.IsFailure) return delivery.Error;
            if (candidate is not null && (testId is null || validity?.IsValidAt(clock.GetUtcNow().UtcDateTime) != true))
                return new OpenRouterConnectionTestResponse(false, tested, null) { Version = version };
            if (candidate is not null) return new OpenRouterConnectionTestResponse(success, tested, testId) { Version = version };
            // La versión nueva solo vale si sigue siendo la de esta prueba y no la de otro operador.
            var (latest, saved) = await repository.ReadAsync(ct);
            if (saved is null || StoredInstant.Truncate(saved.LastTestedAtUtc) != StoredInstant.Truncate(tested))
                return RequestErrors.ConcurrencyConflict;
            return new OpenRouterConnectionTestResponse(success, tested, null) { Version = latest };
        });

    public Task<Result<OpenRouterConnectionResponse>> SaveAsync(SaveOpenRouterConnectionRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<OpenRouterConnectionResponse>(logger, clock, "SaveOpenRouterConnection", async () =>
        {
            var access = await guard.AuthorizeAsync(true, ct);
            if (access.IsFailure) return access.Error;
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            var actor = access.Value;
            var proof = await proofs.ReadAsync(request.TestId!.Value, actor.OperatorId, actor.SessionId, ct);
            if (proof is null || proof.Id != request.TestId || proof.OperatorId != actor.OperatorId
                || proof.SessionId != actor.SessionId || proof.Version != request.Version)
                return RequestErrors.ConcurrencyConflict;

            var saved = await work.ExecuteInTransactionAsync<Result>(async token =>
            {
                // El primer commit avanza la versión. Dos réplicas con el mismo comprobante no pueden aplicarlo dos veces.
                var (version, previous) = await repository.LockAsync(token);
                var check = await guard.AuthorizeAsync(true, token, actor);
                if (check.IsFailure) return check.Error;
                var now = clock.GetUtcNow().UtcDateTime;
                if (version != proof.Version || proof.TestedAtUtc.Kind != DateTimeKind.Utc || proof.TestedAtUtc > now
                    || proof.Validity?.IsValidAt(now) != true
                    || now - proof.TestedAtUtc >= PlatformSession.RecentProofWindow || previous?.LastTestedAtUtc > proof.TestedAtUtc
                    || protector.TryUnprotect(proof.ProtectedKey, PlatformOpenRouterConnection.ProtectionScope) is not { } key
                    || !PlatformOpenRouterConnection.IsUsableKey(key))
                    return RequestErrors.ConcurrencyConflict;

                var reason = AuditReason(request.Reason!, key, proof.Id, previous);
                if (reason.IsFailure) return reason.Error;

                var changes = new SecurityEventChanges();
                changes.AddUtc("openRouterChangedAtUtc", previous?.ChangedAtUtc, now);
                changes.AddBoolean("openRouterConfigured", previous is not null, true);
                repository.Set(new(proof.ProtectedKey, actor.OperatorId, now, proof.TestedAtUtc, true));
                audit.Record(reason.Value, changes);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);
            if (saved.IsFailure) return saved.Error;
            return await StatusAsync(actor, ct);
        });

    private async Task<Result> RecordCurrentTestAsync(OpenRouterConnectionGuard.Actor actor, uint version,
        DateTime testedAtUtc, bool success, CancellationToken ct)
    {
        var locked = await repository.LockAsync(ct);
        var check = await guard.AuthorizeAsync(true, ct, actor);
        if (check.IsFailure) return check.Error;
        if (locked.Version != version || locked.Connection is not { } row || row.LastTestedAtUtc > testedAtUtc)
            return RequestErrors.ConcurrencyConflict;

        var changes = new SecurityEventChanges();
        changes.AddUtc("openRouterTestedAtUtc", row.LastTestedAtUtc, testedAtUtc);
        changes.AddBoolean("openRouterTestSucceeded", row.LastTestSucceeded, success);
        repository.Set(row with { LastTestedAtUtc = testedAtUtc, LastTestSucceeded = success });
        audit.Record("OpenRouter.Test", changes);
        return Result.Success();
    }

    private async Task<Result<Guid?>> IssueProofAsync(OpenRouterConnectionGuard.Actor actor, uint version,
        string candidate, DateTime testedAtUtc, OpenRouterKeyValidity? validity, CancellationToken ct)
    {
        var check = await guard.AuthorizeAsync(true, ct, actor);
        if (check.IsFailure) return check.Error;
        if ((await repository.ReadAsync(ct)).Version != version) return RequestErrors.ConcurrencyConflict;
        if (validity is null || !validity.IsValidAt(clock.GetUtcNow().UtcDateTime)) return Result.Success<Guid?>(null);

        var proof = new PendingOpenRouterConnection(Guid.CreateVersion7(), actor.OperatorId, actor.SessionId,
            version, protector.Protect(candidate, PlatformOpenRouterConnection.ProtectionScope), testedAtUtc, validity);
        if (!await proofs.StoreAsync(proof, ct)) return RequestErrors.ConcurrencyConflict;
        return Result.Success<Guid?>(proof.Id);
    }

    private Result<string> AuditReason(string reason, string key, Guid proofId, PlatformOpenRouterConnection? previous)
    {
        if (reason.Contains(key, StringComparison.Ordinal)
            || reason.Replace("-", "").Contains(proofId.ToString("N"), StringComparison.OrdinalIgnoreCase))
            return RequestErrors.InvalidRequest;
        if (previous is null) return reason;

        var oldKey = protector.TryUnprotect(previous.ProtectedKey, PlatformOpenRouterConnection.ProtectionScope);
        // Si no podemos descartar que el motivo contenga la clave anterior, solo registrar la recuperación.
        if (string.IsNullOrEmpty(oldKey)) return "OpenRouter.Recovery";
        if (reason.Contains(oldKey, StringComparison.Ordinal)) return RequestErrors.InvalidRequest;
        return reason;
    }

    private async Task<Result<OpenRouterConnectionResponse>> StatusAsync(OpenRouterConnectionGuard.Actor actor, CancellationToken ct)
    {
        var (version, row) = await repository.ReadAsync(ct);
        var delivery = await guard.AuthorizeAsync(false, ct, actor);
        if (delivery.IsFailure) return delivery.Error;
        return new OpenRouterConnectionResponse(version, row is not null, row?.LastTestedAtUtc, row?.LastTestSucceeded, row?.ChangedAtUtc);
    }
}
