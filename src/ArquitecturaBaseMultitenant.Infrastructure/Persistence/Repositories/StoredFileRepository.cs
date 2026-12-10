using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

internal sealed class StoredFileRepository(ApplicationDbContext context, ITenantContext tenant) : IStoredFileRepository
{
    public void Add(StoredFileBase file)
    {
        context.RequireTransaction();
        context.Add(file);
    }

    public async Task<IReadOnlyList<Guid>> MarkReleasedAsync(IReadOnlyCollection<Guid> fileIds, DateTime releasedAtUtc,
        CancellationToken ct)
    {
        context.RequireTransaction();
        if (fileIds.Count == 0) return [];
        var ids = fileIds.ToArray();
        // El orden de los locks coincide entre lotes solapados. No se lee el nombre cifrado.
        FormattableString command = tenant.TenantId is { } tenantId
            ? (FormattableString)$"""
                WITH locked AS (
                    SELECT "Id" FROM tenant."StoredFiles"
                    WHERE "TenantId" = {tenantId} AND "ReleasedAtUtc" IS NULL AND "Id" = ANY({ids})
                    ORDER BY "Id" FOR UPDATE)
                UPDATE tenant."StoredFiles" file SET "ReleasedAtUtc" = {releasedAtUtc}
                FROM locked WHERE file."TenantId" = {tenantId} AND file."Id" = locked."Id" AND file."ReleasedAtUtc" IS NULL
                RETURNING file."Id" AS "Value"
                """
            : (FormattableString)$"""
                WITH locked AS (
                    SELECT "Id" FROM platform."PlatformStoredFiles"
                    WHERE "ReleasedAtUtc" IS NULL AND "Id" = ANY({ids})
                    ORDER BY "Id" FOR UPDATE)
                UPDATE platform."PlatformStoredFiles" file SET "ReleasedAtUtc" = {releasedAtUtc}
                FROM locked WHERE file."Id" = locked."Id" AND file."ReleasedAtUtc" IS NULL
                RETURNING file."Id" AS "Value"
                """;
        return await context.Database.SqlQuery<Guid>(command).ToArrayAsync(ct);
    }

    public Task DeleteReleasedAsync(IReadOnlyCollection<Guid> fileIds, CancellationToken ct)
    {
        context.RequireTransaction();
        if (fileIds.Count == 0) return Task.CompletedTask;
        var ids = fileIds.ToArray();
        // La purga técnica toma los mismos locks que la liberación y nunca abre el nombre cifrado.
        FormattableString command = tenant.TenantId is { } tenantId
            ? (FormattableString)$"""
                WITH locked AS (
                    SELECT "Id" FROM tenant."StoredFiles"
                    WHERE "TenantId" = {tenantId} AND "ReleasedAtUtc" IS NOT NULL AND "Id" = ANY({ids})
                    ORDER BY "Id" FOR UPDATE)
                DELETE FROM tenant."StoredFiles" AS file USING locked
                WHERE file."TenantId" = {tenantId} AND file."Id" = locked."Id" AND file."ReleasedAtUtc" IS NOT NULL
                """
            : (FormattableString)$"""
                WITH locked AS (
                    SELECT "Id" FROM platform."PlatformStoredFiles"
                    WHERE "ReleasedAtUtc" IS NOT NULL AND "Id" = ANY({ids})
                    ORDER BY "Id" FOR UPDATE)
                DELETE FROM platform."PlatformStoredFiles" AS file USING locked
                WHERE file."Id" = locked."Id" AND file."ReleasedAtUtc" IS NOT NULL
                """;
        return context.Database.ExecuteSqlAsync(command, ct);
    }
}
