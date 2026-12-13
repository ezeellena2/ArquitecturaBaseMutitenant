using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

internal sealed class FormReadingEvidenceReader(ApplicationDbContext db, ITenantContext tenant) : IFormReadingEvidenceReader
{
    public async Task<IReadOnlyList<FormReadingCountRow>> ListFieldCountsAsync(Guid definitionId, DateTime afterUtc, CancellationToken ct) =>
        await db.Database.SqlQuery<FormReadingCountRow>($"""
            WITH read_fields AS (
                SELECT d."Id", f."FieldId"
                FROM tenant."FormDocuments" AS d
                CROSS JOIN LATERAL unnest(d."ReadFieldIds") AS f("FieldId")
                WHERE d."TenantId" = {tenant.RequiredTenantId} AND d."DefinitionId" = {definitionId}
                    AND d."State" = 'Confirmed' AND d."ReviewedAtUtc" IS NOT NULL AND d."ReviewedAtUtc" >= {afterUtc}
            ), totals AS (
                SELECT "FieldId", count(*)::integer AS "Read" FROM read_fields GROUP BY "FieldId"
            ), changes AS (
                SELECT c."FieldId", count(*)::integer AS "Corrected",
                    count(DISTINCT r."Id")::integer AS "CorrectedRead"
                FROM tenant."FormDocumentCorrections" AS c
                LEFT JOIN read_fields AS r ON r."Id" = c."DocumentId" AND r."FieldId" = c."FieldId"
                WHERE c."TenantId" = {tenant.RequiredTenantId} AND c."DefinitionId" = {definitionId} AND c."CorrectedAtUtc" >= {afterUtc}
                GROUP BY c."FieldId"
            )
            SELECT coalesce(t."FieldId", c."FieldId") AS "FieldId", coalesce(t."Read", 0) AS "Read",
                coalesce(t."Read", 0) - coalesce(c."CorrectedRead", 0) AS "Confirmed", coalesce(c."Corrected", 0) AS "Corrected"
            FROM totals AS t FULL JOIN changes AS c ON t."FieldId" = c."FieldId"
            """).ToArrayAsync(ct);

    public Task<PagedResult<FormReadingExampleRow>> ReadExamplesAsync(Guid definitionId, DateTime afterUtc,
        PagedRequest request, CancellationToken ct) => db.Set<FormDocumentCorrection>().AsNoTracking()
        .Where(row => row.TenantId == tenant.RequiredTenantId && row.DefinitionId == definitionId && row.CorrectedAtUtc >= afterUtc)
        .OrderByDescending(row => row.CorrectedAtUtc).ThenByDescending(row => row.Id)
        .Select(row => new FormReadingExampleRow(row.DocumentId, row.FieldId, row.Proposed, row.Confirmed, row.CorrectedByUserId, row.CorrectedAtUtc))
        .ToPagedResultAsync(request, ct);
}
