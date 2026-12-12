using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

internal sealed class FormTemplateReader(ApplicationDbContext database, IUserDisplayNameReader names) : IFormTemplateReader
{
    private static readonly SortMap<TemplateProjection> Sort = new()
    {
        ["name"] = row => row.Name,
        ["category"] = row => row.CategoryName,
        ["state"] = row => row.State,
        ["usedByCount"] = row => row.UsedByCount,
        ["lastPublishedAtUtc"] = row => row.LastPublishedAtUtc,
    };

    private static readonly SortDescriptor DefaultSort = new("name", Descending: false);

    public async Task<PagedResult<FormTemplateListItemResponse>> ListAsync(FormTemplateListRequest request, CancellationToken ct)
    {
        var templates = Search(request.Search, request.CategoryId);
        if (Enum.TryParse<FormTemplateState>(request.State, ignoreCase: true, out var state))
            templates = templates.Where(template => template.State == state);
        var results =
            from template in templates
            join category in database.Set<FormTemplateCategory>().AsNoTracking() on template.CategoryId equals category.Id
            join usage in database.Set<FormTemplateUsage>().AsNoTracking() on template.Id equals usage.TemplateId into usages
            from usage in usages.DefaultIfEmpty()
            select new TemplateProjection
            {
                Id = template.Id,
                Name = template.Name,
                CategoryId = category.Id,
                CategoryName = category.Name,
                State = template.State,
                UsedByCount = usage == null ? 0 : usage.UsedByCount,
                LastPublishedAtUtc = template.LastPublishedAtUtc,
            };
        var page = await results.ApplySort(SortDescriptor.Parse(request.Sort), Sort, DefaultSort, row => row.Id)
            .ToPagedResultAsync(request, ct);
        return page.Map(row => new FormTemplateListItemResponse(row.Id, row.Name, new(row.CategoryId, row.CategoryName),
            row.State, row.UsedByCount, row.LastPublishedAtUtc));
    }

    public async Task<FormTemplateFilterCountsResponse> CountAsync(string? search, Guid? categoryId, CancellationToken ct)
    {
        var rows = await Search(search, categoryId).GroupBy(template => template.State)
            .Select(group => new { State = group.Key, Count = group.Count() }).ToListAsync(ct);
        var counts = rows.ToDictionary(row => row.State, row => row.Count);
        return new FormTemplateFilterCountsResponse(rows.Sum(row => row.Count), counts.GetValueOrDefault(FormTemplateState.Draft),
            counts.GetValueOrDefault(FormTemplateState.Published), counts.GetValueOrDefault(FormTemplateState.Retired));
    }

    public async Task<FormTemplateDetailResponse?> FindAsync(Guid id, CancellationToken ct)
    {
        var rows =
            from template in database.Set<FormTemplate>().AsNoTracking().Where(template => template.Id == id)
            join category in database.Set<FormTemplateCategory>().AsNoTracking() on template.CategoryId equals category.Id
            join version in database.Set<FormTemplateVersion>().AsNoTracking()
                on template.PublishedVersionId equals (Guid?)version.Id into versions
            from version in versions.DefaultIfEmpty()
            join usage in database.Set<FormTemplateUsage>().AsNoTracking() on template.Id equals usage.TemplateId into usages
            from usage in usages.DefaultIfEmpty()
            select new { Template = template, Category = category.Name, Published = version, Count = usage == null ? 0 : usage.UsedByCount };
        var row = await rows.SingleOrDefaultAsync(ct);
        if (row is null) return null;
        var value = row.Template;
        var people = await names.FindAsync(new[] { value.RetiredByUserId, row.Published?.PublishedByUserId }.OfType<Guid>().Distinct().ToArray(), ct);
        var published = row.Published is { } versionRow
            ? new FormTemplatePublishedResponse(versionRow.Number, versionRow.PublishedAtUtc, people.GetValueOrDefault(versionRow.PublishedByUserId) ?? "")
            : null;
        var retired = value.RetiredAtUtc is { } at && value.RetiredByUserId is { } by && value.RetirementReason is { } reason
            ? new FormTemplateRetiredResponse(at, people.GetValueOrDefault(by) ?? "", reason)
            : null;
        return new FormTemplateDetailResponse(id, value.State, new(value.CategoryId, row.Category), FormTemplateDraft.Read(value.Draft),
            value.HasUnpublishedChanges, published, retired, row.Count, value.Version)
        {
            LastPublishedAtUtc = value.LastPublishedAtUtc,
        };
    }

    public async Task<CursorResult<FormTemplateVersionResponse>?> ListVersionsAsync(Guid id, FormTemplateVersionListRequest request,
        CancellationToken ct)
    {
        if (!await database.Set<FormTemplate>().AnyAsync(template => template.Id == id, ct)) return null;
        var page = await database.Set<FormTemplateVersion>().AsNoTracking().Where(version => version.TemplateId == id)
            .ToCursorResultAsync(request, version => version.PublishedAtUtc, version => version.Id, ct);
        var people = await names.FindAsync([.. page.Items.Select(version => version.PublishedByUserId).Distinct()], ct);
        return new CursorResult<FormTemplateVersionResponse>([.. page.Items.Select(version => new FormTemplateVersionResponse(
            version.Number, version.PublishedAtUtc, people.GetValueOrDefault(version.PublishedByUserId) ?? "", version.Reason))],
            page.NextCursor, page.HasMore);
    }

    public Task<PagedResult<PlatformFormTemplateCategoryResponse>> ListCategoriesAsync(
        FormTemplateCategoryListRequest request, CancellationToken ct)
    {
        var templates = database.Set<FormTemplate>().AsNoTracking();
        return database.Set<FormTemplateCategory>().AsNoTracking().ApplySearch(request.Search, category => category.Name)
            .OrderBy(category => category.Position).ThenBy(category => category.Id)
            .Select(category => new PlatformFormTemplateCategoryResponse(category.Id, category.Name, category.Position,
                templates.Count(template => template.CategoryId == category.Id || template.PublishedCategoryId == category.Id), category.Version))
            .ToPagedResultAsync(request, ct);
    }

    private IQueryable<FormTemplate> Search(string? search, Guid? categoryId)
    {
        var templates = database.Set<FormTemplate>().AsNoTracking().ApplySearch(search, template => template.Name);
        return categoryId is { } filter ? templates.Where(template => template.CategoryId == filter) : templates;
    }

    private sealed class TemplateProjection
    {
        public Guid Id { get; init; }
        public string Name { get; init; } = "";
        public Guid CategoryId { get; init; }
        public string CategoryName { get; init; } = "";
        public FormTemplateState State { get; init; }
        public int UsedByCount { get; init; }
        public DateTime? LastPublishedAtUtc { get; init; }
    }
}
