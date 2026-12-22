using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>
/// Las plantillas con lo que Meta dice de ellas en las cuentas de los números vigentes del dueño (organización o Plataforma).
/// El estado se resume en la consulta: rechazada, pausada, aprobada en todas o pendiente.
/// </summary>
internal sealed class WhatsAppTemplateReader(ApplicationDbContext context, ITenantContext tenant) : IWhatsAppTemplateReader
{
    // Las columnas con un dato de la tabla de plantillas (264): la categoría y el estado por su circuito, y la actualización como
    // la muestra la fila (lo último entre el cambio de la plantilla y lo que dijo Meta).
    private static readonly SortMap<TemplateProjection> Sort = new()
    {
        ["name"] = row => row.Name,
        ["category"] = row => row.Category,
        ["status"] = row => row.Status,
        ["updatedAtUtc"] = row => row.ReviewedAtUtc != null && row.ReviewedAtUtc > row.ChangedAtUtc ? row.ReviewedAtUtc : row.ChangedAtUtc,
    };

    private static readonly SortDescriptor DefaultSort = new("name", Descending: false);

    public async Task<PagedResult<WhatsAppTemplateRow>> ListAsync(bool platform, WhatsAppTemplateListRequest request, CancellationToken ct)
    {
        var rows = Project(platform);
        if (request.Status is { } status) rows = rows.Where(row => row.Status == status);
        var page = await rows.ApplySearch(request.Search, row => row.Name)
            .ApplySort(SortDescriptor.Parse(request.Sort), Sort, DefaultSort, row => row.Id).ToPagedResultAsync(request, ct);
        return page.Map(Row);
    }

    public Task<int> CountAsync(bool platform, WhatsAppTemplateStatus? status, CancellationToken ct) =>
        Project(platform).CountAsync(row => status == null || row.Status == status, ct);

    public async Task<WhatsAppTemplateRow?> FindAsync(bool platform, Guid id, CancellationToken ct) =>
        await Project(platform).SingleOrDefaultAsync(row => row.Id == id, ct) is { } row ? Row(row) : null;

    public async Task<IReadOnlyList<WhatsAppTemplateRow>> ListOrganizationByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return [];
        var requested = ids.ToArray();
        return [.. (await Project(platform: false).Where(row => requested.Contains(row.Id)).ToArrayAsync(ct)).Select(Row)];
    }

    public async Task<PagedResult<WhatsAppTemplateRow>> ListApprovedAsync(bool platform, string? wabaId,
        IReadOnlyCollection<WhatsAppTemplateCategory> categories, bool unsubscribeButtonRequired, PagedRequest request, CancellationToken ct,
        bool includeDocumentHeaders = false)
    {
        var rows = Project(platform).Where(row => categories.Contains(row.Category));
        if (unsubscribeButtonRequired) rows = rows.Where(row => row.HasUnsubscribeButton);
        if (!includeDocumentHeaders) rows = rows.Where(row => row.HeaderFormat == null);
        if (wabaId is null) rows = rows.Where(row => row.Status == WhatsAppTemplateStatus.Approved);
        else
        {
            var approved = OwnedStates()
                .Where(state => state.WabaId == wabaId && state.Status == WhatsAppTemplateStatus.Approved);
            rows = rows.Where(row => approved.Any(state => state.MetaName == row.MetaName && state.MetaLanguage == row.MetaLanguage));
        }
        var page = await rows.ApplySearch(request.Search, row => row.Name).OrderBy(row => row.Name).ThenBy(row => row.Id).ToPagedResultAsync(request, ct);
        return page.Map(Row);
    }

    public Task<bool> IsApprovedInAsync(string wabaId, string metaName, string metaLanguage, CancellationToken ct) =>
        OwnedStates().AnyAsync(state => state.WabaId == wabaId && state.MetaName == metaName
            && state.MetaLanguage == metaLanguage && state.Status == WhatsAppTemplateStatus.Approved, ct);

    public Task<bool> HasOperationStateAsync(bool platform, string metaName, CancellationToken ct)
    {
        var accounts = Channels(platform).Select(channel => channel.WabaId);
        return context.Set<WhatsAppTemplateState>().AsNoTracking().AnyAsync(state => state.MetaName == metaName
            && (state.SourceTemplateId != null || state.OperationId != null || state.ReviewReason != null)
            && accounts.Contains(state.WabaId), ct);
    }

    public Task<bool> NameTakenAsync(bool platform, string metaName, CancellationToken ct) => platform
        ? context.Set<PlatformWhatsAppTemplate>().AsNoTracking().AnyAsync(value => value.MetaName == metaName, ct)
        : Organization().AnyAsync(value => value.MetaName == metaName, ct);

    public async Task<WhatsAppPlatformTemplateStates> ListPlatformStatesAsync(IReadOnlyCollection<string> metaNames, CancellationToken ct)
    {
        var connectedAtUtc = await Channels(platform: true).OrderBy(channel => channel.ConnectedAtUtc).Select(channel => (DateTime?)channel.ConnectedAtUtc)
            .FirstOrDefaultAsync(ct);
        var accounts = Channels(platform: true).Select(channel => channel.WabaId);
        var states = await context.Set<WhatsAppTemplateState>().AsNoTracking()
            .Where(state => accounts.Contains(state.WabaId) && !state.PendingDeletion && metaNames.Contains(state.MetaName))
            .OrderBy(state => state.MetaName).ThenBy(state => state.MetaLanguage).ThenBy(state => state.WabaId)
            .Select(state => new WhatsAppTemplateStateRow(state.MetaName, state.MetaLanguage, state.Status, state.Category, state.RejectionReason, state.UpdatedAtUtc))
            .ToArrayAsync(ct);
        return new WhatsAppPlatformTemplateStates(connectedAtUtc, states);
    }

    public async Task<IReadOnlyList<WhatsAppTemplateRow>> ListMissingInAccountAsync(string wabaId, CancellationToken ct)
    {
        var owned = OwnedStates().Where(state => state.WabaId == wabaId);
        var pendingDeletions = context.Set<WhatsAppTemplateState>().AsNoTracking()
            .Where(state => state.WabaId == wabaId && (state.PendingDeletion || state.OperationId != null
                || state.ReviewReason != null || state.SourceTemplateId != null));
        var rows = await Organization()
            .Where(template => !owned.Any(state => state.MetaName == template.MetaName && state.MetaLanguage == template.MetaLanguage)
                && !pendingDeletions.Any(state => state.MetaName == template.MetaName))
            .OrderBy(template => template.CreatedAtUtc).ThenBy(template => template.Id)
            .ToArrayAsync(ct);
        return [.. rows.Select(template => new WhatsAppTemplateRow(template.Id, template.Name, template.MetaName, template.Language,
            template.MetaLanguage, template.Category, template.SendsUnsubscribeButton, template.Body, [.. template.Variables],
            WhatsAppTemplateStatus.Pending, null, template.ModifiedAtUtc ?? template.CreatedAtUtc, template.Version)
        {
            HeaderFormat = template.HeaderFormat,
        })];
    }

    public async Task<IReadOnlyList<string>> ListPendingDeletionNamesAsync(string wabaId, CancellationToken ct) =>
        await context.Set<WhatsAppTemplateState>().AsNoTracking()
            .Where(state => state.WabaId == wabaId && state.PendingDeletion)
            .OrderBy(state => state.MetaName)
            .Select(state => state.MetaName)
            .Distinct()
            .ToArrayAsync(ct);

    private IQueryable<WhatsAppTemplateState> OwnedStates() =>
        context.Set<WhatsAppTemplateState>().AsNoTracking().Where(state => !state.IsUnowned && !state.PendingDeletion
            && (state.SourceTemplateId == null || state.SourceOrganizationId == tenant.TenantId
                && context.Set<WhatsAppChannel>().Any(channel => channel.Id == state.SourceChannelId && channel.WabaId == state.WabaId
                    && channel.OrganizationId == state.SourceOrganizationId && channel.Status != WhatsAppNumberStatus.Disconnected)));

    private IQueryable<TemplateProjection> Project(bool platform)
    {
        var channels = Channels(platform);
        var accounts = channels.Select(channel => channel.WabaId);
        var states = OwnedStates().Where(state => accounts.Contains(state.WabaId));
        return platform ? Project(context.Set<PlatformWhatsAppTemplate>().AsNoTracking(), channels, states)
            : Project(Organization(), channels, states);
    }

    private static IQueryable<TemplateProjection> Project<T>(IQueryable<T> templates, IQueryable<WhatsAppChannel> channels,
        IQueryable<WhatsAppTemplateState> states) where T : WhatsAppTemplateBase =>
        templates.Select(template => new TemplateProjection
        {
            Id = template.Id,
            Name = template.Name,
            MetaName = template.MetaName,
            Language = template.Language,
            MetaLanguage = template.MetaLanguage,
            Category = states.Where(state => state.MetaName == template.MetaName && state.MetaLanguage == template.MetaLanguage)
                .OrderBy(state => state.WabaId).Select(state => (WhatsAppTemplateCategory?)state.Category).FirstOrDefault() ?? template.Category,
            // Una fila de la versión anterior no lo sabe: vale la categoría con la que se creó, la que guardó (ADR 0060).
            HasUnsubscribeButton = template.HasUnsubscribeButton ?? template.Category == WhatsAppTemplateCategory.Marketing,
            HeaderFormat = template.HeaderFormat ?? states.Where(state => state.MetaName == template.MetaName
                    && state.MetaLanguage == template.MetaLanguage && state.HeaderFormat != null)
                .OrderBy(state => state.WabaId).Select(state => state.HeaderFormat).FirstOrDefault(),
            Body = template.Body,
            Variables = EF.Property<List<WhatsAppTemplateVariable>>(template, "_variables"),
            Status = states.Any(state => state.MetaName == template.MetaName && state.MetaLanguage == template.MetaLanguage
                    && state.Status == WhatsAppTemplateStatus.Rejected) ? WhatsAppTemplateStatus.Rejected
                : states.Any(state => state.MetaName == template.MetaName && state.MetaLanguage == template.MetaLanguage
                    && state.Status == WhatsAppTemplateStatus.Paused) ? WhatsAppTemplateStatus.Paused
                : channels.Any() && !channels.Any(channel => !states.Any(state => state.WabaId == channel.WabaId
                        && state.MetaName == template.MetaName && state.MetaLanguage == template.MetaLanguage
                        && state.Status == WhatsAppTemplateStatus.Approved)) ? WhatsAppTemplateStatus.Approved
                : WhatsAppTemplateStatus.Pending,
            RejectionReason = states.Where(state => state.MetaName == template.MetaName && state.MetaLanguage == template.MetaLanguage
                    && state.Status == WhatsAppTemplateStatus.Rejected).OrderBy(state => state.WabaId).Select(state => state.RejectionReason).FirstOrDefault(),
            ReviewedAtUtc = states.Where(state => state.MetaName == template.MetaName && state.MetaLanguage == template.MetaLanguage)
                .Max(state => (DateTime?)state.UpdatedAtUtc),
            ChangedAtUtc = template.ModifiedAtUtc ?? template.CreatedAtUtc,
            Version = template.Version,
        });

    private IQueryable<WhatsAppTemplate> Organization()
    {
        var tenantId = tenant.RequiredTenantId;
        return context.Set<WhatsAppTemplate>().AsNoTracking().Where(value => value.TenantId == tenantId);
    }

    private IQueryable<WhatsAppChannel> Channels(bool platform)
    {
        var active = context.Set<WhatsAppChannel>().AsNoTracking().Where(channel => channel.Status != WhatsAppNumberStatus.Disconnected);
        if (platform) return active.Where(channel => channel.OrganizationId == null);
        var tenantId = tenant.RequiredTenantId;
        return active.Where(channel => channel.OrganizationId == tenantId);
    }

    private static WhatsAppTemplateRow Row(TemplateProjection row) => new(row.Id, row.Name, row.MetaName, row.Language, row.MetaLanguage, row.Category,
        row.HasUnsubscribeButton, row.Body, [.. row.Variables], row.Status, row.RejectionReason,
        row.ReviewedAtUtc is { } reviewed && reviewed > row.ChangedAtUtc ? reviewed : row.ChangedAtUtc, row.Version)
    {
        HeaderFormat = row.HeaderFormat,
    };

    private sealed class TemplateProjection
    {
        public Guid Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public string MetaName { get; init; } = string.Empty;
        public string Language { get; init; } = string.Empty;
        public string MetaLanguage { get; init; } = string.Empty;
        public WhatsAppTemplateCategory Category { get; init; }
        public bool HasUnsubscribeButton { get; init; }
        public WhatsAppTemplateHeaderFormat? HeaderFormat { get; init; }
        public string Body { get; init; } = string.Empty;
        public List<WhatsAppTemplateVariable> Variables { get; init; } = [];
        public WhatsAppTemplateStatus Status { get; init; }
        public string? RejectionReason { get; init; }
        public DateTime? ReviewedAtUtc { get; init; }
        public DateTime ChangedAtUtc { get; init; }
        public uint Version { get; init; }
    }
}
