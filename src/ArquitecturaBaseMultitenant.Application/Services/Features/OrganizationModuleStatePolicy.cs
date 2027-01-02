using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Services.Features;

/// <summary>Una sola regla para la vigencia conjunta, la última interrupción y las acciones que permite cada estado.</summary>
internal static partial class OrganizationModuleStatePolicy
{
    internal static (bool On, DateOnly? EndsOn) Effective(FeatureDefinition module, IReadOnlyList<TenantFeatureRow> rows, DateTime nowUtc)
    {
        var on = TenantFeatureRow.IsModuleEnabled(rows, module.Key, module.DefaultEnabled, nowUtc);
        var end = rows.Where(row => row.Key == module.Key && row.IsEnabledAt(nowUtc))
            .OrderByDescending(row => row.ExpiresAtUtc is null).ThenByDescending(row => row.ExpiresAtUtc)
            .Select(row => row.ExpiresOn).FirstOrDefault();
        return (on, end);
    }

    internal static ModuleSource DescribeSource(TenantFeatureSource source) => source switch
    {
        TenantFeatureSource.Approved => ModuleSource.Request,
        TenantFeatureSource.Trial => ModuleSource.Courtesy,
        TenantFeatureSource.SelfTrial => ModuleSource.Trial,
        _ => ModuleSource.Platform,
    };

    internal static bool CanRequest(OrganizationModuleResponse row) => RequestError(row) is null;

    internal static Error? RequestError(OrganizationModuleResponse row)
    {
        if (!row.Offered || !row.AllowsRequest) return ModuleRequestErrors.NotAllowed;
        if (row.Request?.State == ModuleRequestState.Pending) return ModuleRequestErrors.AlreadyPending;
        if (row.State == OrganizationModuleState.On && row.EndsOn is null) return ModuleRequestErrors.AlreadyOn;
        return null;
    }

    private static OrganizationModuleState State(bool on, OrganizationModuleRequestResponse? request, DateTime? finishedAt) =>
        on ? OrganizationModuleState.On : request switch
        {
            { State: ModuleRequestState.Pending } => OrganizationModuleState.Requested,
            { State: ModuleRequestState.Rejected, DecidedAtUtc: { } decided } when finishedAt is null || decided > finishedAt =>
                OrganizationModuleState.Rejected,
            _ => OrganizationModuleState.Off,
        };

    internal static OrganizationModuleResponse? Describe(OrganizationModuleStateRow item, DateTime nowUtc,
        bool manage, Func<DateTime, string, DateOnly> localDate)
    {
        var (on, endsOn) = Effective(item.Module, item.Grants, nowUtc);
        var active = item.Grants.Where(row => row.IsEnabledAt(nowUtc)).ToArray();
        var last = on ? null : item.Grants.Where(row => row.EndedAtUtc is not null || row.ExpiresAtUtc <= nowUtc)
            .MaxBy(row => row.EndedAtUtc ?? row.ExpiresAtUtc);
        var finishedAt = last?.EndedAtUtc ?? last?.ExpiresAtUtc;
        if (!on && !item.Offered && item.Request is null && last is null) return null;

        var state = State(on, item.Request, finishedAt);
        var endedOn = last?.EndedAtUtc is { } manual ? localDate(manual, item.TimeZoneId)
            : last?.ExpiresOn ?? (finishedAt is { } end ? localDate(end.AddTicks(-1), item.TimeZoneId) : (DateOnly?)null);
        ModuleEndReason? endedBy = last is null ? null : last.EndedAtUtc is null ? ModuleEndReason.Date : ModuleEndReason.Platform;
        TenantFeatureRow[] visible = last is null ? active : [last];
        var sources = visible.Select(row => new ModuleSourceResponse(DescribeSource(row.Source), row.ExpiresOn))
            .Distinct().ToArray();
        var response = new OrganizationModuleResponse(item.Module.Key, item.Name, item.Description, item.WhenOff,
            item.Offered, state, !on || !item.Emergency, endsOn, endedOn, endedBy, sources, item.Request, [])
        {
            AllowsRequest = item.AllowsRequest,
            SelfTrial = item.Trial,
        };
        if (!manage) return response;
        if (item.Request?.State == ModuleRequestState.Pending) return response with { Can = ["cancelRequest"] };
        return CanRequest(response) ? response with { Can = ["request"] } : response;
    }
}
