using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

internal sealed class FormEntryReader(ApplicationDbContext context, ITenantContext tenant) : IFormEntryReader
{
    private static readonly SortMap<EntryRow> Sort = new()
    {
        ["name"] = row => row.Name,
        [ListFormEntriesRequest.OwnCount] = row => row.OwnCount,
        [ListFormEntriesRequest.LastOwnNumber] = row => row.LastNumber,
        [ListFormEntriesRequest.LastOwnAtUtc] = row => row.LastAtUtc,
    };

    private static readonly SortDescriptor DefaultSort = new("name", Descending: false);

    public async Task<PagedResult<FormEntryListItemResponse>> ListAsync(Guid memberUserId, ListFormEntriesRequest request,
        CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var current = FormAvailabilityQueryFilters.OwnRecords(context, tenantId, memberUserId)
            .Where(record => record.VoidedAtUtc == null);
        var deactivated = request.Status == ListFormEntriesRequest.Deactivated;
        var forms = deactivated
            ? FormAvailabilityQueryFilters.DeactivatedWithOwnRecords(context, tenantId, memberUserId)
            : FormAvailabilityQueryFilters.Available(context, tenantId);
        if (request.FolderId is not null || request.WithoutFolder)
        {
            var allowedFormIds = FormFolderQueryFilters.FilterForms(
                context, tenantId, context.Set<FormDefinition>().AsNoTracking().Where(f => f.TenantId == tenantId),
                request.FolderId, request.WithoutFolder).Select(f => f.Id);
            forms = forms.Where(row => allowedFormIds.Contains(row.Form.Id));
        }
        var rows = from form in forms
                   from last in current.Where(record => record.DefinitionId == form.Form.Id)
                       .OrderByDescending(record => record.Number).Take(1).DefaultIfEmpty()
                   select new EntryRow
                   {
                       Id = form.Form.Id,
                       Name = form.Version.Name,
                       Prefix = form.Form.Prefix,
                       Audience = form.Version.Audience,
                       DeactivatedAtUtc = form.DeactivatedAtUtc,
                       OwnCount = current.Count(record => record.DefinitionId == form.Form.Id),
                       LastId = (Guid?)last.Id,
                       LastNumber = (int?)last.Number,
                       LastAtUtc = (DateTime?)last.SubmittedAtUtc,
                   };

        var page = await rows.ApplySearch(request.Search, row => row.Name)
            .ApplySort(SortDescriptor.Parse(request.Sort), Sort, DefaultSort, row => row.Id)
            .ToPagedResultAsync(request, ct);
        return page.WithItems(page.Items.Select(row => new FormEntryListItemResponse(
            row.Id, row.Name, row.DeactivatedAtUtc,
            row.DeactivatedAtUtc is null && row.Audience is FormAudience.Employees or FormAudience.Both,
            row.OwnCount, row.LastId is { } lastId
                ? new FormEntryLastOwnResponse(lastId, FormRecord.FormatDisplayNumber(row.Prefix, row.LastNumber!.Value), row.LastAtUtc!.Value)
                : null)).ToArray());
    }

    private sealed class EntryRow
    {
        public Guid Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public string Prefix { get; init; } = string.Empty;
        public FormAudience Audience { get; init; }
        public DateTime? DeactivatedAtUtc { get; init; }
        public int OwnCount { get; init; }
        public Guid? LastId { get; init; }
        public int? LastNumber { get; init; }
        public DateTime? LastAtUtc { get; init; }
    }
}
