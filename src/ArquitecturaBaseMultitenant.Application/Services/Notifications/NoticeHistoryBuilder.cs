using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Notifications;

/// <summary>
/// Arma las novedades de una persona en la organización y el período de ahora. Cada área dice primero qué puede ver, y la consulta
/// filtra por eso: no hay filas ocultas que se puedan contar. Lo que falla se nombra y no arrastra a las demás.
/// </summary>
internal sealed class NoticeHistoryBuilder(IEnumerable<INoticeHistorySource> sources, INoticeHistoryReader history,
    INoticeHistoryRetentionReader retention, IMemberReader members, IFeatureService features, IReadSavepoint isolation,
    TimeProvider clock)
{
    private readonly INoticeHistorySource[] _sources = [.. sources];

    /// <summary>El período vigente de esa cuenta en la organización activa, o null si no es un miembro activo.</summary>
    internal async Task<Guid?> FindPeriodAsync(Guid userId, CancellationToken ct) =>
        await members.FindByUserIdAsync(userId, ct) is { Status: MemberStatus.Active, PeriodId: { } periodId } ? periodId : null;

    internal async Task<NoticeEntryListResponse> ListAsync(Guid userId, ListNoticeEntriesRequest request, ILogger logger, CancellationToken ct)
    {
        var days = await retention.FindRetentionDaysAsync(ct);
        if (await FindPeriodAsync(userId, ct) is not { } periodId) return new NoticeEntryListResponse([], null, false, [], days, null);

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var origins = await history.ListOriginsAsync(periodId, nowUtc, ct);
        var missing = new HashSet<string>(StringComparer.Ordinal);
        var visible = new List<(INoticeHistorySource Source, NoticeHistoryScope Scope)>();
        string? moduleOff = null;
        foreach (var source in _sources)
        {
            Guid[] own = [.. origins.Where(row => source.Kinds.Contains(row.Kind, StringComparer.Ordinal)).Select(row => row.OriginId).Distinct()];
            if (own.Length == 0) continue;
            if (source.Module is { } module && !await features.IsEnabledAsync(module, ct))
            {
                moduleOff ??= source.Texts.GetString($"Module.{module}.Name", CultureInfo.CurrentUICulture);
                continue;
            }
            if (await ScopeAsync(source, userId, own, missing, logger, ct) is { OriginIds.Count: > 0 } scope) visible.Add((source, scope));
        }
        if (visible.Count == 0) return new NoticeEntryListResponse([], null, false, [.. missing], days, moduleOff);

        var page = await history.ListAsync(periodId, [.. visible.Select(item => item.Scope)], request, nowUtc, ct);
        var items = new Dictionary<Guid, NoticeEntryResponse>(page.Items.Count);
        foreach (var (source, _) in visible)
        {
            NoticeEntryRow[] rows = [.. page.Items.Where(row => source.Kinds.Contains(row.Kind, StringComparer.Ordinal))];
            if (rows.Length == 0) continue;
            var links = await LinksAsync(source, userId, rows, missing, logger, ct);
            foreach (var row in rows) items[row.Id] = Response(source, row, links.GetValueOrDefault(row.Id));
        }
        return new NoticeEntryListResponse([.. page.Items.Select(row => items[row.Id])], page.NextCursor, page.HasMore, [.. missing],
            days, moduleOff);
    }

    /// <summary>Una novedad suya que todavía puede ver. Null si no existe, es ajena, de otro período o de un módulo apagado.</summary>
    internal async Task<(Guid PeriodId, Guid EntryId, NoticeEntryResponse Entry)?> FindAsync(Guid userId, string id, CancellationToken ct)
    {
        if (SourceOf(id, out var entryId) is not { } source || await FindPeriodAsync(userId, ct) is not { } periodId
            || await history.FindAsync(periodId, entryId, clock.GetUtcNow().UtcDateTime, ct) is not { } row
            || !string.Equals(row.PublicId, id, StringComparison.Ordinal)
            || (source.Module is { } module && !await features.IsEnabledAsync(module, ct))
            || !await source.HasAccessAsync(userId, ct)
            || !(await source.ListVisibleOriginsAsync(userId, [row.OriginId], ct)).Contains(row.OriginId)) return null;
        var links = await source.ListLinksAsync(userId, [row], ct);
        return (periodId, entryId, Response(source, row, links.GetValueOrDefault(row.Id)));
    }

    /// <summary>Si el id tiene la forma de una novedad. Los demás avisos de la campana no se guardan.</summary>
    internal bool IsEntry(string id) => SourceOf(id, out _) is not null;

    private INoticeHistorySource? SourceOf(string id, out Guid entryId)
    {
        entryId = Guid.Empty;
        var separator = id?.IndexOf(':', StringComparison.Ordinal) ?? -1;
        if (separator <= 0 || !Guid.TryParseExact(id![(separator + 1)..], "D", out entryId)) return null;
        var kind = id[..separator];
        return _sources.SingleOrDefault(source => source.Kinds.Contains(kind, StringComparer.Ordinal));
    }

    private async Task<NoticeHistoryScope?> ScopeAsync(INoticeHistorySource source, Guid userId, Guid[] originIds, HashSet<string> missing,
        ILogger logger, CancellationToken ct)
    {
        var authorized = false;
        try
        {
            return await isolation.RunAsync<NoticeHistoryScope?>(async token =>
            {
                if (!await source.HasAccessAsync(userId, token)) return null;
                authorized = true;
                return new NoticeHistoryScope(source.Kinds, await source.ListVisibleOriginsAsync(userId, originIds, token));
            }, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            ExceptionLog.Write(logger, source.GetType().Name, exception);
            missing.Add(Name(source, authorized));
            return null;
        }
    }

    // Sin enlace se puede leer igual: la novedad ya dice qué pasó.
    private async Task<IReadOnlyDictionary<Guid, string>> LinksAsync(INoticeHistorySource source, Guid userId, NoticeEntryRow[] rows,
        HashSet<string> missing, ILogger logger, CancellationToken ct)
    {
        try { return await isolation.RunAsync(token => source.ListLinksAsync(userId, rows, token), ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            ExceptionLog.Write(logger, source.GetType().Name, exception);
            missing.Add(Name(source, authorized: true));
            return new Dictionary<Guid, string>();
        }
    }

    private static string Name(INoticeHistorySource source, bool authorized)
    {
        var culture = CultureInfo.CurrentUICulture;
        return (authorized ? source.Texts.GetString($"Notice.Source.{source.Area}", culture) : null)
            ?? CapabilityTexts.Get("Notice.Unavailable", culture);
    }

    private static NoticeEntryResponse Response(INoticeHistorySource source, NoticeEntryRow row, string? link) =>
        new(row.PublicId, row.Kind, NotificationListBuilder.Describe(source.Texts, row.Kind,
            new Dictionary<string, string> { ["subject"] = row.SubjectLabel, ["label"] = row.Label }), row.Label, row.SubjectLabel,
            row.OccurredAtUtc, row.Read, row.Saved, link, row.ExpiresAtUtc);
}
