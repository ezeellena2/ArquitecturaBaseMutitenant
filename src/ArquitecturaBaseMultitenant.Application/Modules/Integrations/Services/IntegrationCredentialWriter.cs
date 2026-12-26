using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;

/// <summary>Prepara el acceso privado y su verificador global en el mismo guardado.</summary>
internal sealed class IntegrationCredentialWriter(IIntegrationCredentialRepository credentials,
    IIntegrationCredentialSecretRepository secrets, IIntegrationCredentialReader reader,
    IntegrationCredentialGuard roles, IntegrationCredentialIssuer issuer, IDurableIdempotencyWriter idempotency,
    IntegrationCredentialAuditWriter audit, IntegrationCredentialExpiryIssuer expiries, ICurrentUser currentUser, TimeProvider clock)
{
    internal async Task<Result<SavedIntegrationCredential>> CreateAsync(Guid tenantId, string? reason,
        CreateIntegrationCredentialRequest request, CancellationToken ct)
    {
        await credentials.LockAsync(ct);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (await reader.ExistsActiveNameAsync(IdentifierNormalizer.NormalizeKey(request.Name!), null, nowUtc, ct))
            return IntegrationCredentialErrors.NameTaken;
        var issued = issuer.New();
        var creatorId = currentUser.UserId ?? throw new InvalidOperationException("The credential creator is missing.");
        var kind = currentUser.Access == Access.Platform ? IntegrationCredentialCreatorKind.PlatformOperator
            : IntegrationCredentialCreatorKind.User;
        var expiryUtc = nowUtc.AddDays(request.ExpiresInDays!.Value);
        var credential = IntegrationCredential.Create(request.Name!, request.Description, issued.Prefix, issued.Last4,
            expiryUtc, creatorId, kind);
        var assignments = await roles.CheckAssignmentsAsync(credential.Id, [], request.Roles!, ct);
        if (assignments.IsFailure) return assignments.Error;
        credentials.Add(credential);
        credentials.AddAssignments(assignments.Value.Additions);
        secrets.Add(IntegrationCredentialSecret.Create(tenantId, credential.Id, issued.Prefix, issued.Hash, expiryUtc));
        await expiries.ScheduleAsync(expiryUtc, ct);
        BindSecret(tenantId, credential.Id);
        audit.Record(SecurityEventType.IntegrationCredentialCreatedByOperator, reason, nowUtc);
        return new SavedIntegrationCredential(credential, assignments.Value.Roles, null, issued.Value);
    }

    internal async Task<Result<SavedIntegrationCredential>> UpdateAsync(UpdateIntegrationCredentialRequest request,
        CancellationToken ct)
    {
        await credentials.LockAsync(ct);
        var credential = await credentials.GetByIdAsync(request.Id, request.Version!.Value, ct);
        if (credential is null) return IntegrationCredentialErrors.NotFound;
        var edited = credential.Edit(request.Name!, request.Description);
        if (edited.IsFailure) return edited.Error;
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (credential.GetStatus(nowUtc) == IntegrationCredentialStatus.Active
            && await reader.ExistsActiveNameAsync(credential.NormalizedName, credential.Id, nowUtc, ct))
            return IntegrationCredentialErrors.NameTaken;
        var saved = await credentials.ListAssignmentsAsync(credential.Id, ct);
        var assignments = await roles.CheckAssignmentsAsync(credential.Id, saved, request.Roles!, ct);
        if (assignments.IsFailure) return assignments.Error;
        credentials.RemoveAssignments(assignments.Value.Removals);
        credentials.AddAssignments(assignments.Value.Additions);
        credentials.MarkUpdated(credential);
        var secret = await secrets.GetForCredentialAsync(credential.Id, ct);
        return new SavedIntegrationCredential(credential, assignments.Value.Roles, secret.LastUsedAtUtc);
    }

    internal async Task<Result<SavedIntegrationCredential>> RotateAsync(Guid tenantId, string? reason,
        RotateIntegrationCredentialRequest request, CancellationToken ct)
    {
        await credentials.LockAsync(ct);
        var credential = await credentials.GetByIdAsync(request.Id, request.Version!.Value, ct);
        if (credential is null) return IntegrationCredentialErrors.NotFound;
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var issued = issuer.New();
        var expiryUtc = nowUtc.AddDays(request.ExpiresInDays!.Value);
        var rotated = credential.Rotate(issued.Prefix, issued.Last4, expiryUtc);
        if (rotated.IsFailure) return rotated.Error;
        var allowed = await CheckSecretControlAsync(credential.Id, ct);
        if (allowed.IsFailure) return allowed.Error;
        if (await reader.ExistsActiveNameAsync(credential.NormalizedName, credential.Id, nowUtc, ct))
            return IntegrationCredentialErrors.NameTaken;
        var secret = await secrets.GetForCredentialAsync(credential.Id, ct);
        secret.Rotate(issued.Prefix, issued.Hash, expiryUtc);
        await expiries.ScheduleAsync(expiryUtc, ct);
        credentials.MarkUpdated(credential);
        BindSecret(tenantId, credential.Id);
        audit.Record(SecurityEventType.IntegrationCredentialRotatedByOperator, reason, nowUtc);
        var currentRoles = await reader.ListRolesForCredentialAsync(credential.Id, ct);
        return new SavedIntegrationCredential(credential, currentRoles, secret.LastUsedAtUtc, issued.Value);
    }

    internal async Task<Result> RevokeAsync(string? reason, RevokeIntegrationCredentialRequest request,
        CancellationToken ct)
    {
        await credentials.LockAsync(ct);
        var credential = await credentials.GetByIdAsync(request.Id, request.Version!.Value, ct);
        if (credential is null) return IntegrationCredentialErrors.NotFound;
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var revoked = credential.Revoke(nowUtc);
        if (revoked.IsFailure) return revoked.Error;
        var allowed = await CheckSecretControlAsync(credential.Id, ct);
        if (allowed.IsFailure) return allowed.Error;
        var secret = await secrets.GetForCredentialAsync(credential.Id, ct);
        secret.Revoke(nowUtc);
        credentials.MarkUpdated(credential);
        audit.Record(SecurityEventType.IntegrationCredentialRevokedByOperator, reason, nowUtc);
        return Result.Success();
    }

    private void BindSecret(Guid tenantId, Guid credentialId) =>
        idempotency.Bind(IntegrationCredentialReplayContributor.ReferenceKind,
            currentUser.Access == Access.Platform ? tenantId : credentialId);

    private async Task<Result> CheckSecretControlAsync(Guid credentialId, CancellationToken ct)
    {
        var assigned = await credentials.ListAssignmentsAsync(credentialId, ct);
        return await roles.CheckSecretControlAsync(assigned, ct);
    }
}

internal sealed record SavedIntegrationCredential(IntegrationCredential Credential,
    IReadOnlyList<IntegrationCredentialRoleRow> Roles, DateTime? LastUsedAtUtc, string? Secret = null)
{
    public override string ToString() => nameof(SavedIntegrationCredential);

    public IntegrationCredentialRow ToRow(DateTime utcNow) => new(Credential.Id, Credential.Name,
        Credential.Prefix, Credential.Last4, Credential.GetStatus(utcNow), Credential.ExpiresAtUtc,
        LastUsedAtUtc, Credential.Version, Credential.Description, Credential.CreatedAtUtc,
        Credential.CreatorId, Credential.CreatorKind, Credential.RevokedAtUtc, Roles);
}
