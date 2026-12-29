using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Autoriza cada consulta y vuelve a comprobar el acceso antes de devolver resultados privados o sus totales.</summary>
internal sealed class HelpdeskRequestQueryService(HelpdeskAccessGuard access, IHelpdeskRequestReader reader,
    IUserDisplayNameReader names, IRequestValidator validator, TimeProvider clock,
    ILogger<HelpdeskRequestQueryService> logger) : IHelpdeskRequestQueryService
{
    public Task<Result<HelpdeskRequestPageResponse>> ListOwnAsync(HelpdeskRequestsQuery query, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "HelpdeskListOwn", () => ReadPageAsync(query, own: true, ct));

    public Task<Result<HelpdeskRequestPageResponse>> ListAsync(HelpdeskRequestsQuery query, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "HelpdeskListAll", () => ReadPageAsync(query, own: false, ct));

    public Task<Result<HelpdeskRequestDetailResponse>> GetAsync(Guid id, CancellationToken ct) =>
        OperationLog.RunAsync<HelpdeskRequestDetailResponse>(logger, clock, "HelpdeskGet", async () =>
        {
            var member = await access.CheckMemberAsync(ct);
            if (member.IsFailure) return member.Error;
            if (await reader.FindScopeAsync(id, ct) is not { Scope: var scope } || !member.Value.Policy.CanRead(scope))
                return HelpdeskRequestErrors.NotFound;
            if (await reader.FindDetailAsync(id, scope, ct) is not { } detail) return HelpdeskRequestErrors.NotFound;

            string? author = null;
            if (member.Value.CanReadAll && scope.AuthorId is { } authorId)
                author = (await names.FindAsync([authorId], ct)).GetValueOrDefault(authorId);

            var current = await access.CheckMemberAsync(ct);
            if (current.IsFailure) return current.Error;
            if (!current.Value.SamePeriod(member.Value) || !current.Value.Policy.CanRead(scope)
                || (await reader.FindScopeAsync(id, ct))?.Scope != scope) return HelpdeskRequestErrors.NotFound;
            return detail with { Request = detail.Request with { RequestedBy = current.Value.CanReadAll ? author : null } };
        });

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

    private async Task<Result<HelpdeskRequestPageResponse>> ReadPageAsync(HelpdeskRequestsQuery query,
        bool own, CancellationToken ct)
    {
        var member = await access.CheckMemberAsync(ct);
        if (member.IsFailure) return member.Error;
        if (own ? !member.Value.CanRequest : !member.Value.CanReadAll) return HelpdeskAccessGuard.Forbidden;
        if (await validator.ValidateAsync(query, ct) is { } invalid) return invalid;

        var batch = await reader.ListAsync(query, member.Value, own, ct);
        var page = batch.Page;
        var policy = member.Value.Policy;
        if (page.Items.Any(row => own ? !policy.IsOwn(row.Scope) : !policy.CanRead(row.Scope)))
            return HelpdeskRequestErrors.NotFound;

        Guid[] authors = own ? [] : [.. page.Items.Select(row => row.Scope.AuthorId).OfType<Guid>().Distinct()];
        var labels = authors.Length == 0 ? null : await names.FindAsync(authors, ct);
        var current = await access.CheckMemberAsync(ct);
        if (current.IsFailure) return current.Error;
        if (!current.Value.SamePeriod(member.Value)) return HelpdeskRequestErrors.NotFound;
        if (own ? !current.Value.CanRequest : !current.Value.CanReadAll) return HelpdeskAccessGuard.Forbidden;
        var items = page.Items.Select(row => row.Item with
        {
            RequestedBy = row.Scope.AuthorId is { } id ? labels?.GetValueOrDefault(id) : null,
        }).ToArray();
        const int cap = HelpdeskRequestPageResponse.CountLimit;
        return new HelpdeskRequestPageResponse(items, page.NextCursor, page.HasMore,
            Math.Min(batch.BoundedCount, cap), batch.BoundedCount > cap);
    }
}
