using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Protege cada continuación por pedido, cuenta, período y revisión. La pérdida de acceso descarta todo el lote.</summary>
internal sealed class HelpdeskMessageQueryService(HelpdeskAccessGuard access, IHelpdeskMessageReader reader,
    IUserDisplayNameReader names, HelpdeskSeenReceiptPolicy receipts, IPayloadProtector protector, TimeProvider clock,
    ILogger<HelpdeskMessageQueryService> logger) : IHelpdeskMessageQueryService
{
    public Task<Result<HelpdeskMessagePageResponse>> ListAsync(Guid requestId, string? after, int pageSize, CancellationToken ct) =>
        OperationLog.RunAsync<HelpdeskMessagePageResponse>(logger, clock, "HelpdeskMessages", async () =>
        {
            var actor = await access.CheckMemberAsync(ct);
            if (actor.IsFailure) return actor.Error;
            var member = actor.Value;
            var scope = await reader.ScopeAsync(requestId, member, ct);
            if (scope is null || !member.Policy.CanRead(scope.Scope, scope.Participates)) return HelpdeskRequestErrors.NotFound;
            if (pageSize is < 1 or > CursorRequest.MaxLimit) return RequestErrors.InvalidRequest;
            var prefix = FormattableString.Invariant($"helpdesk.messages.v1:{requestId:N}:{member.UserId:N}:{member.PeriodId:N}:{scope.Revision}:");
            string? position = null;
            if (after is not null)
            {
                var payload = protector.TryUnprotect(after, member.TenantId);
                if (payload is null || !payload.StartsWith(prefix, StringComparison.Ordinal))
                    return FieldErrors.Validation(nameof(after), ValidationTexts.CursorInvalid);
                position = payload[prefix.Length..];
            }
            var page = await reader.PageAsync(requestId, position, pageSize, scope.Revision, ct);
            Guid[] authors = member.CanReadAll ? [.. page.Items.Select(row => row.AuthorId).OfType<Guid>().Distinct()] : [];
            var labels = authors.Length == 0 ? null : await names.FindAsync(authors, ct);

            var latest = await reader.ScopeAsync(requestId, member, ct);
            var current = await access.CheckMemberAsync(ct);
            if (current.IsFailure || current.Value != member || latest is null || !current.Value.Policy.CanRead(latest.Scope, latest.Participates))
                return HelpdeskRequestErrors.NotFound;
            if (latest != scope) return RequestErrors.ConcurrencyConflict;
            var items = page.Items.Select(row => row.Item with
            {
                AuthorName = row.AuthorId is { } id ? labels?.GetValueOrDefault(id) : null,
            }).ToArray();
            var next = page.NextCursor is null ? null : protector.Protect(prefix + page.NextCursor, member.TenantId);
            long? through = scope.Participates && member.CanRequest ? page.Through : null;
            var receipt = through is { } revision ? receipts.Issue(member.TenantId, requestId, member.UserId, member.PeriodId, revision) : null;
            return new HelpdeskMessagePageResponse(items, next, next is not null, through, receipt);
        });
}
