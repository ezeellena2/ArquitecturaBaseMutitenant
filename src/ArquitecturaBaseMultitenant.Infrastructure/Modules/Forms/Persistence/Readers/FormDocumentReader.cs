using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Identity;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using ArquitecturaBaseMultitenant.Infrastructure.StructuredData;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

/// <summary>Aplica el ámbito y el plazo de conservación a las filas y a las opciones de cada filtro de documentos.</summary>
internal sealed class FormDocumentReader(ApplicationDbContext context, ITenantContext tenant, UserDisplayNameReader accountNames,
    IEnumerable<IStructuredContactNameProjection> contactNames, IFormDocumentRetentionPolicy policy, TimeProvider clock) : IFormDocumentReader
{
    private static readonly SortMap<FormDocumentListRow> Sort = new()
    {
        ["formName"] = row => row.FormName,
        ["sender"] = row => row.SenderName,
        ["senderKind"] = row => row.SenderKind,
        ["receivedAtUtc"] = row => row.ReceivedAtUtc,
        ["state"] = row => row.State,
        ["company"] = row => row.CompanyName,
        ["record"] = row => new { row.RecordPrefix, row.RecordNumber },
        ["deleteAtUtc"] = row => row.DeleteAtUtc,
    };

    private static readonly SortDescriptor DefaultSort = new("receivedAtUtc", Descending: true);

    public async Task<PagedResult<FormDocumentListRow>> SearchAsync(FormDocumentQuery query, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var window = await WindowAsync(ct);
        var rows = Project(Filter(tenantId, query, window), tenantId, query.IncludeContactNames, window);
        return await rows.ApplySort(SortDescriptor.Parse(query.Request.Sort), Sort, DefaultSort, row => row.Id)
            .ToPagedResultAsync(query.Request, ct);
    }

    public async Task<FormDocumentFacetsResponse> CountAsync(FormDocumentQuery query, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var window = await WindowAsync(ct);
        var matching = Filter(tenantId, query, window);
        var states = await matching.GroupBy(document => document.State == FormDocumentState.Proposed
                && document.ExpiresAtUtc <= window.ProposalCutoff ? FormDocumentState.Discarded : document.State)
            .Select(group => new FormDocumentStateCountResponse(group.Key, group.Count())).ToListAsync(ct);

        // El total respeta todos los filtros. Cada selector conserva las demás opciones de su propia dimensión.
        var otherForms = query with { Request = query.Request with { Form = null, Forms = null } };
        var forms = Filter(tenantId, otherForms, window).GroupBy(document => document.DefinitionId)
            .Select(group => new { Id = group.Key, Count = group.Count() });
        var formCounts = from count in forms
                         join form in Forms(tenantId) on count.Id equals (Guid?)form.Id into labels
                         from form in labels.DefaultIfEmpty()
                         orderby count.Count descending, count.Id
                         select new FormDocumentFacetCountResponse(count.Id, form == null ? null : form.Name, count.Count);

        var otherCompanies = query with { Request = query.Request with { Companies = [] } };
        var companies = Filter(tenantId, otherCompanies, window).GroupBy(document => document.CompanyId)
            .Select(group => new { Id = group.Key, Count = group.Count() });
        var companyCounts = from count in companies
                            join company in Companies(tenantId) on count.Id equals (Guid?)company.Id into labels
                            from company in labels.DefaultIfEmpty()
                            orderby count.Count descending, count.Id
                            select new FormDocumentFacetCountResponse(count.Id, company == null ? null : company.Name, count.Count);

        return new FormDocumentFacetsResponse(states.Sum(state => state.Count), states,
            await formCounts.Take(PagedRequest.MaxPageSize).ToListAsync(ct),
            await companyCounts.Take(PagedRequest.MaxPageSize).ToListAsync(ct));
    }

    public async Task<PagedResult<FormDocumentSenderOptionResponse>> ListSendersAsync(FormDocumentSenderOptionsRequest request,
        bool includeContactNames, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var documents = (await WindowAsync(ct)).Retained(Documents(tenantId));
        var members = AccountNames(documents)
            .Select(account => new { account.Id, Kind = FormRespondentKind.Member, Label = account.Name });
        var contacts = from contact in ContactNames(tenantId, includeContactNames)
                       where documents.Any(document => document.SenderContactId == contact.Id)
                       select new { contact.Id, Kind = FormRespondentKind.Contact, Label = contact.Name };
        var page = await members.Concat(contacts).ApplySearch(request.Search, item => item.Label)
            .OrderBy(item => item.Label).ThenBy(item => item.Kind).ThenBy(item => item.Id)
            .ToPagedResultAsync(request, ct);
        return page.Map(item => new FormDocumentSenderOptionResponse(item.Id, item.Kind, item.Label));
    }

    private async Task<FormDocumentWindow> WindowAsync(CancellationToken ct) =>
        new(await policy.EffectiveDocumentLimitsAsync(ct), clock.GetUtcNow().UtcDateTime);

    public async Task<Guid?> FindFileIdAsync(Guid documentId, CancellationToken ct) =>
        await (await WindowAsync(ct)).Retained(Documents(tenant.RequiredTenantId))
        .Where(document => document.Id == documentId).Select(document => (Guid?)document.FileId).SingleOrDefaultAsync(ct);

    public Task<FormDocumentPendingRow?> CountPendingAsync(DateTime storedExpiryAfterUtc, CancellationToken ct) =>
        Documents(tenant.RequiredTenantId).Where(document => document.State == FormDocumentState.Proposed
                && document.ExpiresAtUtc > storedExpiryAfterUtc)
            .GroupBy(_ => 1).Select(group => new FormDocumentPendingRow(group.Count(), group.Max(row => row.LastChangedAtUtc)))
            .SingleOrDefaultAsync(ct);

    public async Task<FormDocumentPendingRow?> FindSimilarAsync(int minimum, DateTime storedDeleteAfterUtc, CancellationToken ct)
    {
        var rows = Documents(tenant.RequiredTenantId).Where(document => document.State == FormDocumentState.Unclassified
            && document.SimilarityKey != null && document.DeleteAtUtc > storedDeleteAfterUtc);
        var mostRecent = await rows.GroupBy(document => document.SimilarityKey)
            .Where(group => group.Count() >= minimum)
            .OrderByDescending(group => group.Max(row => row.LastChangedAtUtc)).ThenBy(group => group.Key)
            .Select(group => new { Key = group.Key, Count = group.Count(), LastChangedAtUtc = group.Max(row => row.LastChangedAtUtc) })
            .FirstOrDefaultAsync(ct);
        if (mostRecent is null) return null;
        var documentId = await rows.Where(row => row.SimilarityKey == mostRecent.Key)
            .OrderByDescending(row => row.LastChangedAtUtc).ThenBy(row => row.Id)
            .Select(row => (Guid?)row.Id).FirstOrDefaultAsync(ct);
        return documentId is null ? null : new(mostRecent.Count, mostRecent.LastChangedAtUtc, documentId);
    }

    public async Task<FormDocumentDetailRow?> FindAsync(Guid documentId, bool includeContactNames, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var window = await WindowAsync(ct);
        var documents = window.Retained(Documents(tenantId)).Where(document => document.Id == documentId);
        var rows = Project(documents, tenantId, includeContactNames, window);
        var versions = context.Set<FormVersion>().AsNoTracking().Where(version => version.TenantId == tenantId);
        var query = from row in rows
                    join document in documents on row.Id equals document.Id
                    join file in AvailableFiles(tenantId) on document.FileId equals file.Id
                    join version in versions on document.VersionId equals (Guid?)version.Id into published
                    from version in published.DefaultIfEmpty()
                    select new
                    {
                        Row = row,
                        document.DefinitionId,
                        Version = version,
                        document.Proposed,
                        document.CandidateDefinitionIds,
                        document.DuplicateOfId,
                        file.ByteLength
                    };
        var detail = await query.SingleOrDefaultAsync(ct);
        if (detail is null) return null;

        var candidates = await FindCandidatesAsync(tenantId, detail.CandidateDefinitionIds ?? [], ct);
        var duplicate = detail.DuplicateOfId is { } previous
            ? await FindDuplicateRecordAsync(tenantId, previous, ct) : null;
        return new(detail.Row, detail.DefinitionId, detail.Version, detail.Proposed, candidates, duplicate, detail.ByteLength);
    }

    private async Task<IReadOnlyList<FormDocumentReferenceResponse>> FindCandidatesAsync(Guid tenantId, Guid[] ids,
        CancellationToken ct) => ids.Length == 0 ? [] : await Forms(tenantId)
            .Where(form => ids.Contains(form.Id) && context.Set<FormDefinitionState>().Any(state => state.TenantId == tenantId
                && state.DefinitionId == form.Id && state.ActiveVersionId != null && state.DeactivatedAtUtc == null))
            .OrderBy(form => form.Name).ThenBy(form => form.Id)
            .Select(form => new FormDocumentReferenceResponse(form.Id, form.Name)).ToArrayAsync(ct);

    private async Task<FormDocumentRecordResponse?> FindDuplicateRecordAsync(Guid tenantId, Guid documentId, CancellationToken ct)
    {
        var records = context.Set<FormRecord>().AsNoTracking().Where(record => record.TenantId == tenantId);
        var hit = await (from document in context.Set<FormDocument>().AsNoTracking()
                         where document.TenantId == tenantId && document.Id == documentId
                         join record in records on document.RecordId equals (Guid?)record.Id
                         join form in Forms(tenantId) on record.DefinitionId equals form.Id
                         select new { record.DefinitionId, record.Id, form.Prefix, record.Number, record.SubmittedAtUtc })
            .SingleOrDefaultAsync(ct);
        return hit is null ? null : new(hit.DefinitionId, hit.Id, FormRecord.FormatDisplayNumber(hit.Prefix, hit.Number), hit.SubmittedAtUtc);
    }

    private IQueryable<FormDocument> Filter(Guid tenantId, FormDocumentQuery query, FormDocumentWindow window)
    {
        var request = query.Request;
        var rows = window.Retained(Documents(tenantId));
        if (request.Form is { } form) rows = rows.Where(row => row.DefinitionId == form);
        if (request.Forms is { Count: > 0 } selection)
        {
            var ids = selection.Distinct().ToArray();
            rows = rows.Where(row => row.DefinitionId.HasValue && ids.Contains(row.DefinitionId.Value));
        }
        if (request.SenderKind is { } kind)
        {
            var inbox = kind == FormRespondentKind.Member ? FormDocumentInbox.Internal : FormDocumentInbox.Customers;
            rows = rows.Where(row => row.Inbox == inbox);
        }
        if (query.ReceivedFromUtc is { } from) rows = rows.Where(row => row.ReceivedAtUtc >= from);
        if (query.ReceivedUntilUtc is { } until) rows = rows.Where(row => row.ReceivedAtUtc < until);
        if (request.States.Count != 0) rows = rows.Where(row => request.States.Contains(row.State == FormDocumentState.Proposed
            && row.ExpiresAtUtc <= window.ProposalCutoff ? FormDocumentState.Discarded : row.State));
        if (request.Senders.Count != 0)
            rows = rows.Where(row => row.SenderUserId != null && query.SenderMembers.Contains(row.SenderUserId.Value)
                || row.SenderContactId != null && query.SenderContacts.Contains(row.SenderContactId.Value));
        if (request.Companies.Count != 0)
            rows = rows.Where(row => row.CompanyId != null && query.CompanyIds.Contains(row.CompanyId.Value)
                || row.CompanyId == null && query.IncludeOrganization);
        return rows.ApplySearch(request.Search, row => row.SearchText);
    }

    private IQueryable<FormDocumentListRow> Project(IQueryable<FormDocument> documents, Guid tenantId, bool includeContactNames, FormDocumentWindow window) =>
        from document in documents
        join file in AvailableFiles(tenantId) on document.FileId equals file.Id
        join form in Forms(tenantId) on document.DefinitionId equals (Guid?)form.Id into formRows
        from form in formRows.DefaultIfEmpty()
        join company in Companies(tenantId) on document.CompanyId equals (Guid?)company.Id into companyRows
        from company in companyRows.DefaultIfEmpty()
        join account in AccountNames(documents) on document.SenderUserId equals (Guid?)account.Id into accountRows
        from account in accountRows.DefaultIfEmpty()
        join contact in ContactNames(tenantId, includeContactNames) on document.SenderContactId equals (Guid?)contact.Id into contactRows
        from contact in contactRows.DefaultIfEmpty()
        join record in context.Set<FormRecord>().AsNoTracking().Where(record => record.TenantId == tenantId)
            on document.RecordId equals (Guid?)record.Id into recordRows
        from record in recordRows.DefaultIfEmpty()
        let expired = document.State == FormDocumentState.Proposed && document.ExpiresAtUtc <= window.ProposalCutoff
        select new FormDocumentListRow
        {
            Id = document.Id,
            FileName = file.FileName,
            MediaType = file.MediaType,
            FormName = form == null ? null : form.Name,
            SenderKind = document.Inbox == FormDocumentInbox.Internal ? FormRespondentKind.Member : FormRespondentKind.Contact,
            SenderId = document.SenderUserId ?? document.SenderContactId,
            SenderName = account.Name ?? contact.Name,
            ReceivedAtUtc = document.ReceivedAtUtc,
            State = expired ? FormDocumentState.Discarded : document.State,
            RecordId = record == null ? null : record.Id,
            RecordDefinitionId = record == null ? null : record.DefinitionId,
            RecordPrefix = form == null ? null : form.Prefix,
            RecordNumber = record == null ? null : record.Number,
            RecordSubmittedAtUtc = record == null ? null : record.SubmittedAtUtc,
            CompanyId = document.CompanyId,
            CompanyName = company == null ? null : company.Name,
            Inbox = document.Inbox,
            UnreadReason = document.UnreadReason,
            DiscardReason = expired ? FormDocumentDiscardReason.Expired : document.DiscardReason,
            DiscardedExpiryDays = expired ? window.Limits.ProposedExpiryDays : document.DiscardedExpiryDays,
            Proposed = document.Proposed,
            ReviewedValues = document.ReviewedValues,
            ExpiresAtUtc = document.ExpiresAtUtc == null ? null : document.ExpiresAtUtc!.Value.AddDays(
                (document.DiscardedExpiryDays ?? window.Limits.ProposedExpiryDays) - FormDocumentLimits.Defaults.ProposedExpiryDays),
            DeleteAtUtc = expired ? document.ExpiresAtUtc!.Value.AddDays(window.ProposalShift + window.Limits.DiscardedRetentionDays)
                : document.DeleteAtUtc == null ? null : document.DeleteAtUtc!.Value.AddDays(window.DeleteShift),
            Version = document.Version,
        };

    private IQueryable<FormDocument> Documents(Guid tenantId)
    {
        var files = AvailableFiles(tenantId);
        return context.Set<FormDocument>().AsNoTracking()
            .Where(document => document.TenantId == tenantId && !document.IsSpreadsheetContainer
                && files.Any(file => file.Id == document.FileId));
    }

    private IQueryable<StoredFile> AvailableFiles(Guid tenantId) => context.Set<StoredFile>().AsNoTracking()
        .Where(file => file.TenantId == tenantId && file.ReleasedAtUtc == null);

    private IQueryable<FormDefinition> Forms(Guid tenantId) =>
        context.Set<FormDefinition>().AsNoTracking().Where(form => form.TenantId == tenantId);

    private IQueryable<Company> Companies(Guid tenantId) =>
        context.Set<Company>().AsNoTracking().Where(company => company.TenantId == tenantId);

    private IQueryable<UserDisplayNameRow> AccountNames(IQueryable<FormDocument> documents) => accountNames.Project(documents
        .Where(document => document.SenderUserId != null).Select(document => document.SenderUserId!.Value));

    private IQueryable<StructuredContactNameRow> ContactNames(Guid tenantId, bool include) =>
        include && contactNames.SingleOrDefault() is { } source
            ? source.Names(tenantId)
            : Documents(tenantId).Where(_ => false).Select(document => new StructuredContactNameRow { Id = document.Id, Name = string.Empty });

}
