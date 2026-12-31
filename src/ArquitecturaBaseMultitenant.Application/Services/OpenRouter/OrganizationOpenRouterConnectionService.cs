using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.OpenRouter;

/// <summary>Prueba y rotación de la clave propia de una organización.</summary>
internal sealed class OrganizationOpenRouterConnectionService(IOrganizationOpenRouterConnectionRepository repository,
    IOpenRouterAccountClient client, IOrganizationOpenRouterConnectionProofStore proofs, IPayloadProtector protector,
    OrganizationOpenRouterConnectionGuard guard, IRequestValidator validator, IUnitOfWork work, TimeProvider clock,
    ILogger<OrganizationOpenRouterConnectionService> logger) : IOrganizationOpenRouterConnectionService
{
    public Task<Result<OpenRouterConnectionResponse>> GetAsync(CancellationToken ct) =>
        OperationLog.RunAsync<OpenRouterConnectionResponse>(logger, clock, "GetOrganizationOpenRouterConnection", async () =>
        {
            var access = await guard.AuthorizeAsync(false, ct);
            if (access.IsFailure) return access.Error;
            return await ReadStatusAsync(access.Value, false, ct);
        });

    public Task<Result<OpenRouterConnectionTestResponse>> TestAsync(TestOpenRouterConnectionRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<OpenRouterConnectionTestResponse>(logger, clock, "TestOrganizationOpenRouterConnection", async () =>
        {
            var start = await guard.AuthorizeAsync(true, ct);
            if (start.IsFailure) return start.Error;
            if (await validator.ValidateAsync(request, ct) is { } problem) return problem;
            var actor = start.Value;
            var row = await repository.ReadAsync(ct);
            if (!Matches(row, actor, request.Version)) return RequestErrors.ConcurrencyConflict;
            if (request.ApiKey is null && row.ProtectedKey is null) return RequestErrors.InvalidRequest;
            var key = request.ApiKey ?? OpenCurrent(row);
            if (key is not null && !PlatformOpenRouterConnection.IsUsableKey(key)) return RequestErrors.InvalidRequest;

            var before = await guard.AuthorizeAsync(true, ct, actor);
            if (before.IsFailure) return before.Error;
            var accepted = key is null ? null : await client.CheckAsync(key, ct);
            var at = clock.GetUtcNow().UtcDateTime;
            if (request.ApiKey is not null)
                return await CandidateAsync(actor, row.Version, request.ApiKey, accepted, at, ct);

            var recorded = await work.ExecuteInTransactionAsync<Result>(async token =>
            {
                var current = await repository.LockAsync(token);
                var access = await guard.AuthorizeAsync(true, token, actor);
                if (access.IsFailure) return access.Error;
                if (current != row || current.LastTestedAtUtc > at) return RequestErrors.ConcurrencyConflict;
                repository.Set(current with { LastTestedAtUtc = at, LastTestSucceeded = Valid(accepted, at, proofs.Lifetime) },
                    actor.UserId, null);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);
            if (recorded.IsFailure) return recorded.Error;
            var delivery = await guard.AuthorizeAsync(true, ct, actor);
            if (delivery.IsFailure) return delivery.Error;
            return new OpenRouterConnectionTestResponse(Valid(accepted, at, proofs.Lifetime), at, null);
        });

    public Task<Result<OpenRouterConnectionResponse>> SaveAsync(SaveOpenRouterConnectionRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<OpenRouterConnectionResponse>(logger, clock, "SaveOrganizationOpenRouterConnection", async () =>
        {
            var start = await guard.AuthorizeAsync(true, ct);
            if (start.IsFailure) return start.Error;
            if (await validator.ValidateAsync(request, ct) is { } problem) return problem;
            var actor = start.Value;
            var readerLifetime = proofs.Lifetime;
            var proof = await proofs.ReadAsync(request.TestId!.Value, actor, ct);
            if (proof is null || proof.Actor != actor || proof.Id != request.TestId || proof.Version != request.Version)
                return RequestErrors.ConcurrencyConflict;

            var result = await work.ExecuteInTransactionAsync<Result>(async token =>
            {
                var row = await repository.LockAsync(token);
                var access = await guard.AuthorizeAsync(true, token, actor);
                if (access.IsFailure) return access.Error;
                if (!Matches(row, actor, proof.Version) || row.LastTestedAtUtc > proof.TestedAtUtc
                    || !Valid(proof.Validity, proof.TestedAtUtc, proofs.Lifetime, proof.OriginalLifetime, readerLifetime))
                    return RequestErrors.ConcurrencyConflict;
                return Replace(row, proof, request.Reason!);
            }, CommitPolicy.OnSuccess, ct);
            if (result.IsFailure) return result.Error;
            return await ReadStatusAsync(actor, true, ct);
        });

    private async Task<Result<OpenRouterConnectionTestResponse>> CandidateAsync(OrganizationOpenRouterActor actor,
        uint version, string key, OpenRouterKeyValidity? validity, DateTime at, CancellationToken ct)
    {
        var testedLifetime = proofs.Lifetime;
        var row = await repository.ReadAsync(ct);
        var checkedActor = await guard.AuthorizeAsync(true, ct, actor);
        if (checkedActor.IsFailure) return checkedActor.Error;
        if (!Matches(row, actor, version)) return RequestErrors.ConcurrencyConflict;
        var issuingLifetime = proofs.Lifetime;
        if (validity is null || !Valid(validity, at, issuingLifetime, testedLifetime))
            return new OpenRouterConnectionTestResponse(false, at, null);

        var id = Guid.CreateVersion7();
        var originalLifetime = testedLifetime < issuingLifetime ? testedLifetime : issuingLifetime;
        var prefix = ProofPrefix(actor, id, version, at, validity, originalLifetime);
        var candidate = protector.Protect(prefix + key, actor.OrganizationId);
        var proof = new OrganizationOpenRouterConnectionProof(id, actor, version, candidate, at, validity, originalLifetime);
        if (!await proofs.StoreAsync(proof, ct)) return RequestErrors.ConcurrencyConflict;

        var latest = await repository.ReadAsync(ct);
        var delivery = await guard.AuthorizeAsync(true, ct, actor);
        if (delivery.IsFailure) return delivery.Error;
        if (latest != row || !Valid(validity, at, proofs.Lifetime, originalLifetime)) return RequestErrors.ConcurrencyConflict;
        return new OpenRouterConnectionTestResponse(true, at, id);
    }

    private Result Replace(OrganizationOpenRouterConnection row, OrganizationOpenRouterConnectionProof proof, string reason)
    {
        var prefix = ProofPrefix(proof.Actor, proof.Id, proof.Version, proof.TestedAtUtc, proof.Validity, proof.OriginalLifetime);
        var clear = protector.TryUnprotect(proof.ProtectedKey, row.OrganizationId);
        if (clear is null || !clear.StartsWith(prefix, StringComparison.Ordinal)) return RequestErrors.ConcurrencyConflict;
        var candidate = clear[prefix.Length..];
        if (!PlatformOpenRouterConnection.IsUsableKey(candidate)) return RequestErrors.ConcurrencyConflict;
        if (reason.Contains(candidate, StringComparison.Ordinal)
            || reason.Replace("-", "").Contains(proof.Id.ToString("N"), StringComparison.OrdinalIgnoreCase))
            return RequestErrors.InvalidRequest;

        if (row.ProtectedKey is not null)
        {
            var old = OpenCurrent(row);
            if (string.IsNullOrEmpty(old)) reason = "OpenRouter.Recovery";
            else if (reason.Contains(old, StringComparison.Ordinal)) return RequestErrors.InvalidRequest;
        }

        var next = protector.Protect(CurrentPrefix(row.OrganizationId) + candidate, row.OrganizationId);
        repository.Set(row with
        {
            ProtectedKey = next,
            LastTestedAtUtc = proof.TestedAtUtc,
            LastTestSucceeded = true,
            ChangedAtUtc = clock.GetUtcNow().UtcDateTime,
        }, proof.Actor.UserId, reason);
        return Result.Success();
    }

    private async Task<Result<OpenRouterConnectionResponse>> ReadStatusAsync(OrganizationOpenRouterActor actor,
        bool recent, CancellationToken ct)
    {
        var row = await repository.ReadAsync(ct);
        var allowed = await guard.AuthorizeAsync(recent, ct, actor);
        if (allowed.IsFailure) return allowed.Error;
        if (!Matches(row, actor, row.Version)) return RequestErrors.ConcurrencyConflict;
        return new OpenRouterConnectionResponse(row.Version, row.ProtectedKey is not null,
            row.LastTestedAtUtc, row.LastTestSucceeded, row.ChangedAtUtc);
    }

    private static bool Matches(OrganizationOpenRouterConnection row, OrganizationOpenRouterActor actor, uint? version) =>
        row.OrganizationId == actor.OrganizationId && row.Version == version && (row.Version == 0) == (row.ProtectedKey is null);

    private bool Valid(OpenRouterKeyValidity? validity, DateTime testedAtUtc, TimeSpan currentLifetime,
        TimeSpan? originalLifetime = null, TimeSpan? readerLifetime = null)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        if (testedAtUtc.Kind != DateTimeKind.Utc || testedAtUtc == default || testedAtUtc > now
            || validity?.IsValidAt(now) != true) return false;

        // Una política más larga durante la espera no prorroga la prueba ya emitida o leída.
        var elapsed = now - testedAtUtc;
        bool Within(TimeSpan limit) => elapsed < limit && limit <= DateTime.MaxValue - testedAtUtc;
        return Within(currentLifetime) && (!originalLifetime.HasValue || Within(originalLifetime.Value))
            && (!readerLifetime.HasValue || Within(readerLifetime.Value));
    }

    private string? OpenCurrent(OrganizationOpenRouterConnection row)
    {
        if (row.ProtectedKey is null) return null;
        var clear = protector.TryUnprotect(row.ProtectedKey, row.OrganizationId);
        var prefix = CurrentPrefix(row.OrganizationId);
        return clear?.StartsWith(prefix, StringComparison.Ordinal) == true ? clear[prefix.Length..] : null;
    }

    private static string CurrentPrefix(Guid organization) => $"OpenRouter:Organization:{organization:N}:";

    private static string ProofPrefix(OrganizationOpenRouterActor actor, Guid id, uint version, DateTime testedAtUtc,
        OpenRouterKeyValidity validity, TimeSpan originalLifetime) => FormattableString.Invariant(
            $"OpenRouter:Test:v2:{actor.OrganizationId:N}:{actor.UserId:N}:{actor.PeriodId:N}:{actor.SessionId:N}:{id:N}:{version}:{testedAtUtc.Ticks}:{validity.ExpiresAtUtc?.Ticks}:{originalLifetime.Ticks}:");
}
