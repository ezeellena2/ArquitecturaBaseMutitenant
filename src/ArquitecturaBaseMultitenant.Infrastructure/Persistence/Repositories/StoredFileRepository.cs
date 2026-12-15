using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

internal sealed partial class StoredFileRepository(ApplicationDbContext context, ITenantContext tenant) : IStoredFileRepository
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
        if (tenant.TenantId is { } tenantId) return await MarkPrimaryReleasedAsync(tenantId, ids, releasedAtUtc, ct);
        return await context.Database.SqlQuery<Guid>($"""
                WITH locked AS (
                    SELECT "Id" FROM platform."PlatformStoredFiles"
                    WHERE "ReleasedAtUtc" IS NULL AND "Id" = ANY({ids})
                    ORDER BY "Id" FOR UPDATE)
                UPDATE platform."PlatformStoredFiles" file SET "ReleasedAtUtc" = {releasedAtUtc}
                FROM locked WHERE file."Id" = locked."Id" AND file."ReleasedAtUtc" IS NULL
                RETURNING file."Id" AS "Value"
                """).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<RescuedFileRow>> ClaimReleasedPageAsync(DateTime cutoffUtc, DateTime nowUtc,
        CancellationToken ct)
    {
        context.RequireTransaction();
        const int limit = StoredFileCleanupPolicy.BatchSize;
        var maxHours = StoredFileCleanupPolicy.MaxRescueDelay.TotalHours;
        // El 10 es MaxRescueAttempts, como literal. SKIP LOCKED: lo que otro está borrando no espera ni se cuenta.
        FormattableString command = tenant.TenantId is { } tenantId
            ? (FormattableString)$"""
                WITH due AS (
                    SELECT "Id" FROM tenant."StoredFiles"
                    WHERE "TenantId" = {tenantId} AND "ReleasedAtUtc" < {cutoffUtc} AND "CleanupAttempts" < 10
                      AND ("CleanupDueAtUtc" IS NULL OR "CleanupDueAtUtc" <= {nowUtc})
                      AND messaging.can_rescue_file("Id", "TenantId")
                    ORDER BY "ReleasedAtUtc", "Id" LIMIT {limit} FOR UPDATE SKIP LOCKED)
                UPDATE tenant."StoredFiles" AS file SET "CleanupAttempts" = file."CleanupAttempts" + 1,
                    "CleanupDueAtUtc" = {nowUtc} + LEAST(power(2, file."CleanupAttempts"), {maxHours}) * interval '1 hour'
                FROM due WHERE file."TenantId" = {tenantId} AND file."Id" = due."Id"
                RETURNING file."Id", file."CleanupAttempts" AS "Attempts"
                """
            : (FormattableString)$"""
                WITH due AS (
                    SELECT "Id" FROM platform."PlatformStoredFiles"
                    WHERE "ReleasedAtUtc" < {cutoffUtc} AND "CleanupAttempts" < 10
                      AND ("CleanupDueAtUtc" IS NULL OR "CleanupDueAtUtc" <= {nowUtc})
                      AND messaging.can_rescue_file("Id", NULL)
                    ORDER BY "ReleasedAtUtc", "Id" LIMIT {limit} FOR UPDATE SKIP LOCKED)
                UPDATE platform."PlatformStoredFiles" AS file SET "CleanupAttempts" = file."CleanupAttempts" + 1,
                    "CleanupDueAtUtc" = {nowUtc} + LEAST(power(2, file."CleanupAttempts"), {maxHours}) * interval '1 hour'
                FROM due WHERE file."Id" = due."Id"
                RETURNING file."Id", file."CleanupAttempts" AS "Attempts"
                """;
        return await context.Database.SqlQuery<RescuedFileRow>(command).ToArrayAsync(ct);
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
