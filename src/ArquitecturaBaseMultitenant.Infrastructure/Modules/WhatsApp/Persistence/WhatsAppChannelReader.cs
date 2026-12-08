using System.Linq.Expressions;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>Proyecta los números de la organización del claim y el de Plataforma; el contador sale del mes en la zona de cada número.</summary>
internal sealed class WhatsAppChannelReader(ApplicationDbContext context, ITenantContext tenant, ITimeZoneService zones, TimeProvider clock)
    : IWhatsAppChannelReader
{
    public async Task<PagedResult<WhatsAppNumberResponse>> ListOrganizationAsync(WhatsAppNumberListRequest request, DateTime nowUtc,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var page = await Organization()
            .ApplySearch(request.Search, value => value.DisplayNumber, value => value.VerifiedName)
            .OrderBy(value => value.DisplayNumber).ThenBy(value => value.Id)
            .ToPagedResultAsync(request, ct);
        return page.WithItems(await ProjectAsync(page.Items, nowUtc, ct));
    }

    public async Task<WhatsAppNumberResponse?> FindOrganizationAsync(Guid id, DateTime nowUtc, CancellationToken ct)
    {
        var row = await Organization().SingleOrDefaultAsync(value => value.Id == id, ct);
        return row is null ? null : (await ProjectAsync([row], nowUtc, ct))[0];
    }

    public Task<int> CountOrganizationAsync(WhatsAppNumberStatus? status, CancellationToken ct) =>
        (status is { } shown ? Organization().Where(Shows(shown, clock.GetUtcNow().UtcDateTime)) : Organization()).CountAsync(ct);

    /// <summary><see cref="WhatsAppChannel.ResolveStatus"/> en SQL: el estado que muestra cada número, sin traer las filas.</summary>
    private static Expression<Func<WhatsAppChannel, bool>> Shows(WhatsAppNumberStatus status, DateTime nowUtc) => status switch
    {
        WhatsAppNumberStatus.Disconnected or WhatsAppNumberStatus.ReconnectRequired => value => value.Status == status,
        WhatsAppNumberStatus.Restricted => value => value.Status != WhatsAppNumberStatus.Disconnected
            && value.Status != WhatsAppNumberStatus.ReconnectRequired
            && (value.IsPermanentlyRestricted || value.RestrictedUntilUtc > nowUtc),
        WhatsAppNumberStatus.Connected => value =>
            (value.Status == WhatsAppNumberStatus.Connected || value.Status == WhatsAppNumberStatus.Restricted)
            && !value.IsPermanentlyRestricted && (value.RestrictedUntilUtc == null || value.RestrictedUntilUtc <= nowUtc),
        _ => value => value.Status == status
            && !value.IsPermanentlyRestricted && (value.RestrictedUntilUtc == null || value.RestrictedUntilUtc <= nowUtc),
    };

    public async Task<IReadOnlyList<WhatsAppNumberPendingRow>> ListPaymentMissingAsync(int limit, CancellationToken ct) =>
        await Organization().Where(value => value.Status == WhatsAppNumberStatus.PaymentMissing)
            .OrderBy(value => value.ConnectedAtUtc).ThenBy(value => value.Id).Take(limit)
            .Select(value => new WhatsAppNumberPendingRow(value.Id, value.DisplayNumber ?? string.Empty, value.ModifiedAtUtc ?? value.ConnectedAtUtc,
                WhatsAppNumberStatus.PaymentMissing, null, false))
            .ToArrayAsync(ct);

    public async Task<IReadOnlyList<WhatsAppNumberPendingRow>> ListOrganizationPendingAsync(DateTime nowUtc, CancellationToken ct)
    {
        var rows = await Organization()
            .Select(value => new
            {
                value.Id,
                DisplayNumber = value.DisplayNumber ?? string.Empty,
                SinceUtc = value.ModifiedAtUtc ?? value.ConnectedAtUtc,
                value.Status,
                value.RestrictedUntilUtc,
                value.IsPermanentlyRestricted,
            })
            .ToArrayAsync(ct);
        return
        [
            .. rows
                .Select(value => new
                {
                    value.Id,
                    value.DisplayNumber,
                    value.SinceUtc,
                    Effective = WhatsAppChannel.ResolveStatus(value.Status, value.RestrictedUntilUtc, value.IsPermanentlyRestricted, nowUtc),
                    value.RestrictedUntilUtc,
                    value.IsPermanentlyRestricted,
                })
                .Where(value => value.Effective is WhatsAppNumberStatus.ReconnectRequired
                    or WhatsAppNumberStatus.Restricted
                    or WhatsAppNumberStatus.PaymentMissing)
                .OrderBy(value => value.Effective switch
                {
                    WhatsAppNumberStatus.ReconnectRequired => 0,
                    WhatsAppNumberStatus.Restricted => 1,
                    _ => 2,
                })
                .ThenBy(value => value.SinceUtc)
                .ThenBy(value => value.Id)
                .Select(value => new WhatsAppNumberPendingRow(
                    value.Id,
                    value.DisplayNumber,
                    value.SinceUtc,
                    value.Effective,
                    value.Effective == WhatsAppNumberStatus.Restricted && !value.IsPermanentlyRestricted ? value.RestrictedUntilUtc : null,
                    value.Effective == WhatsAppNumberStatus.Restricted && value.IsPermanentlyRestricted))
        ];
    }

    public async Task<IReadOnlyList<string>> ListActivePhoneIdsAsync(IReadOnlyCollection<string> phoneNumberIds, CancellationToken ct) =>
        phoneNumberIds.Count == 0
            ? []
            : await Active().Where(value => phoneNumberIds.Contains(value.PhoneNumberId)).Select(value => value.PhoneNumberId).ToArrayAsync(ct);

    public async Task<WhatsAppPlatformNumberRow?> FindPlatformAsync(DateTime nowUtc, CancellationToken ct)
    {
        var row = await Active().SingleOrDefaultAsync(value => value.OrganizationId == null, ct);
        if (row is null) return null;
        var usage = await UsageAsync([row], nowUtc, ct);
        return new WhatsAppPlatformNumberRow(Project(row, null, usage.GetValueOrDefault(row.Id), nowUtc), row.ConsultationsEnabled,
            usage.GetValueOrDefault(row.Id)?.OtherDelivered ?? 0);
    }

    public Task<WhatsAppPlatformChannelRow?> FindPlatformStateAsync(CancellationToken ct) =>
        Active().Where(value => value.OrganizationId == null)
            .Select(value => new WhatsAppPlatformChannelRow(value.Id, value.PhoneNumberId, value.DisplayNumber, value.Status,
                value.ConsultationsEnabled, value.RestrictedUntilUtc, value.IsPermanentlyRestricted))
            .SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyList<Guid>> ListOrganizationIdsAsync(CancellationToken ct) =>
        await Active().Where(value => value.OrganizationId != null).Select(value => value.OrganizationId!.Value).Distinct().OrderBy(value => value)
            .ToArrayAsync(ct);

    public async Task<IReadOnlyList<Guid>> ListOrganizationIdsWithNumbersAsync(CancellationToken ct) =>
        await context.Set<WhatsAppChannel>().AsNoTracking().Where(value => value.OrganizationId != null)
            .Select(value => value.OrganizationId!.Value).Distinct().OrderBy(value => value).ToArrayAsync(ct);

    public async Task<IReadOnlyList<Guid>> ListOrganizationIdsWithDueWaitingNoticesAsync(DateTime nowUtc, CancellationToken ct) =>
        await context.Database.SqlQuery<Guid>(
            $"""SELECT id AS "Value" FROM tenant.list_whatsapp_organizations_with_due_waiting_notices({nowUtc}) AS id""").ToArrayAsync(ct);

    public Task<bool> HasDuePlatformWaitingNoticesAsync(DateTime nowUtc, CancellationToken ct) =>
        context.Database.SqlQuery<bool>($"""
            SELECT (
                EXISTS (
                    SELECT 1
                    FROM platform."PlatformWhatsAppTeams" t
                    WHERE t."NotifyAfterMinutes" IS NOT NULL
                      AND NOT EXISTS (
                          SELECT 1 FROM platform."PlatformWhatsAppTeamNotices" n WHERE n."TeamId" = t."Id")
                      AND EXISTS (
                          SELECT 1
                          FROM platform."PlatformWhatsAppChats" c
                          WHERE c."TeamId" = t."Id"
                            AND c."AssigneeUserId" IS NULL
                            AND c."WaitingSinceUtc" IS NOT NULL
                            AND c."WaitingSinceUtc" + pg_catalog.make_interval(mins => t."NotifyAfterMinutes") <= {nowUtc}))
                OR EXISTS (
                    SELECT 1
                    FROM platform."PlatformWhatsAppTeamNotices" n
                    WHERE NOT EXISTS (
                        SELECT 1
                        FROM platform."PlatformWhatsAppChats" c
                        WHERE c."TeamId" = n."TeamId"
                          AND c."AssigneeUserId" IS NULL
                          AND c."WaitingSinceUtc" IS NOT NULL))) AS "Value"
            """).SingleAsync(ct);

    public async Task<WhatsAppDueWaitingNoticesRow> FindDueWaitingNoticeTargetsAsync(DateTime nowUtc, CancellationToken ct)
    {
        var rows = await context.Database.SqlQuery<WaitingNoticeTargetRow>($"""
            SELECT id AS "OrganizationId", false AS "IsPlatform"
            FROM tenant.list_whatsapp_organizations_with_due_waiting_notices({nowUtc}) AS id
            UNION ALL
            SELECT NULL::uuid AS "OrganizationId", true AS "IsPlatform"
            WHERE EXISTS (
                SELECT 1
                FROM platform."PlatformWhatsAppTeams" t
                WHERE t."NotifyAfterMinutes" IS NOT NULL
                  AND NOT EXISTS (
                      SELECT 1 FROM platform."PlatformWhatsAppTeamNotices" n WHERE n."TeamId" = t."Id")
                  AND EXISTS (
                      SELECT 1
                      FROM platform."PlatformWhatsAppChats" c
                      WHERE c."TeamId" = t."Id"
                        AND c."AssigneeUserId" IS NULL
                        AND c."WaitingSinceUtc" IS NOT NULL
                        AND c."WaitingSinceUtc" + pg_catalog.make_interval(mins => t."NotifyAfterMinutes") <= {nowUtc}))
               OR EXISTS (
                SELECT 1
                FROM platform."PlatformWhatsAppTeamNotices" n
                WHERE NOT EXISTS (
                    SELECT 1
                    FROM platform."PlatformWhatsAppChats" c
                    WHERE c."TeamId" = n."TeamId"
                      AND c."AssigneeUserId" IS NULL
                      AND c."WaitingSinceUtc" IS NOT NULL))
            """).ToArrayAsync(ct);

        return new(
            [.. rows.Where(static row => !row.IsPlatform && row.OrganizationId.HasValue).Select(static row => row.OrganizationId!.Value)],
            rows.Any(static row => row.IsPlatform));
    }

    public async Task<IReadOnlyList<Guid>> ListOrganizationIdsWithDueBroadcastsAsync(DateTime nowUtc, CancellationToken ct) =>
        await context.Database.SqlQuery<Guid>(
            $"""SELECT id AS "Value" FROM tenant.list_whatsapp_organizations_with_due_broadcasts({nowUtc}) AS id""").ToArrayAsync(ct);

    public async Task<IReadOnlyList<Guid>> ListOrganizationIdsWithDueFlowDeprecationsAsync(DateTime nowUtc, CancellationToken ct) =>
        await context.Database.SqlQuery<Guid>(
            $"""SELECT id AS "Value" FROM tenant.list_whatsapp_organizations_with_due_flow_deprecations({nowUtc}) AS id""").ToArrayAsync(ct);

    public Task<bool> IsActiveAsync(string phoneNumberId, CancellationToken ct) =>
        Active().AnyAsync(value => value.PhoneNumberId == phoneNumberId, ct);

    public Task<WhatsAppInboundChannel?> FindInboundAsync(Guid? channelId, string phoneNumberId, CancellationToken ct) =>
        (channelId is { } id
            ? context.Set<WhatsAppChannel>().AsNoTracking().Where(value => value.Id == id)
            : Active().Where(value => value.PhoneNumberId == phoneNumberId && value.OrganizationId == null))
        .Select(value => new WhatsAppInboundChannel(value.Id, value.OrganizationId, value.PhoneNumberId, value.Status,
            value.ConsultationsEnabled, value.UsageTimeZoneId))
        .SingleOrDefaultAsync(ct);

    public Task<WhatsAppSendingChannelRow?> FindSendingAsync(Guid? channelId, string phoneNumberId, CancellationToken ct) =>
        (channelId is { } id
            ? context.Set<WhatsAppChannel>().AsNoTracking().Where(value => value.Id == id)
            : Active().Where(value => value.PhoneNumberId == phoneNumberId))
        .Select(value => new WhatsAppSendingChannelRow(value.Id, value.PhoneNumberId, value.WabaId, value.OrganizationId, value.Status,
            value.EncryptedToken, value.RestrictedUntilUtc, value.IsPermanentlyRestricted))
        .SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyList<WhatsAppTemplateAccountRow>> ListTemplateAccountsAsync(bool platform, CancellationToken ct) =>
        Accounts(await (platform ? Active().Where(value => value.OrganizationId == null) : Organization()).OrderBy(value => value.ConnectedAtUtc)
            .ThenBy(value => value.Id).Select(value => new WhatsAppTemplateAccountRow(value.Id, value.WabaId, value.EncryptedToken)).ToArrayAsync(ct));

    public async Task<IReadOnlyList<WhatsAppTemplateAccountRow>> ListAccountNumbersAsync(string wabaId, CancellationToken ct) =>
        string.IsNullOrWhiteSpace(wabaId)
            ? []
            : await Organization().Where(value => value.WabaId == wabaId)
                .OrderBy(value => value.Status != WhatsAppNumberStatus.Connected)
                .ThenBy(value => value.ConnectedAtUtc)
                .ThenBy(value => value.Id)
                .Select(value => new WhatsAppTemplateAccountRow(value.Id, value.WabaId, value.EncryptedToken))
                .ToArrayAsync(ct);

    public async Task<IReadOnlyList<WhatsAppTemplateAccountRow>> ListAllTemplateAccountsAsync(CancellationToken ct) =>
        Accounts(await Active().OrderBy(value => value.ConnectedAtUtc).ThenBy(value => value.Id)
            .Select(value => new WhatsAppTemplateAccountRow(value.Id, value.WabaId, value.EncryptedToken)).ToArrayAsync(ct));

    public Task<bool> HasActiveAccountAsync(string wabaId, CancellationToken ct) => Active().AnyAsync(value => value.WabaId == wabaId, ct);

    public Task<WhatsAppWabaOwnerRow?> FindWabaOwnerAsync(string wabaId, CancellationToken ct) =>
        string.IsNullOrWhiteSpace(wabaId)
            ? Task.FromResult<WhatsAppWabaOwnerRow?>(null)
            : Active().Where(value => value.WabaId == wabaId)
                .OrderBy(value => value.Id)
                .Select(value => new WhatsAppWabaOwnerRow(value.OrganizationId))
                .FirstOrDefaultAsync(ct);

    private static WhatsAppTemplateAccountRow[] Accounts(WhatsAppTemplateAccountRow[] rows) =>
        [.. rows.DistinctBy(row => row.WabaId, StringComparer.Ordinal)];

    private IQueryable<WhatsAppChannel> Active() =>
        context.Set<WhatsAppChannel>().AsNoTracking().Where(value => value.Status != WhatsAppNumberStatus.Disconnected);

    private IQueryable<WhatsAppChannel> Organization()
    {
        var organizationId = tenant.RequiredTenantId;
        return Active().Where(value => value.OrganizationId == organizationId);
    }

    private async Task<IReadOnlyList<WhatsAppNumberResponse>> ProjectAsync(IReadOnlyList<WhatsAppChannel> rows, DateTime nowUtc, CancellationToken ct)
    {
        if (rows.Count == 0) return [];
        var organizationId = tenant.RequiredTenantId;
        var companyIds = rows.Select(value => value.CompanyId).OfType<Guid>().Distinct().ToArray();
        var companies = companyIds.Length == 0 ? new Dictionary<Guid, string>()
            : await context.Companies.AsNoTracking().Where(company => company.TenantId == organizationId && companyIds.Contains(company.Id))
                .ToDictionaryAsync(company => company.Id, company => company.Name, ct);
        var usage = await UsageAsync(rows, nowUtc, ct);
        return [.. rows.Select(row => Project(row, row.CompanyId is { } company && companies.TryGetValue(company, out var name)
            ? new WhatsAppReferenceResponse(company, name) : null, usage.GetValueOrDefault(row.Id), nowUtc))];
    }

    private async Task<Dictionary<Guid, WhatsAppChannelUsage>> UsageAsync(IReadOnlyList<WhatsAppChannel> rows, DateTime nowUtc, CancellationToken ct)
    {
        var months = rows.ToDictionary(row => row.Id, row => WhatsAppChannel.UsageMonth(zones.ConvertToLocal(nowUtc, row.UsageTimeZoneId)));
        var ids = months.Keys.ToArray();
        var candidates = months.Values.Distinct().ToArray();
        var usages = await context.Set<WhatsAppChannelUsage>().AsNoTracking()
            .Where(value => ids.Contains(value.ChannelId) && candidates.Contains(value.Month)).ToArrayAsync(ct);
        return usages.Where(value => months[value.ChannelId] == value.Month).ToDictionary(value => value.ChannelId);
    }

    private static WhatsAppNumberResponse Project(WhatsAppChannel row, WhatsAppReferenceResponse? company, WhatsAppChannelUsage? usage,
        DateTime nowUtc)
    {
        var effectiveStatus = row.EffectiveStatus(nowUtc);
        var restricted = effectiveStatus == WhatsAppNumberStatus.Restricted;
        return new(row.Id, row.DisplayNumber ?? string.Empty, row.VerifiedName, company, effectiveStatus, row.Coexistence,
            usage?.ServiceDelivered ?? 0, WhatsAppFeature.FreeServiceMessagesPerMonth, usage?.ServiceCharged ?? 0, row.ConnectedAtUtc, row.Version,
            row.QualityRating, row.QualityFlagged, restricted && !row.IsPermanentlyRestricted ? row.RestrictedUntilUtc : null,
            restricted && row.IsPermanentlyRestricted);
    }

    private sealed record WaitingNoticeTargetRow(Guid? OrganizationId, bool IsPlatform);
}
