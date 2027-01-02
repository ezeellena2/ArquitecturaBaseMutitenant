using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>
/// Abre una consulta con su motivo, confirma el evento y recién entonces entrega la referencia con que se leen los casos. Los casos se nombran con
/// una referencia corta: nunca con la etiqueta, la plantilla ni el destinatario.
/// </summary>
internal sealed class PlatformWorkCaseService(ITenantReader tenants, PlatformWorkAuditWriter audit, IDurableIdempotencyWriter idempotency,
    WorkCaseScopeVerifier seals, WorkCaseResolver cases, WorkCaseFollowUpBuilder followUps, DisplayFormatter formatter,
    IRequestValidator validator, IUnitOfWork unitOfWork, TimeProvider clock, ILogger<PlatformWorkCaseService> logger)
    : IPlatformWorkCaseService
{
    private const int PageSize = 10;

    public Task<Result<WorkScopeResponse>> OpenAsync(OpenWorkScopeRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<WorkScopeResponse>(logger, clock, "OpenStuckWorkScope", async () =>
        {
            ArgumentNullException.ThrowIfNull(request);
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            // Un espacio personal se contesta como si no existiera, antes de dejar un evento.
            if (request.TenantId is { } tenantId && await tenants.FindByIdAsync(tenantId, ct) is not { Kind: TenantKind.Business })
                return WorkCaseErrors.NotFound;
            return await unitOfWork.ExecuteInTransactionAsync<Result<WorkScopeResponse>>(_ =>
            {
                var opened = audit.RecordScope(request.TenantId, Common($"WorkScope.{request.Reason}"));
                idempotency.Bind(WorkScopeReplayVerifier.OpeningKind, opened.Id);
                return Task.FromResult<Result<WorkScopeResponse>>(seals.Issue(opened.Id, opened.ActorId, request.TenantId, opened.OccurredAtUtc));
            }, CommitPolicy.OnSuccess, ct);
        });

    public Task<Result<CursorResult<WorkCaseResponse>>> ListAsync(string? scope, ListWorkCasesRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<CursorResult<WorkCaseResponse>>(logger, clock, "ListStuckWorkCases", async () =>
        {
            ArgumentNullException.ThrowIfNull(request);
            var entered = await cases.EnterAsync(scope, PlatformPermissions.Jobs.Inspect, ct);
            if (entered.IsFailure) return entered.Error;
            using var lease = entered.Value;
            WorkCaseListPosition? after = null;
            if (request.Cursor is not null)
            {
                after = seals.Open<WorkCaseListPosition>(lease.Scope, request.Cursor);
                if (after is null || after.ListFunction != request.FunctionKey || after.ListState != request.State?.ToString())
                    return WorkCaseErrors.NotFound;
            }

            // shortcut: cada fuente trae hasta 1.000 casos de la organización y se ordenan en memoria; si alguna los pasa, paginar en la base.
            var page = (await cases.ListAsync(lease.Scope, ct))
                .Where(row => (request.FunctionKey is null || row.Case.FunctionKey == request.FunctionKey)
                    && (request.State is null || row.Case.State == request.State)
                    && (after is null || Precedes(after, row.Case)))
                .OrderByDescending(row => row.Case.SinceUtc).ThenByDescending(row => row.Case.Id)
                .Take(PageSize + 1).ToArray();
            var items = page.Take(PageSize).Select(row => new WorkCaseResponse(
                seals.Seal(lease.Scope, new WorkCaseKey(row.Case.FunctionKey, row.Case.Id)), row.Case.FunctionKey, Name(row.Function),
                row.Case.State, Label(row.Case), row.Case.SinceUtc)).ToArray();
            var hasMore = page.Length > PageSize;
            return new CursorResult<WorkCaseResponse>(items, hasMore
                ? seals.Seal(lease.Scope, new WorkCaseListPosition(request.FunctionKey, request.State?.ToString(),
                    page[PageSize - 1].Case.SinceUtc, page[PageSize - 1].Case.Id)) : null, hasMore);
        });

    public Task<Result<WorkCaseDetailResponse>> FindAsync(string? scope, string caseRef, string? cursor, CancellationToken ct) =>
        OperationLog.RunAsync<WorkCaseDetailResponse>(logger, clock, "FindStuckWorkCase", async () =>
        {
            var entered = await cases.EnterAsync(scope, PlatformPermissions.Jobs.Inspect, ct);
            if (entered.IsFailure) return entered.Error;
            using var lease = entered.Value;
            WorkCasePartPosition? position = null;
            if (cursor is not null && (position = seals.Open<WorkCasePartPosition>(lease.Scope, cursor)) is null) return WorkCaseErrors.NotFound;
            var offset = position?.Offset ?? 0;
            var found = await cases.FindAsync(lease.Scope, caseRef, offset, PageSize, ct);
            if (found.IsFailure) return found.Error;
            var (function, evidence) = found.Value;
            var row = evidence.Case;
            if (position is not null && position.PartCaseId != row.Id) return WorkCaseErrors.NotFound;

            var followUp = await followUps.FindAsync(lease.Scope.TenantId, row, ct);
            var context = await formatter.CreateForCurrentCultureAsync(TimeZoneInfo.Utc.Id, ct);
            var parts = evidence.Parts.Select((status, index) => new WorkCasePartResponse(
                DisplayFormatter.FormatResource(Common("WorkCase.Part"), context.Profile, formatter.FormatDecimal(offset + index + 1, 0, context)),
                status)).ToArray();
            return new WorkCaseDetailResponse(caseRef, row.FunctionKey, Name(function), row.State, Label(row), row.SinceUtc,
                [.. evidence.History.Select(step => new WorkCaseStepResponse(step.AtUtc, Step(function, step.Key))).Concat(followUp.History)
                    .OrderBy(step => step.AtUtc)],
                evidence.Summary, function.Texts.GetString($"WorkFunction.{function.Key}.NextStep", CultureInfo.CurrentUICulture)!,
                new(parts, evidence.HasMoreParts
                    ? seals.Seal(lease.Scope, new WorkCasePartPosition(row.Id, offset + parts.Length)) : null, evidence.HasMoreParts),
                followUp.Response, WorkCaseFollowUpBuilder.Actions(row, followUp.Response));
        });

    private static bool Precedes(WorkCaseListPosition after, WorkCaseRow row) =>
        row.SinceUtc < after.SinceUtc || (row.SinceUtc == after.SinceUtc && row.Id.CompareTo(after.LastId) < 0);

    private static string Name(WorkFunction function) =>
        function.Texts.GetString($"WorkFunction.{function.Key}.Name", CultureInfo.CurrentUICulture)!;

    // Lo que dice la cola es igual para todas las funciones. Lo propio de una está en los recursos de su módulo.
    private static string Step(WorkFunction function, string key) =>
        function.Texts.GetString($"WorkCase.{function.Key}.{key}", CultureInfo.CurrentUICulture) ?? Common("WorkCase." + key);

    /// <summary>Alcanza para reconocer el caso al hablarlo. Los últimos caracteres del identificador son los que no repiten.</summary>
    private static string Label(WorkCaseRow row) => row.Id.ToString("N")[^6..].ToUpperInvariant();

    private static string Common(string key) => WorkTexts.ResourceManager.GetString(key, CultureInfo.CurrentUICulture)!;
}
