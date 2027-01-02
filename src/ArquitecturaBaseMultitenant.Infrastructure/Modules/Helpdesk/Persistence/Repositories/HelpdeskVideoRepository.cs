using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Repositories;

/// <summary>La cuenta serializa las escrituras. El consumo y la limpieza compiten por la misma fila de la reserva.</summary>
internal sealed class HelpdeskVideoRepository(ApplicationDbContext db, ITenantContext tenant, IVideoSanitizer sanitizer, IFileStorageStatus storage,
    TimeProvider clock) : IHelpdeskVideoRepository, IHelpdeskVideoManifestRepository, IHelpdeskVideoAttachmentRepository,
    IHelpdeskVideoCleanupRepository
{
    public async Task<HelpdeskVideoLimits?> LimitsAsync(CancellationToken ct)
    {
        if (!storage.IsConfigured || !sanitizer.IsAvailable) return null;
        var row = await db.Set<HelpdeskSettings>().AsNoTracking()
            .Where(settings => settings.Id == HelpdeskSettings.SingletonId)
            .Select(settings => new { settings.VideoMaxBytes, settings.VideoMaxDurationSeconds, settings.VideoGrantsPerHour })
            .SingleOrDefaultAsync(ct);
        return new(row?.VideoMaxBytes ?? HelpdeskSettingsLimits.DefaultVideoMaxBytes,
            TimeSpan.FromSeconds(row?.VideoMaxDurationSeconds ?? HelpdeskSettingsLimits.DefaultVideoMaxDurationSeconds),
            row?.VideoGrantsPerHour ?? HelpdeskSettingsLimits.DefaultVideoGrantsPerHour, HelpdeskVideoGrant.Lifetime);
    }

    public async Task<FileUploadGrant?> FindAsync(Guid grantId, bool latest, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var rows = db.Set<HelpdeskVideoGrant>().Where(row => row.TenantId == tenantId);
        var exact = rows.Where(row => row.Id == grantId);
        var query = latest
            ? from origin in exact
              join grant in rows on new { origin.ChainId, origin.UserId, origin.PeriodId }
                  equals new { grant.ChainId, grant.UserId, grant.PeriodId }
              orderby grant.Revision descending
              select grant
            : exact;
        // La preparación externa no deja en el contexto una copia vieja para la segunda lectura bajo bloqueo.
        var tracked = db.Database.CurrentTransaction is not null;
        var found = await (tracked ? query.AsTracking() : query.AsNoTracking()).FirstOrDefaultAsync(ct);
        return found is not null && !found.Consumed && found.Retained(clock.GetUtcNow().UtcDateTime) ? Map(found) : null;
    }

    public async Task<IReadOnlyList<FileUploadBlock>> BlocksAsync(Guid grantId, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return await (from part in db.Set<HelpdeskVideoBlock>().AsNoTracking()
                      join grant in db.Set<HelpdeskVideoGrant>() on new { part.TenantId, part.GrantId }
                          equals new { grant.TenantId, GrantId = grant.Id }
                      where part.TenantId == tenantId && part.GrantId == grantId && !grant.Consumed
                          && grant.CompletedFileId == null && (long)part.Index * FileUploadGrant.BlockSize < grant.ByteLength
                      orderby part.Index
                      select new FileUploadBlock(part.GrantId, part.Index, part.Length, part.BlockKey)).ToArrayAsync(ct);
    }

    public Task<DateTime?> FindLimitingGrantAsync(Guid userId, DateTime afterUtc, int limit, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        var tenantId = tenant.RequiredTenantId;
        return db.Set<HelpdeskVideoGrant>().AsNoTracking()
            .Where(row => row.TenantId == tenantId && row.UserId == userId && row.CreatedAtUtc > afterUtc)
            .OrderByDescending(row => row.CreatedAtUtc).ThenByDescending(row => row.Id)
            .Skip(limit - 1).Select(row => (DateTime?)row.CreatedAtUtc).FirstOrDefaultAsync(ct);
    }

    public void Add(FileUploadGrant grant, Guid? previousGrantId, DateTime createdAtUtc)
    {
        db.RequireTransaction();
        if (grant.Owner.TenantId != tenant.RequiredTenantId || grant.Owner.Use != HelpdeskVideoGrant.Use
            || !FileMediaTypes.ConvertibleVideos.Contains(grant.MediaType) || grant.CompletedFileId.HasValue)
            throw new ArgumentException("Invalid video grant.", nameof(grant));

        var previous = previousGrantId.HasValue ? Tracked(previousGrantId.Value) : null;
        db.Add(HelpdeskVideoGrant.Create(grant.GrantId, grant.Owner.UserId, grant.Owner.PeriodId, grant.ByteLength,
            createdAtUtc, grant.ExpiresAtUtc, previous, grant.MediaType));
    }

    public async Task ReplaceAsync(FileUploadBlock block, CancellationToken ct)
    {
        db.RequireTransaction();
        var grant = Tracked(block.GrantId);
        if (!block.BelongsTo(Map(grant))) throw new ArgumentException("Invalid video block.", nameof(block));
        var tenantId = tenant.RequiredTenantId;
        var previous = await db.Set<HelpdeskVideoBlock>().AsTracking().SingleOrDefaultAsync(part =>
            part.TenantId == tenantId && part.GrantId == block.GrantId && part.Index == block.Index, ct);
        if (previous is null) db.Add(HelpdeskVideoBlock.Create(grant, block.Index, block.Length, block.StorageKey));
        else previous.Replace(grant, block.Length, block.StorageKey);
    }

    public void Complete(Guid grantId, Guid fileId)
    {
        db.RequireTransaction();
        Tracked(grantId).Complete(fileId);
    }

    public async Task<Guid?> ConsumeAsync(Guid grantId, FileUploadOwner owner, CancellationToken ct)
    {
        db.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        if (owner.TenantId != tenantId || owner.Use != HelpdeskVideoGrant.Use) return null;

        var grant = await db.Set<HelpdeskVideoGrant>().FromSqlInterpolated($"""
            SELECT * FROM tenant."HelpdeskVideoGrants"
            WHERE "TenantId" = {tenantId} AND "Id" = {grantId}
                AND "UserId" = {owner.UserId} AND "PeriodId" = {owner.PeriodId}
                AND NOT "Consumed" AND "CompletedFileId" IS NOT NULL
            ORDER BY "Id" FOR UPDATE
            """).AsTracking().SingleOrDefaultAsync(ct);
        if (grant?.CompletedFileId is not { } fileId || await LimitsAsync(ct) is not { } limits
            || !limits.Allows(grant.ByteLength, grant.MediaType)) return null;

        var available = await db.Set<StoredFile>().AsNoTracking().AnyAsync(file =>
            file.TenantId == tenantId && file.Id == fileId && file.Use == HelpdeskVideoGrant.Use
            && file.MediaType == FileMediaTypes.VideoMp4 && file.ByteLength <= limits.MaxBytes
            && file.PrimaryReleasedAtUtc == null && file.ReleasedAtUtc == null, ct);
        return available ? grant.Consume(clock.GetUtcNow().UtcDateTime) : null;
    }

    public Task<Guid[]> ExpiredOrganizationsAsync(DateTime beforeUtc, Guid after, int take, CancellationToken ct) =>
        db.Database.SqlQuery<Guid>($"""
            SELECT "TenantId" AS "Value" FROM tenant.helpdesk_video_expired_organizations({beforeUtc}, {after}, {take})
            ORDER BY "TenantId"
            """).ToArrayAsync(ct);

    public async Task<(int Removed, Guid[] FileIds)> RemoveExpiredAsync(DateTime beforeUtc, int take, CancellationToken ct)
    {
        db.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        var expired = await db.Set<HelpdeskVideoGrant>().FromSqlInterpolated($"""
            SELECT * FROM tenant."HelpdeskVideoGrants"
            WHERE "TenantId" = {tenantId} AND "ExpiresAtUtc" <= {beforeUtc}
            ORDER BY "ExpiresAtUtc", "Id" LIMIT {take} FOR UPDATE SKIP LOCKED
            """).AsTracking().ToArrayAsync(ct);
        db.RemoveRange(expired);
        return (expired.Length, expired.Where(row => row.CompletedFileId.HasValue)
            .Select(row => row.CompletedFileId!.Value).ToArray());
    }

    private HelpdeskVideoGrant Tracked(Guid grantId)
    {
        var tenantId = tenant.RequiredTenantId;
        return db.Set<HelpdeskVideoGrant>().Local.Single(row => row.TenantId == tenantId && row.Id == grantId);
    }

    private static FileUploadGrant Map(HelpdeskVideoGrant row) => new(row.Id,
        new FileUploadOwner(row.TenantId, row.UserId, row.PeriodId, HelpdeskVideoGrant.Use), row.ByteLength,
        row.MediaType, row.ExpiresAtUtc)
    { CompletedFileId = row.CompletedFileId };
}
