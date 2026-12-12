using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;

internal sealed class FormSuggestionRepository(ApplicationDbContext context, ITenantContext tenant) : IFormSuggestionRepository
{
    public Task LockGraphAsync(CancellationToken ct) =>
        context.AcquireAdvisoryLocksAsync([AdvisoryLockKeys.For(tenant.RequiredTenantId, "forms-suggestion-graph", "all")], ct);

    public Task<bool> ExistsCycleAsync(Guid sourceId, IReadOnlyCollection<Guid> destinations, CancellationToken ct)
    {
        context.RequireTransaction();
        if (destinations.Count == 0) return Task.FromResult(false);

        return context.Database.SqlQuery<bool>($"""
            WITH RECURSIVE reachable(definition_id) AS (
                SELECT unnest({destinations.ToArray()}::uuid[])
                UNION
                SELECT target."DestinationDefinitionId"
                FROM reachable AS path
                JOIN tenant."FormDefinitionStates" AS state ON state."TenantId" = {tenant.RequiredTenantId}
                    AND state."DefinitionId" = path.definition_id
                JOIN tenant."FormSuggestionTargets" AS target ON target."TenantId" = state."TenantId"
                    AND target."SourceDefinitionId" = state."DefinitionId" AND target."SuggestionSetId" = state."ActiveSuggestionSetId"
                WHERE path.definition_id <> {sourceId}
            )
            SELECT EXISTS(SELECT 1 FROM reachable WHERE definition_id = {sourceId}) AS "Value"
            """).SingleAsync(ct);
    }

    public Task<int> CountIncomingAsync(Guid formId, FormAudience audience, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return (from target in context.Set<FormSuggestionTarget>().AsNoTracking()
                where target.TenantId == tenantId && target.DestinationDefinitionId == formId
                join state in context.Set<FormDefinitionState>().AsNoTracking().Where(state => state.TenantId == tenantId)
                    on target.SourceDefinitionId equals state.DefinitionId
                where state.ActiveSuggestionSetId == target.SuggestionSetId
                join source in FormAvailabilityQueryFilters.Available(context, tenantId) on target.SourceDefinitionId equals source.Form.Id
                where !source.Version.AppOnly && !source.Version.PublishedWithoutNumber
                    && (audience == FormAudience.Both || source.Version.Audience == audience)
                select target.SuggestionId).CountAsync(ct);
    }

    public Task<FormSuggestionSet?> FindCurrentAsync(Guid formId, CancellationToken ct) =>
        (from state in context.Set<FormDefinitionState>().AsNoTracking()
         where state.TenantId == tenant.RequiredTenantId && state.DefinitionId == formId
         join revision in Revisions(formId) on state.ActiveSuggestionSetId equals revision.Id
         select revision).SingleOrDefaultAsync(ct);

    public Task<FormSuggestionSet?> FindRevisionAsync(Guid formId, int revision, CancellationToken ct) =>
        Revisions(formId).SingleOrDefaultAsync(row => row.Revision == revision, ct);

    public Task<PagedResult<FormSuggestionRevisionRow>> ListRevisionsAsync(Guid formId, PagedRequest page, CancellationToken ct) =>
        Revisions(formId).OrderByDescending(row => row.Revision)
            .Select(row => new FormSuggestionRevisionRow(row.Revision, row.CreatedByUserId, row.CreatedAtUtc)).ToPagedResultAsync(page, ct);

    public async Task<IReadOnlyList<FormSuggestionFormRow>> ListDestinationsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return [];
        var selected = ids.ToArray();
        return await FormAvailabilityQueryFilters.Published(context, tenant.RequiredTenantId)
            .Where(row => selected.Contains(row.Form.Id) && !row.Version.PublishedWithoutNumber)
            .Select(row => new FormSuggestionFormRow(row.Form.Id, row.Version.Name, row.Version.Audience, row.Version.AppOnly,
                row.Version.Id, row.DeactivatedAtUtc, row.Version.QuestionsJson)
            { VersionNumber = row.Version.Number }).ToArrayAsync(ct);
    }

    public Task<PagedResult<FormSuggestionDestinationResponse>> ListCompatibleAsync(Guid sourceId, FormAudience audience, PagedRequest page,
        CancellationToken ct) => FormAvailabilityQueryFilters.Available(context, tenant.RequiredTenantId)
        .Where(row => row.Form.Id != sourceId && !row.Version.AppOnly && !row.Version.PublishedWithoutNumber
            && (row.Version.Audience == audience || row.Version.Audience == FormAudience.Both))
        .ApplySearch(page.Search, row => row.Version.Name).OrderBy(row => row.Version.Name).ThenBy(row => row.Form.Id)
        .Select(row => new FormSuggestionDestinationResponse(row.Form.Id, row.Version.Name)).ToPagedResultAsync(page, ct);

    public async Task<IReadOnlyList<Guid>> ListMatchingAsync(Guid recordId,
        IReadOnlyDictionary<Guid, IReadOnlyList<FormRecordConditionFilter>> suggestions, CancellationToken ct)
    {
        if (suggestions.Count == 0) return [];
        var tenantId = tenant.RequiredTenantId;
        var source = context.Set<FormRecord>().AsNoTracking().Where(row => row.TenantId == tenantId && row.Id == recordId);
        var candidates = suggestions.Select(candidate => FormRecordQueryFilters.FilterConditions(source, context, tenantId, candidate.Value)
            .Select(_ => candidate.Key));
        return await candidates.Aggregate((left, right) => left.Concat(right)).ToArrayAsync(ct);
    }

    public void Add(FormSuggestionSet set, IReadOnlyList<FormSuggestion> suggestions)
    {
        context.Set<FormSuggestionSet>().Add(set);
        context.Set<FormSuggestionTarget>().AddRange(suggestions.Select(item => FormSuggestionTarget.Create(set, item.Id, item.DestinationId)));
    }

    private IQueryable<FormSuggestionSet> Revisions(Guid formId) => context.Set<FormSuggestionSet>().AsNoTracking()
        .Where(row => row.TenantId == tenant.RequiredTenantId && row.DefinitionId == formId);
}
