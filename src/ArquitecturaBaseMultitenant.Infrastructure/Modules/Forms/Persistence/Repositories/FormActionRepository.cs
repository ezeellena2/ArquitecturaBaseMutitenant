using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;

internal sealed class FormActionRepository(ApplicationDbContext context, ITenantContext tenant) : IFormActionRepository
{
    public void AddRange(IReadOnlyCollection<FormActionExecution> executions) =>
        context.Set<FormActionExecution>().AddRange(executions);

    public Task<FormActionExecution?> FindAsync(Guid executionId, CancellationToken ct) =>
        Current().SingleOrDefaultAsync(action => action.Id == executionId, ct);

    public Task<FormActionExecution?> LockAsync(Guid executionId, CancellationToken ct)
    {
        context.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        return context.Set<FormActionExecution>().FromSqlInterpolated($"""
            SELECT *, xmin FROM tenant."FormActionExecutions"
            WHERE "TenantId" = {tenantId} AND "Id" = {executionId}
            FOR NO KEY UPDATE
            """).SingleOrDefaultAsync(ct);
    }

    public Task<FormActionRecipient?> LockRecipientAsync(Guid executionId, Guid recipientId, CancellationToken ct)
    {
        context.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        return context.Set<FormActionRecipient>().FromSqlInterpolated($"""
            SELECT *, xmin FROM tenant."FormActionRecipients"
            WHERE "TenantId" = {tenantId} AND "ExecutionId" = {executionId} AND "Id" = {recipientId}
            FOR NO KEY UPDATE
            """).SingleOrDefaultAsync(ct);
    }

    public Task<bool> MatchesAsync(Guid recordId, IReadOnlyList<FormRecordConditionFilter> conditions, CancellationToken ct)
    {
        if (conditions.Count == 0) return Task.FromResult(true);
        var tenantId = tenant.RequiredTenantId;
        var record = context.Set<FormRecord>().AsNoTracking()
            .Where(row => row.TenantId == tenantId && row.Id == recordId);
        return FormRecordQueryFilters.FilterConditions(record, context, tenantId, conditions).AnyAsync(ct);
    }

    // «En duda» también frena a la siguiente: hasta que se resuelva no se sabe si su efecto quedó (lo mismo en ListReadyAsync y
    // en tenant.list_organizations_with_pending_form_actions).
    public Task<bool> HasUnfinishedPredecessorAsync(FormActionExecution execution, CancellationToken ct) =>
        Current().AnyAsync(action => action.RecordId == execution.RecordId && action.Event == execution.Event
            && action.RuleId == execution.RuleId && action.Position < execution.Position
            && (action.State == FormActionExecutionState.Pending || action.State == FormActionExecutionState.InProgress
                || action.State == FormActionExecutionState.Uncertain), ct);

    public Task<bool> HasUnresolvedRecipientsAsync(Guid executionId, CancellationToken ct) =>
        FormActionRecipientQueryFilters.Unresolved(context, tenant.RequiredTenantId).AnyAsync(row => row.ExecutionId == executionId, ct);

    public Task<Guid?> FindNextAsync(FormActionExecution execution, CancellationToken ct) =>
        Current().Where(action => action.RecordId == execution.RecordId && action.Event == execution.Event
                && action.RuleId == execution.RuleId && action.Position == execution.Position + 1
                && action.State == FormActionExecutionState.Pending)
            .Select(action => (Guid?)action.Id).SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyList<FormActionReadyRow>> ListReadyAsync(DateTime? createdBeforeUtc, IReadOnlyCollection<FormRuleActionKind> supported,
        int limit, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var executions = Current();
        var records = context.Set<FormRecord>().AsNoTracking().Where(record => record.TenantId == tenantId
            && record.SupersededAtUtc == null && record.VoidedAtUtc == null);
        var kinds = supported.ToArray();
        var unresolved = FormActionRecipientQueryFilters.Unresolved(context, tenantId);
        var ready = executions.Where(action => (action.State == FormActionExecutionState.Pending
                || createdBeforeUtc == null && action.State == FormActionExecutionState.InProgress
                || action.StallNoticedAtUtc == null && (action.State == FormActionExecutionState.Failed
                    || action.State == FormActionExecutionState.Uncertain
                    || unresolved.Any(recipient => recipient.ExecutionId == action.Id)))
            && kinds.Contains(action.Kind) && records.Any(record => record.Id == action.RecordId)
            && !executions.Any(previous => previous.RecordId == action.RecordId && previous.Event == action.Event
                && previous.RuleId == action.RuleId && previous.Position < action.Position
                && (previous.State == FormActionExecutionState.Pending || previous.State == FormActionExecutionState.InProgress
                    || previous.State == FormActionExecutionState.Uncertain)));
        if (createdBeforeUtc is { } cutoffUtc)
            ready = ready.Where(action => action.CreatedAtUtc <= cutoffUtc);
        return await ready.OrderBy(action => action.CreatedAtUtc).ThenBy(action => action.Id)
            .Take(limit).Select(action => new FormActionReadyRow(action.Id,
                action.State == FormActionExecutionState.Done ? FormActionExecutionState.Failed : action.State)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Guid>> ListOrganizationsWithReadyActionsAsync(DateTime createdBeforeUtc, DateTime nowUtc,
        IReadOnlyCollection<FormRuleActionKind> supported, int limit, CancellationToken ct)
    {
        var kinds = supported.Select(kind => (short)kind).ToArray();
        return await context.Database.SqlQuery<Guid>(
            $"SELECT tenant.list_organizations_with_pending_form_actions({createdBeforeUtc}, {nowUtc}, {kinds}, {limit}) AS \"Value\"")
            .ToListAsync(ct);
    }

    private IQueryable<FormActionExecution> Current()
    {
        var tenantId = tenant.RequiredTenantId;
        return context.Set<FormActionExecution>().AsNoTracking().Where(row => row.TenantId == tenantId);
    }
}
