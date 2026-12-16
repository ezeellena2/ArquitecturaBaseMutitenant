using System.Security.Cryptography;
using System.Text;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Repositories;

internal sealed class AssistantDocumentWorkResultRepository(ApplicationDbContext db, ITenantContext tenant, IDataProtectionProvider protection)
    : IAssistantDocumentWorkResultRepository
{
    public async Task<string?> FindAsync(Guid operationId, DateTime nowUtc, CancellationToken ct, string? proposalKey = null)
    {
        var scope = tenant.RequiredTenantId;
        var ciphertext = await db.Set<AssistantDocumentWorkResult>().AsNoTracking()
            .Where(row => row.TenantId == scope && row.Id == operationId && row.ExpiresAtUtc > nowUtc)
            .Select(row => row.ProtectedResult).SingleOrDefaultAsync(ct);
        if (ciphertext is null) return null;
        try { return Encoding.UTF8.GetString(For(scope, operationId, proposalKey).Unprotect(ciphertext)); }
        catch (CryptographicException) { return null; }
    }

    public void Add(Guid operationId, string validatedResult, DateTime nowUtc, string? proposalKey = null)
    {
        db.RequireTransaction();
        var scope = tenant.RequiredTenantId;
        var retention = AssistantSnapshotRetentionIndex.Create(operationId, scope, nowUtc);
        var encrypted = For(scope, operationId, proposalKey).Protect(Encoding.UTF8.GetBytes(validatedResult));
        db.Add(AssistantDocumentWorkResult.Create(operationId, encrypted, retention.ExpiresAtUtc));
        db.Add(retention);
    }

    private IDataProtector For(Guid scope, Guid operationId, string? proposalKey) => proposalKey is null
        ? protection.CreateProtector("ArquitecturaBaseMultitenant.Assistant.DocumentWorkResult.v1", scope.ToString("N"), operationId.ToString("N"))
        : protection.CreateProtector("ArquitecturaBaseMultitenant.Assistant.ChannelProposal.v1", scope.ToString("N"),
            operationId.ToString("N"), proposalKey);
}
