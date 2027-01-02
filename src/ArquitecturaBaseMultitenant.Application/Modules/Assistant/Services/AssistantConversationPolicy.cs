using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// La puerta de una conversación: si quien pregunta puede usar el Asistente, si sigue pudiendo ver lo que la respuesta consultó y si lo
/// que la conversación nombra todavía se puede mostrar.
/// </summary>
internal sealed class AssistantConversationPolicy(AssistantNoticePolicy notices, AssistantToolResolver tools,
    IProfileService profiles, ICurrentUser user, AssistantAccessPolicy access, ICompanyReader companies,
    IAssistantConversationReader conversations, AssistantConversationReadPolicy reads)
{
    /// <summary>La pregunta que llegó por un canal sigue permitida en ese chat. Una de la app pasa siempre.</summary>
    internal async Task<bool> IsChannelCurrentAsync(AssistantTurnWork work, CancellationToken ct) =>
        work.Channel is null || await reads.IsChannelCurrentAsync(work, ct);

    internal Task<Result> AuthorizeAsync(CancellationToken ct) => notices.CheckAcceptedAsync(notices.CurrentVersion, ct);

    /// <summary>
    /// La puerta del Asistente y, en la misma decisión de acceso, que quien pregunta siga pudiendo ver lo que la respuesta ya
    /// consultó. Sin nada consultado cuesta lo mismo que la puerta sola.
    /// </summary>
    internal async Task<Result> AuthorizeAsync(IReadOnlyCollection<AssistantReadRequirement> consulted, CancellationToken ct)
    {
        if (consulted.Count == 0 || user.UserId is not { } owner) return await AuthorizeAsync(ct);
        using var decision = access.BeginAuthorization(owner);
        var allowed = await AuthorizeAsync(ct);
        return allowed.IsFailure || await access.StillMeetsAsync(consulted, ct) ? allowed : AssistantErrors.TurnAccessRevoked;
    }

    internal Task<Guid[]> ListConversationSubjectsAsync(Guid owner, Access currentAccess, Guid id, CancellationToken ct) =>
        conversations.ListConversationSubjectsAsync(owner, currentAccess, id, ct);

    internal Task<AssistantConversationSubjectsRow> ListConversationAllSubjectsAsync(Guid owner, Access currentAccess, Guid id, CancellationToken ct) =>
        conversations.ListConversationAllSubjectsAsync(owner, currentAccess, id, ct);

    internal Task<Result<AssistantConversationPrivacy>> InspectAllSubjectsAsync(
        Guid ownerUserId, Access currentAccess, bool isSaved, AssistantConversationSubjectsRow subjects, CancellationToken ct) =>
        reads.InspectAllSubjectsAsync(ownerUserId, currentAccess, isSaved, subjects, ct);

    internal Task<Result> CheckMemberSubjectsAsync(Access currentAccess, IReadOnlyCollection<Guid> memberIds, CancellationToken ct) =>
        reads is null ? Task.FromResult(Result.Success()) : reads.CheckMemberSubjectsAsync(currentAccess, memberIds, ct);

    internal Result<string?> PrepareContext(Access currentAccess, AssistantMessageContextInput? input) =>
        reads is null ? Result.Success<string?>(null) : reads.PrepareContext(currentAccess, input);

    internal string? ScreenDisplayName(Access currentAccess, string screenKey, CultureInfo culture) =>
        reads?.ScreenDisplayName(currentAccess, screenKey, culture);

    internal async Task<AssistantMessageResponse> ProjectReplySourcesAsync(Access currentAccess, AssistantMessageResponse message,
        CultureInfo culture, CancellationToken ct)
    {
        if (reads is null || message.StoredSources is not { Count: > 0 } stored) return message;
        var sources = await reads.ProjectSourcesAsync(currentAccess, stored, culture, ct);
        return message with { Sources = sources, StoredSources = null };
    }

    /// <summary>
    /// KAN-51: la misma regla para lo que cuelga de una conversación por su id (un adjunto, una valoración): sin ella, o sin
    /// guardar con una cuenta citada que empezó la baja, no existe; guardada, devuelve a quién ya no se puede nombrar.
    /// </summary>
    internal Task<Result<AssistantConversationPrivacy>> InspectConversationAsync(Guid ownerUserId, Access currentAccess, Guid id,
        CancellationToken ct) => reads.InspectConversationAsync(ownerUserId, currentAccess, id, ct);

    internal Task<Result<IReadOnlyList<AssistantConversationSummaryResponse>>> FilterDeletedListAsync(
        Guid ownerUserId, Access currentAccess, IReadOnlyList<AssistantConversationSummaryResponse> items, CancellationToken ct) =>
        reads.FilterDeletedListAsync(ownerUserId, currentAccess, items, ct);

    internal async Task<Result> AuthorizeQuickAsync(string key, IReadOnlyList<AssistantLinkResponse> links, CancellationToken ct)
    {
        var allowed = await AuthorizeAsync(ct);
        if (allowed.IsFailure) return allowed;
        var query = AssistantQuickCatalog.All.SingleOrDefault(row => row.Key == key && row.Access == user.Access);
        if (query is null || !await tools.IsAvailableAsync(query.ToolKey, ct)) return AssistantErrors.QuickQueryNotAvailable;
        return await AuthorizeLinksAsync(links, ct);
    }

    internal async Task<Result> AuthorizeLinksAsync(IReadOnlyList<AssistantLinkResponse> links, CancellationToken ct)
    {
        var allowed = await ReadAvailableLinksAsync(links, requireAll: true, ct);
        return allowed.IsFailure ? allowed.Error : Result.Success();
    }

    internal async Task<Result<IReadOnlyList<AssistantMessageResponse>>> FilterHistoryLinksAsync(
        IReadOnlyList<AssistantMessageResponse> messages, CancellationToken ct)
    {
        var allowed = await ReadAvailableLinksAsync(messages.SelectMany(message => message.Links).ToArray(), requireAll: false, ct);
        if (allowed.IsFailure) return allowed.Error;
        var available = new HashSet<AssistantLinkResponse>(allowed.Value, ReferenceEqualityComparer.Instance);
        var currentAccess = user.Access;
        var culture = CultureInfo.CurrentUICulture;
        var projected = new List<AssistantMessageResponse>(messages.Count);
        var validChoices = await AvailableChoicesAsync(messages, ct);
        foreach (var message in messages)
        {
            var next = message with
            {
                Links = message.Links.Where(available.Contains).ToArray(),
                Choices = validChoices.GetValueOrDefault(message.Id),
            };
            if (currentAccess is { } active && next.StoredSources is { Count: > 0 })
                next = await ProjectReplySourcesAsync(active, next, culture, ct);
            projected.Add(next);
        }
        return Result.Success<IReadOnlyList<AssistantMessageResponse>>(projected);
    }

    // Una lectura de nombres por tipo de consulta. Los permisos se evalúan por mensaje antes y después
    // de la lectura para que una pregunta anterior no oculte las opciones de una pregunta posterior.
    private async Task<Dictionary<Guid, AssistantMessageChoiceResponse[]>> AvailableChoicesAsync(
        IReadOnlyList<AssistantMessageResponse> messages, CancellationToken ct)
    {
        var result = new Dictionary<Guid, AssistantMessageChoiceResponse[]>();
        if (user.Access != Access.Business || user.UserId is not { } owner) return result;
        var groups = messages.Where(row => row.Choices is { Count: > 0 } && row.ChoiceQuery is not null)
            .GroupBy(row => row.ChoiceQuery!, StringComparer.Ordinal);
        foreach (var group in groups)
        {
            if (tools.CompanyQuery(group.Key) is not { } tool || !await tool.IsAvailableAsync(ct)
                || await access.ForBusinessDiscoveryAsync(ct) is not { } before || user.UserId != owner) continue;
            var ids = new HashSet<Guid>();
            var candidates = new List<(AssistantMessageResponse Message, AssistantReadRequirement Requirement)>();
            foreach (var message in group)
            {
                if (ForChoices(tool, message.Choices!) is not { CompanyIds: { } offered } requirement
                    || !Meets(before, requirement)) continue;
                candidates.Add((message, requirement));
                ids.UnionWith(offered);
            }
            if (ids.Count == 0) continue;
            var active = await companies.ListActiveChoicesAsync(ids, ids.Count, ct);
            if (!await tool.IsAvailableAsync(ct) || await access.ForBusinessDiscoveryAsync(ct) is not { } current
                || current.TenantId != before.TenantId || user.UserId != owner) continue;
            var names = active.ToDictionary(row => row.Id.ToString("D"), row => row.Name, StringComparer.Ordinal);
            foreach (var (message, requirement) in candidates)
            {
                if (!Meets(current, requirement) || !message.Choices!.All(choice => names.ContainsKey(choice.Id))) continue;
                var choices = message.Choices!.Select(choice => choice with { Label = names[choice.Id] }).ToArray();
                result[message.Id] = AssistantMessageContextStorage.Distinguish(choices);
            }
        }
        return result;

        static AssistantReadRequirement? ForChoices(AssistantCapabilityTool tool, IReadOnlyList<AssistantMessageChoiceResponse> choices)
        {
            var ids = new HashSet<Guid>();
            foreach (var choice in choices)
                if (!Guid.TryParseExact(choice.Id, "D", out var id) || !ids.Add(id)) return null;
            return AssistantReadRequirement.Of(tool.Capability, ids);
        }

        static bool Meets(BusinessPermissions granted, AssistantReadRequirement requirement) =>
            requirement.IsMet(permission => AssistantAccessPolicy.HoldsIn(granted, permission, requirement.CompanyIds));
    }

    private async Task<Result<IReadOnlyList<AssistantLinkResponse>>> ReadAvailableLinksAsync(
        IReadOnlyList<AssistantLinkResponse> links, bool requireAll, CancellationToken ct)
    {
        var available = new List<AssistantLinkResponse>();
        foreach (var link in links)
        {
            if (await IsAvailableLinkAsync(link, ct)) available.Add(link);
            else if (requireAll) return AssistantErrors.QuickQueryNotAvailable;
        }
        if (!available.Any(link => link.RouteKey == AssistantRouteKey.PersonalOrganizations))
            return Result.Success<IReadOnlyList<AssistantLinkResponse>>(available);

        var profile = await profiles.GetAsync(ct);
        if (profile.IsFailure) return profile.Error;
        var own = profile.Value.Organizations.Where(row => row.IsSelectable).Select(row => row.Id).ToHashSet();
        var filtered = available.Where(link => link.RouteKey != AssistantRouteKey.PersonalOrganizations
            || link.Parameters.TenantId is { } id && own.Contains(id)).ToArray();
        if (requireAll && filtered.Length != available.Count) return AssistantErrors.QuickQueryNotAvailable;
        return Result.Success<IReadOnlyList<AssistantLinkResponse>>(filtered);
    }

    private async Task<bool> IsAvailableLinkAsync(AssistantLinkResponse link, CancellationToken ct)
    {
        var rule = link.RouteKey switch
        {
            AssistantRouteKey.BusinessUsers => (Access.Business, Permissions.Users.Read),
            AssistantRouteKey.BusinessRoles => (Access.Business, Permissions.Roles.Read),
            AssistantRouteKey.BusinessCompanies => (Access.Business, Permissions.Companies.Read),
            AssistantRouteKey.BusinessAudit => (Access.Business, Permissions.Audit.Read),
            AssistantRouteKey.BusinessHome => (Access.Business, (string?)null),
            AssistantRouteKey.BusinessFormCatalogs => (Access.Business, Permissions.Forms.CatalogsRead),
            AssistantRouteKey.BusinessFormPersonData => (Access.Business, Permissions.Forms.PersonDataManage),
            AssistantRouteKey.BusinessForms => (Access.Business, Permissions.Forms.Read),
            AssistantRouteKey.BusinessFormSettings => (Access.Business, Permissions.Forms.Read),
            AssistantRouteKey.BusinessFormRecords or AssistantRouteKey.BusinessFormDocuments => (Access.Business, Permissions.Forms.RecordsRead),
            AssistantRouteKey.BusinessWhatsAppAgent or AssistantRouteKey.BusinessWhatsAppAttention
                or AssistantRouteKey.BusinessWhatsAppAgents or AssistantRouteKey.BusinessWhatsAppAgentDetails or AssistantRouteKey.BusinessWhatsAppTeams => (Access.Business, Permissions.WhatsApp.Manage),
            AssistantRouteKey.BusinessWhatsAppUnanswered => (Access.Business, Permissions.WhatsApp.Manage),
            AssistantRouteKey.BusinessFormMissing => (Access.Business, Permissions.Forms.Manage),
            AssistantRouteKey.PlatformOrganizations => (Access.Platform, PlatformPermissions.Tenants.Read),
            AssistantRouteKey.PlatformAccounts => (Access.Platform, PlatformPermissions.Accounts.Read),
            AssistantRouteKey.PlatformRecoveries => (Access.Platform, PlatformPermissions.Recoveries.Manage),
            AssistantRouteKey.PlatformAudit => (Access.Platform, PlatformPermissions.Audit.Read),
            AssistantRouteKey.PlatformAssistantUsage => (Access.Platform, PlatformPermissions.Assistant.Read),
            AssistantRouteKey.PersonalAccount or AssistantRouteKey.PersonalOrganizations => (Access.Consumer, (string?)null),
            _ => ((Access)(-1), (string?)null),
        };
        var module = link.RouteKey switch
        {
            AssistantRouteKey.BusinessFormSettings or AssistantRouteKey.BusinessFormRecords or AssistantRouteKey.BusinessFormDocuments => "forms",
            AssistantRouteKey.BusinessWhatsAppAgent or AssistantRouteKey.BusinessWhatsAppAttention
                or AssistantRouteKey.BusinessWhatsAppAgents or AssistantRouteKey.BusinessWhatsAppAgentDetails or AssistantRouteKey.BusinessWhatsAppTeams => "whatsapp",
            AssistantRouteKey.BusinessWhatsAppUnanswered => "whatsapp",
            AssistantRouteKey.BusinessFormMissing => "forms",
            _ => null,
        };
        if (!Enum.IsDefined(rule.Item1) || !await access.CanExecuteAsync(rule.Item1,
            rule.Item2 is { } permission ? [permission] : [], link.Parameters.CompanyId, ct, module)) return false;
        // Only PersonalOrganizations accepts an organization parameter. No link may impose an access context.
        if (link.Parameters.TenantId is not null && link.RouteKey != AssistantRouteKey.PersonalOrganizations) return false;
        if (link.Parameters.CompanyId is not { } companyId) return true;
        return rule.Item1 == Access.Business
            && await companies.FindByIdAsync(companyId, ct) is { Status: CompanyStatus.Active };
    }
}
