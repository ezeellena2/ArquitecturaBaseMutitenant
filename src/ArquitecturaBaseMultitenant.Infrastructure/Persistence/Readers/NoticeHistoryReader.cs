using System.Globalization;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Domain.Notifications;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>Lee las novedades sin vencer de un período. Filtra por lo que cada área dijo que se puede ver antes de paginar.</summary>
internal sealed partial class NoticeHistoryReader(ApplicationDbContext context, ITenantContext tenant) : INoticeHistoryReader
{
    public async Task<IReadOnlyList<NoticeOriginRow>> ListOriginsAsync(Guid periodId, DateTime nowUtc, CancellationToken ct) =>
        await Live(periodId, nowUtc).Select(row => new { row.Kind, row.OriginId }).Distinct()
            .Select(row => new NoticeOriginRow(row.Kind, row.OriginId)).ToArrayAsync(ct);

    public Task<CursorResult<NoticeEntryRow>> ListAsync(Guid periodId, IReadOnlyList<NoticeHistoryScope> scopes,
        ListNoticeEntriesRequest request, DateTime nowUtc, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(request);
        // Un origen visible para un área puede no serlo para otra: cada par de tipos y orígenes se filtra aparte.
        var rows = scopes.Select(scope =>
        {
            string[] kinds = [.. scope.Kinds];
            Guid[] origins = [.. scope.OriginIds];
            return Filtered(periodId, request, nowUtc).Where(row => kinds.Contains(row.Kind) && origins.Contains(row.OriginId));
        }).Aggregate((all, next) => all.Concat(next));
        return Project(rows).ToCursorResultAsync(request, row => row.OccurredAtUtc, row => row.Id, ct);
    }

    public Task<NoticeEntryRow?> FindAsync(Guid periodId, Guid entryId, DateTime nowUtc, CancellationToken ct) =>
        Project(Live(periodId, nowUtc).Where(row => row.Id == entryId)).SingleOrDefaultAsync(ct);

    private IQueryable<NoticeEntry> Filtered(Guid periodId, ListNoticeEntriesRequest request, DateTime nowUtc)
    {
        var rows = Live(periodId, nowUtc);
        if (request.Kind is { } kind) rows = rows.Where(row => row.Kind == kind);
        if (request.State == NoticeEntryState.Unread) rows = rows.Where(row => row.ReadAtUtc == null);
        if (request.State == NoticeEntryState.Saved) rows = rows.Where(row => row.SavedAtUtc != null);
        if (request.FromUtc is { } from) rows = rows.Where(row => row.OccurredAtUtc >= from);
        if (request.ToUtc is { } to) rows = rows.Where(row => row.OccurredAtUtc < to);
        return NumberPattern(request.Search) is { } number
            ? rows.Where(row => Regex.IsMatch(row.SubjectLabel, number, RegexOptions.IgnoreCase))
            : rows.ApplySearch(request.Search, row => row.Label, row => row.SubjectLabel);
    }

    private IQueryable<NoticeEntry> Live(Guid periodId, DateTime nowUtc)
    {
        var tenantId = tenant.RequiredTenantId;
        return context.Set<NoticeEntry>().AsNoTracking()
            .Where(row => row.TenantId == tenantId && row.MembershipPeriodId == periodId && row.ExpiresAtUtc > nowUtc);
    }

    private static IQueryable<NoticeEntryRow> Project(IQueryable<NoticeEntry> rows) =>
        rows.Select(row => new NoticeEntryRow(row.Id, row.Kind, row.OriginId, row.SubjectId, row.Label, row.SubjectLabel,
            row.OccurredAtUtc, row.ExpiresAtUtc, row.ReadAtUtc != null, row.SavedAtUtc != null));

    /// <summary>«82» vale para cualquier serie y «S-82» solo para la suya. Los ceros de adelante no cuentan y S-000182 no aparece.</summary>
    internal static string? NumberPattern(string? search)
    {
        var match = VisibleNumber().Match(search?.Trim() ?? string.Empty);
        if (!match.Success) return null;
        var digits = match.Groups["number"].Value.TrimStart('0');
        if (digits.Length == 0) return null;
        var prefix = match.Groups["prefix"].Value;
        return string.Create(CultureInfo.InvariantCulture, $"{(prefix.Length == 0 ? "(^|-)" : "^" + prefix + "-")}0*{digits}$");
    }

    [GeneratedRegex(@"^(?:(?<prefix>[\p{L}\p{Nd}]+)-)?(?<number>[0-9]{1,10})$", RegexOptions.CultureInvariant)]
    private static partial Regex VisibleNumber();
}
