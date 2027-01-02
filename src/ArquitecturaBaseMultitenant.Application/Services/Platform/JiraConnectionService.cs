using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Prueba sin escrituras externas. La rotación no afecta a los consumidores hasta el commit auditado.</summary>
internal sealed class JiraConnectionService(IJiraConnectionRepository repository, IJiraConnectionProofStore proofs,
    IJiraAccountClient jira, IPayloadProtector protector, JiraConnectionGuard guard, IRequestValidator validator,
    IUserDisplayNameReader names, PlatformSettingsAuditWriter audit, IUnitOfWork unitOfWork, TimeProvider clock,
    IEnumerable<IJiraStartupKeyGuard> startupGuards, ILogger<JiraConnectionService> logger) : IJiraConnectionService
{
    public Task<Result<JiraConnectionResponse>> GetAsync(CancellationToken ct) =>
        OperationLog.RunAsync<JiraConnectionResponse>(logger, clock, "JiraConnectionGet", async () =>
        {
            var actor = await guard.CheckAsync(false, ct);
            if (actor.IsFailure) return actor.Error;
            return await ResponseAsync(await repository.FindAsync(ct), actor.Value, ct);
        });

    public Task<Result<JiraConnectionTestResponse>> TestAsync(TestJiraConnectionRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<JiraConnectionTestResponse>(logger, clock, "JiraConnectionTest", async () =>
        {
            var actor = await guard.CheckAsync(true, ct);
            if (actor.IsFailure) return actor.Error;
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            var current = await repository.FindAsync(ct);
            var version = current?.Version ?? 0;
            if (request.Version != version) return RequestErrors.ConcurrencyConflict;
            var target = ResolveAccount(request, current);
            if (target.IsFailure) return target.Error;
            var (site, email) = target.Value;
            var testingCurrent = current is not null && request.ApiKey is null;
            var key = testingCurrent ? protector.TryUnprotect(current!.ProtectedKey, current.Id) : request.ApiKey;
            if (!testingCurrent && CheckNewKey(key, email) is { } unusable) return unusable;
            var check = key is null ? JiraAccountCheck.Rejected : await jira.CheckAsync(new(site, email, key, current?.AccountId), ct);
            var success = check.AccountId is { } account && (current is null || current.AccountId == account);
            var now = clock.GetUtcNow().UtcDateTime;
            var again = await guard.RecheckAsync(actor.Value, ct);
            if (again.IsFailure) return again.Error;
            Guid? id = null;
            if (testingCurrent)
            {
                var checkedRow = await RecordCheckAsync(actor.Value, version, success, now, ct);
                if (checkedRow.IsFailure) return checkedRow.Error;
                version = checkedRow.Value.Version;
            }
            else if (success)
            {
                id = Guid.CreateVersion7();
                var candidate = new PendingJiraConnection(id.Value, actor.Value.UserId, actor.Value.SessionId, version,
                    site, email, check.AccountId!, protector.Protect(key!, PlatformJiraConnection.SingletonId), now);
                if (!await proofs.StoreAsync(candidate, ct)) return RequestErrors.ConcurrencyConflict;
            }
            if (testingCurrent || id is not null)
            {
                var delivery = await guard.RecheckAsync(actor.Value, ct);
                if (delivery.IsFailure) return delivery.Error;
            }
            return new JiraConnectionTestResponse(success, site, email, now, id, version, check.Permissions);
        });

    private static Error? CheckNewKey(string? key, Email email)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Any(char.IsWhiteSpace)) return RequestErrors.InvalidRequest;
        return PlatformJiraConnection.NeedsServiceAccount(key, email)
            ? FieldErrors.On(SettingsErrors.JiraServiceAccountEmailRequired, nameof(TestJiraConnectionRequest.Email)) : null;
    }

    private Task<Result<PlatformJiraConnection>> RecordCheckAsync(JiraConnectionGuard.Operator actor, uint version, bool success, DateTime now, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync<Result<PlatformJiraConnection>>(async token =>
        {
            var row = await repository.GetForUpdateAsync(version, token);
            var locked = await guard.RecheckAsync(actor, token);
            if (locked.IsFailure) return locked.Error;
            if (row is null) return RequestErrors.ConcurrencyConflict;
            var changes = new SecurityEventChanges();
            changes.AddBoolean("jiraTestSucceeded", row.LastTestSucceeded, success);
            changes.AddUtc("jiraTestedAtUtc", row.LastTestedAtUtc, now);
            row.RecordCheck(success, now);
            audit.Record("Jira.Test", changes);
            return row;
        }, CommitPolicy.OnSuccess, ct);

    private static Result<(string Site, Email Email)> ResolveAccount(TestJiraConnectionRequest request, PlatformJiraConnection? current)
    {
        if (current is not null && (request.Site is not null || request.Email is not null)) return RequestErrors.InvalidRequest;
        var site = PlatformJiraConnection.NormalizeSite(current?.Site ?? request.Site);
        var address = EmailInput.Parse(current?.AccountEmail.Value ?? request.Email, nameof(request.Email));
        if (address.IsFailure) return address.Error;
        if (site is null) return RequestErrors.InvalidRequest;
        return (site, address.Value);
    }

    public Task<Result<JiraConnectionResponse>> SaveAsync(SaveJiraConnectionRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<JiraConnectionResponse>(logger, clock, "JiraConnectionSave", async () =>
        {
            var actor = await guard.CheckAsync(true, ct);
            if (actor.IsFailure) return actor.Error;
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            var proof = await proofs.ReadAsync(request.TestId!.Value, actor.Value.UserId, actor.Value.SessionId, ct);
            if (proof is null || proof.Version != request.Version) return RequestErrors.ConcurrencyConflict;
            var saved = await unitOfWork.ExecuteInTransactionAsync<Result<PlatformJiraConnection>>(async token =>
            {
                var existing = await repository.GetForUpdateAsync(proof.Version, token);
                var current = await guard.CheckAsync(true, token);
                if (current.IsFailure) return current.Error;
                if (current.Value != actor.Value) return RequestErrors.ConcurrencyConflict;
                var candidate = protector.TryUnprotect(proof.ProtectedKey, PlatformJiraConnection.SingletonId);
                if (string.IsNullOrWhiteSpace(candidate)) return RequestErrors.ConcurrencyConflict;
                var reason = request.Reason!;
                if (reason.Contains(candidate, StringComparison.Ordinal)
                    || startupGuards.Any(source => source.ContainsKey(reason))
                    || reason.Replace("-", "").Contains(proof.Id.ToString("N"), StringComparison.OrdinalIgnoreCase))
                    return RequestErrors.InvalidRequest;
                if (existing is not null)
                {
                    var prior = protector.TryUnprotect(existing.ProtectedKey, existing.Id);
                    // Si se perdió el anillo, el motivo podría incluir una clave que ya no podemos reconocer.
                    if (string.IsNullOrWhiteSpace(prior)) reason = "Jira.Recovery";
                    else if (reason.Contains(prior, StringComparison.Ordinal)) return RequestErrors.InvalidRequest;
                }
                var row = existing ?? PlatformJiraConnection.Create();
                var now = clock.GetUtcNow().UtcDateTime;
                var changes = new SecurityEventChanges();
                changes.AddUtc("jiraChangedAtUtc", existing?.ChangedAtUtc, now);
                changes.AddBoolean("jiraConfigured", existing is not null, true);
                var update = row.Activate(proof.Site, proof.Email, proof.AccountId, proof.ProtectedKey, proof.OperatorId, proof.TestedAtUtc, now);
                if (update.IsFailure) return update.Error;
                if (existing is null) repository.Add(row);
                audit.Record(reason, changes);
                return row;
            }, CommitPolicy.OnSuccess, ct);
            if (saved.IsFailure) return saved.Error;
            return await ResponseAsync(saved.Value, actor.Value, ct);
        });

    private async Task<Result<JiraConnectionResponse>> ResponseAsync(PlatformJiraConnection? row, JiraConnectionGuard.Operator actor, CancellationToken ct)
    {
        var label = row is null ? null : (await names.FindAsync([row.ChangedBy], ct)).GetValueOrDefault(row.ChangedBy);
        var current = await guard.CheckAsync(false, ct);
        if (current.IsFailure) return current.Error;
        if (current.Value != actor) return RequestErrors.ConcurrencyConflict;
        return new JiraConnectionResponse(row?.Version ?? 0, row is not null, row?.Site, row?.AccountEmail, row?.LastTestedAtUtc,
            row?.LastTestSucceeded, row?.ChangedAtUtc, label);
    }
}
