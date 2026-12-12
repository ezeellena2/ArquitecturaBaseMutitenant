using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

internal sealed class FormTemplateLibraryReader(ApplicationDbContext context, ITenantContext tenant) : IFormTemplateLibraryReader
{
    public async Task<PagedResult<FormLibraryItemResponse>> ListAsync(FormLibraryListRequest request, CancellationToken ct)
    {
        var templates = PublishedTemplates();
        if (request.CategoryId is { } categoryId) templates = templates.Where(row => row.Category.Id == categoryId);
        var summaries = from row in templates.ApplySearch(request.Search, item => item.Version.Name)
                        join excerpt in Summaries() on row.Version.Id equals excerpt.VersionId
                        orderby row.Category.Position, row.Version.Name, row.Version.TemplateId
                        select new
                        {
                            Id = row.Version.TemplateId,
                            row.Version.Name,
                            Category = new FormTemplateCategoryLabel(row.Category.Id, row.Category.Name),
                            excerpt.Description,
                            excerpt.Audience,
                            excerpt.QuestionsCount,
                            excerpt.CatalogsCount,
                        };
        var page = await summaries.ToPagedResultAsync(request, ct);
        var uses = page.Items.Count == 0 ? [] : await ReadUsesAsync([.. page.Items.Select(row => row.Id)], ct);
        return page.Map(row => new FormLibraryItemResponse(row.Id, row.Name, row.Description, row.Category,
            Enum.Parse<FormAudience>(row.Audience), row.QuestionsCount, row.CatalogsCount, uses.GetValueOrDefault(row.Id)));
    }

    public Task<PagedResult<FormLibraryCategoryResponse>> ListCategoriesAsync(FormLibraryCategoryRequest request, CancellationToken ct)
    {
        var published = PublishedTemplates();
        return context.Set<FormTemplateCategory>().AsNoTracking()
            .Where(category => published.Any(row => row.Category.Id == category.Id))
            .ApplySearch(request.Search, category => category.Name)
            .OrderBy(category => category.Position).ThenBy(category => category.Id)
            .Select(category => new FormLibraryCategoryResponse(category.Id, category.Name, category.Position))
            .ToPagedResultAsync(request, ct);
    }

    public async Task<FormPublishedTemplateRow?> FindAsync(Guid templateId, CancellationToken ct)
    {
        var row = await Project(PublishedTemplates().Where(item => item.Version.TemplateId == templateId)).SingleOrDefaultAsync(ct);
        if (row is null) return null;
        var usage = await ReadUsesAsync([templateId], ct);
        return row with { UsedIn = usage.GetValueOrDefault(templateId) };
    }

    private IQueryable<PublishedVersion> PublishedTemplates() =>
        from template in context.Set<FormTemplate>().AsNoTracking()
        where template.State == FormTemplateState.Published
        join version in context.Set<FormTemplateVersion>().AsNoTracking()
            on new { TemplateId = template.Id, Id = template.PublishedVersionId }
            equals new { version.TemplateId, Id = (Guid?)version.Id }
        join category in context.Set<FormTemplateCategory>().AsNoTracking()
            on (template.PublishedCategoryId ?? template.CategoryId) equals category.Id
        select new PublishedVersion { Version = version, Category = category };

    private static IQueryable<FormPublishedTemplateRow> Project(IQueryable<PublishedVersion> templates) =>
        templates.Select(row => new FormPublishedTemplateRow(row.Version.TemplateId, row.Version.Number, row.Version.Name,
            row.Version.Snapshot, new FormTemplateCategoryLabel(row.Category.Id, row.Category.Name), null));

    // El listado devuelve el resumen, aunque el paquete sellado guarde miles de opciones de catálogo.
    private IQueryable<TemplateSummaryProjection> Summaries() => context.Database.SqlQuery<TemplateSummaryProjection>($"""
        SELECT v."Id" AS "VersionId", v."Snapshot" ->> 'description' AS "Description",
            v."Snapshot" ->> 'audience' AS "Audience",
            jsonb_array_length(v."Snapshot" -> 'questions') AS "QuestionsCount",
            jsonb_array_length(v."Snapshot" -> 'catalogs') AS "CatalogsCount"
        FROM platform."FormTemplateVersions" v
        """);

    private Task<Dictionary<Guid, FormTemplateUseResponse>> ReadUsesAsync(Guid[] templateIds, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return (from form in context.Set<FormDefinition>().AsNoTracking()
                where form.TenantId == tenantId && !form.IsDeleted && form.SourceTemplateId != null && templateIds.Contains(form.SourceTemplateId.Value)
                group form by form.SourceTemplateId!.Value into copies
                select new
                {
                    TemplateId = copies.Key,
                    Count = copies.Count(),
                    Latest = copies.OrderByDescending(form => form.CreatedAtUtc).ThenByDescending(form => form.Id)
                        .Select(form => new { form.Id, form.Name }).First(),
                }).ToDictionaryAsync(row => row.TemplateId, row => new FormTemplateUseResponse(row.Latest.Id, row.Latest.Name, row.Count), ct);
    }

    private sealed class PublishedVersion
    {
        public required FormTemplateVersion Version { get; init; }
        public required FormTemplateCategory Category { get; init; }
    }

    private sealed record TemplateSummaryProjection(Guid VersionId, string? Description, string Audience, int QuestionsCount, int CatalogsCount);
}
