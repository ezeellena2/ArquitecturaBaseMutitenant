using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Autoriza cada consulta y vuelve a comprobar el acceso antes de devolver resultados privados o sus totales.</summary>
internal sealed class HelpdeskRequestQueryService(HelpdeskAccessGuard access, IHelpdeskRequestReader reader,
    IUserDisplayNameReader names, IHelpdeskSettingsReader settings, IRequestValidator validator, TimeProvider clock,
    ILogger<HelpdeskRequestQueryService> logger, IOptions<HelpdeskOptions> options) : IHelpdeskRequestQueryService
{
    public Task<Result<HelpdeskRequestPageResponse>> ListOwnAsync(HelpdeskRequestsQuery query, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "HelpdeskListOwn", () => ScreenPageAsync(query, own: true, ct));

    public Task<Result<HelpdeskRequestPageResponse>> ListAsync(HelpdeskRequestsQuery query, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "HelpdeskListAll", () => ScreenPageAsync(query, own: false, ct));

    public Task<Result<HelpdeskChannelPage>> ListForChannelAsync(HelpdeskRequestsQuery query, bool own, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "HelpdeskListForChannel", () => ReadPageAsync(query, own, channel: true, ct));

    public Task<Result<HelpdeskRequestListItemResponse>> GetSummaryAsync(Guid id, CancellationToken ct) =>
        OperationLog.RunAsync<HelpdeskRequestListItemResponse>(logger, clock, "HelpdeskSummary", async () =>
        {
            var actor = await access.CheckRequesterAsync(ct);
            if (actor.IsFailure) return actor.Error;
            if (await reader.FindScopeAsync(id, ct, actor.Value) is not { Scope: var scope } row
                || !actor.Value.Policy.CanRead(scope, row.Participates))
                return HelpdeskRequestErrors.NotFound;
            var summary = await reader.FindSummaryAsync(id, scope, ct);
            var current = await access.CheckRequesterAsync(ct);
            if (current.IsFailure) return current.Error;
            if (summary is null || !current.Value.SamePeriod(actor.Value) || !current.Value.Policy.CanRead(scope, row.Participates)
                || await reader.FindScopeAsync(id, ct, current.Value) != row) return HelpdeskRequestErrors.NotFound;
            return summary with { Title = Title(summary, scope, current.Value.Policy, PrivateTitle), RequestedBy = null };
        });

    // La entrega a Jira escribe varias veces el pedido mientras la persona lo abre. Cada vuelta autoriza desde cero.
    private const int DetailAttempts = 5;

    public Task<Result<HelpdeskRequestDetailResponse>> GetAsync(Guid id, CancellationToken ct) =>
        OperationLog.RunAsync<HelpdeskRequestDetailResponse>(logger, clock, "HelpdeskGet", async () =>
        {
            for (var attempt = 0; attempt < DetailAttempts; attempt++)
                if (await ReadDetailAsync(id, ct) is { } settled) return settled;
            return HelpdeskRequestErrors.NotFound;
        });

    /// <summary>Nulo si el pedido cambió entre las dos lecturas. No dice nada del acceso, que se decide al volver a leer.</summary>
    private async Task<Result<HelpdeskRequestDetailResponse>?> ReadDetailAsync(Guid id, CancellationToken ct)
    {
        var member = await access.CheckMemberAsync(ct);
        if (member.IsFailure) return Result.Failure<HelpdeskRequestDetailResponse>(member.Error);
        if (await reader.FindScopeAsync(id, ct, member.Value) is not { Scope: var scope } row
            || !member.Value.Policy.CanRead(scope, row.Participates))
            return Result.Failure<HelpdeskRequestDetailResponse>(HelpdeskRequestErrors.NotFound);
        if (await reader.FindDetailAsync(id, scope, ct) is not { } detail) return null;

        string? author = null;
        if (member.Value.CanReadAll && scope.AuthorId is { } authorId)
            author = (await names.FindAsync([authorId], ct)).GetValueOrDefault(authorId);

        var days = scope.Status == HelpdeskRequestStatus.Resolved
            ? (await settings.FindAsync(ct))?.ConfirmationDays ?? HelpdeskSettingsLimits.DefaultConfirmationDays
            : HelpdeskSettingsLimits.DefaultConfirmationDays;
        var authorActive = await access.AuthorActiveAsync(scope, member.Value, ct);
        var state = await reader.ConversationAsync(id, member.Value, ct);
        var current = await access.CheckMemberAsync(ct);
        if (current.IsFailure) return Result.Failure<HelpdeskRequestDetailResponse>(current.Error);
        if (!current.Value.SamePeriod(member.Value) || state is null || !current.Value.Policy.CanRead(state.Scope, state.Participates))
            return Result.Failure<HelpdeskRequestDetailResponse>(HelpdeskRequestErrors.NotFound);
        if (state.Scope != scope || state.Version != detail.Version) return null;
        var visible = detail with { Request = detail.Request with { RequestedBy = current.Value.CanReadAll ? author : null } };
        return state.Present(visible, current.Value, clock.GetUtcNow().UtcDateTime, days, authorActive,
            options.Value.JoinWritesEnabled);
    }

    public Task<Result<HelpdeskCreatedResponse>> GetOwnReceiptAsync(Guid id, CancellationToken ct) =>
        OperationLog.RunAsync<HelpdeskCreatedResponse>(logger, clock, "HelpdeskOwnReceipt", async () =>
        {
            var member = await access.CheckRequesterAsync(ct);
            if (member.IsFailure || await reader.FindScopeAsync(id, ct) is not { Scope: var scope }
                || !member.Value.Policy.IsOwn(scope)) return HelpdeskRequestErrors.NotFound;
            var title = await reader.FindTitleAsync(id, scope, ct);
            var current = await access.CheckRequesterAsync(ct);
            if (title is null || current.IsFailure || !current.Value.SamePeriod(member.Value)
                || await reader.FindScopeAsync(id, ct) is not { Scope: var latest } || !current.Value.Policy.IsOwn(latest))
                return HelpdeskRequestErrors.NotFound;
            return new HelpdeskCreatedResponse(id, title, HelpdeskRequestStatus.Received);
        });

    private static string PrivateTitle => HelpdeskTexts.Get("Request.PrivateTitle", CultureInfo.CurrentUICulture);

    private static string Title(HelpdeskRequestListItemResponse item, HelpdeskRequestScope scope,
        HelpdeskAccessPolicy policy, string? privateTitle) =>
        privateTitle is not null && scope.Visibility == HelpdeskVisibility.Private && !policy.IsOwn(scope)
            ? privateTitle : item.Title;

    private async Task<Result<HelpdeskRequestPageResponse>> ScreenPageAsync(HelpdeskRequestsQuery query,
        bool own, CancellationToken ct)
    {
        var result = await ReadPageAsync(query, own, channel: false, ct);
        return result.IsFailure ? result.Error : result.Value.Page;
    }

    private async Task<Result<HelpdeskChannelPage>> ReadPageAsync(HelpdeskRequestsQuery query,
        bool own, bool channel, CancellationToken ct)
    {
        var actor = await access.CheckReadAsync(all: !own, allowIntegration: channel && !own, ct);
        if (actor.IsFailure) return actor.Error;
        if (await validator.ValidateAsync(query, ct) is { } invalid) return invalid;

        var showUnseen = own && !channel;
        if (!own && query.OnlyUnseen) return RequestErrors.InvalidRequest;
        var privateTitle = channel ? PrivateTitle : null;
        var batch = await reader.ListAsync(query, actor.Value, own, privateTitle, ct);
        var page = batch.Page;
        var policy = actor.Value.Policy;
        if (page.Items.Any(row => !Visible(row, policy, own)))
            return HelpdeskRequestErrors.NotFound;

        Guid[] authors = own ? [] : [.. page.Items.Select(row => row.Scope.AuthorId).OfType<Guid>().Distinct()];
        var labels = authors.Length == 0 ? null : await names.FindAsync(authors, ct);
        var retention = channel ? await settings.FindAsync(ct) : null;
        var current = await access.CheckReadAsync(all: !own, allowIntegration: channel && !own, ct);
        if (current.IsFailure) return current.Error;
        if (!current.Value.SameActor(actor.Value) || current.Value.Member?.CanRequest != actor.Value.Member?.CanRequest)
            return HelpdeskRequestErrors.NotFound;
        var closedDays = retention?.ClosedRetentionDays ?? HelpdeskSettingsLimits.DefaultClosedRetentionDays;
        var inactiveDays = retention?.InactiveRetentionDays ?? HelpdeskSettingsLimits.DefaultInactiveRetentionDays;
        var incomplete = channel && MayOmitHistory(query, closedDays, inactiveDays);
        return new HelpdeskChannelPage(PresentPage(batch, policy, privateTitle, showUnseen, labels),
            labels, closedDays, inactiveDays, incomplete);
    }

    private static bool Visible(HelpdeskRequestRow row, HelpdeskAccessPolicy policy, bool own)
    {
        if (row.Item.SystemFailure is not { } failure)
            return own ? policy.CanFollow(row.Scope, row.Participates) : policy.CanRead(row.Scope);

        return !own && policy.CanRead(row.Scope) && !row.Participates
            && row.Scope is { AuthorId: null, AuthorPeriodId: null } && row.Scope.Status == failure.Status
            && failure.Status is HelpdeskRequestStatus.Received or HelpdeskRequestStatus.InProgress or HelpdeskRequestStatus.Resolved
            && failure.OccurredAtUtc.Kind == DateTimeKind.Utc && !string.IsNullOrWhiteSpace(failure.Reference);
    }

    private static HelpdeskRequestPageResponse PresentPage(HelpdeskRequestPageRow batch, HelpdeskAccessPolicy policy,
        string? privateTitle, bool showUnseen, IReadOnlyDictionary<Guid, string>? labels)
    {
        var page = batch.Page;
        var items = page.Items.Select(row => PresentItem(row, policy, privateTitle, showUnseen, labels)).ToArray();
        const int cap = HelpdeskRequestPageResponse.CountLimit;
        return new(items, page.NextCursor, page.HasMore, Math.Min(batch.BoundedCount, cap),
            batch.BoundedCount > cap, showUnseen ? Math.Clamp(batch.Unseen, 0, cap + 1) : 0);
    }

    private static HelpdeskRequestListItemResponse PresentItem(HelpdeskRequestRow row, HelpdeskAccessPolicy policy,
        string? privateTitle, bool showUnseen, IReadOnlyDictionary<Guid, string>? labels)
    {
        if (row.Item.SystemFailure is { } failure)
            return new(row.Item.Id, failure.Reference, HelpdeskRequestType.Problem,
                HelpdeskTexts.Get("Request.SystemFailureTitle", CultureInfo.CurrentUICulture), failure.Status,
                failure.OccurredAtUtc, failure.OccurredAtUtc, false, null)
            { SystemFailure = failure };

        return row.Item with
        {
            Title = Title(row.Item, row.Scope, policy, privateTitle),
            Unseen = showUnseen && row.Item.Unseen,
            RequestedBy = row.Scope.AuthorId is { } id ? labels?.GetValueOrDefault(id) : null,
        };
    }

    // Un pedido que todavía sigue abierto solo puede faltar por el plazo sin cambios.
    private bool MayOmitHistory(HelpdeskRequestsQuery query, int closedDays, int inactiveDays)
    {
        var onlyOpen = query.SelectedStatuses() is { } statuses
            && statuses.All(status => status is HelpdeskRequestStatus.Received or HelpdeskRequestStatus.InProgress);
        var days = onlyOpen ? inactiveDays : closedDays;
        return query.CreatedFromUtc is null || query.CreatedFromUtc <= clock.GetUtcNow().UtcDateTime.AddDays(-days);
    }
}
