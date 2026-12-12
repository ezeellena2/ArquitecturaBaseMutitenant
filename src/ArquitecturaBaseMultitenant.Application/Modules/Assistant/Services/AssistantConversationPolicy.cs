using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantConversationPolicy(AssistantNoticePolicy notices, AssistantToolResolver tools,
    IProfileService profiles, ICurrentUser user, AssistantAccessPolicy access, ICompanyReader companies,
    IUserStatusReader users, IAssistantConversationReader conversations)
{
    internal Task<Result> AuthorizeAsync(CancellationToken ct) => notices.CheckAcceptedAsync(notices.CurrentVersion, ct);

    internal Task<Guid[]> ListConversationSubjectsAsync(Guid owner, Access currentAccess, Guid id, CancellationToken ct) =>
        conversations.ListConversationSubjectsAsync(owner, currentAccess, id, ct);

    internal async Task<Result<IReadOnlySet<Guid>>> InspectDeletedSubjectsAsync(
        Guid ownerUserId, bool isSaved, IReadOnlyCollection<Guid> subjects, CancellationToken ct)
    {
        var ids = subjects.Where(id => id != Guid.Empty).Append(ownerUserId).Distinct().ToArray();
        var states = await users.ListDeletionStatesAsync(ids, ct);
        if (states.IsFailure) return states.Error;
        return InspectDeletedSubjects(ownerUserId, isSaved, subjects, states.Value);
    }

    /// <summary>
    /// KAN-51: la regla de la lectura sobre estados ya leídos, o bloqueados por quien guarda. Sin el dueño, o sin guardar con
    /// una cuenta citada que empezó la baja, la conversación no existe; guardada, devuelve esas cuentas y queda de solo lectura.
    /// </summary>
    internal static Result<IReadOnlySet<Guid>> InspectDeletedSubjects(Guid ownerUserId, bool isSaved,
        IReadOnlyCollection<Guid> subjects, IReadOnlyList<UserDeletionStateRow> states)
    {
        var map = states.ToDictionary(row => row.UserId, row => row.HasDeletionStarted);
        if (!map.TryGetValue(ownerUserId, out var ownerDeleted) || ownerDeleted)
            return AssistantErrors.ConversationNotFound;
        var deletedSubjects = subjects
            .Where(id => id != Guid.Empty && (!map.TryGetValue(id, out var started) || started))
            .ToHashSet();
        if (deletedSubjects.Count > 0 && !isSaved)
            return AssistantErrors.ConversationNotFound;
        return Result.Success<IReadOnlySet<Guid>>(deletedSubjects);
    }

    /// <summary>
    /// KAN-51: la misma regla para lo que cuelga de una conversación por su id (un adjunto, una valoración): sin ella, o sin
    /// guardar con una cuenta citada que empezó la baja, no existe; guardada, devuelve esas cuentas.
    /// </summary>
    internal async Task<Result<IReadOnlySet<Guid>>> InspectConversationAsync(Guid ownerUserId, Access currentAccess, Guid id,
        CancellationToken ct)
    {
        if (await conversations.FindByIdAsync(ownerUserId, currentAccess, id, ct) is not { } conversation)
            return AssistantErrors.ConversationNotFound;
        return await InspectDeletedSubjectsAsync(ownerUserId, conversation.IsSaved,
            await conversations.ListConversationSubjectsAsync(ownerUserId, currentAccess, id, ct), ct);
    }

    internal async Task<Result<IReadOnlyList<AssistantConversationSummaryResponse>>> FilterDeletedListAsync(
        Guid ownerUserId, Access currentAccess, IReadOnlyList<AssistantConversationSummaryResponse> items, CancellationToken ct)
    {
        var ids = items.Where(item => item.Available).Select(item => item.Id).ToArray();
        if (ids.Length == 0) return Result.Success(items);
        var subjectsByConversation = await conversations.ListPageSubjectsAsync(ownerUserId, currentAccess, ids, ct);
        var distinctSubjects = items
            .Where(item => item.Available && subjectsByConversation.TryGetValue(item.Id, out var list) && list.Length > 0)
            .SelectMany(item => subjectsByConversation[item.Id])
            .Distinct()
            .ToArray();
        if (distinctSubjects.Length == 0) return Result.Success(items);
        var states = await users.ListDeletionStatesAsync(distinctSubjects.Append(ownerUserId).Distinct().ToArray(), ct);
        if (states.IsFailure) return states.Error;
        var map = states.Value.ToDictionary(row => row.UserId, row => row.HasDeletionStarted);
        if (!map.TryGetValue(ownerUserId, out var ownerDeleted) || ownerDeleted)
            return AssistantErrors.ConversationNotFound;
        var updated = new List<AssistantConversationSummaryResponse>(items.Count);
        foreach (var item in items)
        {
            if (!item.Available || !subjectsByConversation.TryGetValue(item.Id, out var list) || list.Length == 0)
            {
                updated.Add(item);
                continue;
            }
            var hasDeleted = list.Any(id => !map.TryGetValue(id, out var started) || started);
            if (hasDeleted && !item.IsSaved) continue;
            updated.Add(hasDeleted ? item with { HasDeletedAccount = true } : item);
        }
        return Result.Success<IReadOnlyList<AssistantConversationSummaryResponse>>(updated);
    }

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
        return Result.Success<IReadOnlyList<AssistantMessageResponse>>(messages.Select(message => message with
        {
            Links = message.Links.Where(available.Contains).ToArray(),
        }).ToArray());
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
            AssistantRouteKey.BusinessFormRecords => (Access.Business, Permissions.Forms.RecordsRead),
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
            AssistantRouteKey.BusinessFormSettings or AssistantRouteKey.BusinessFormRecords => "forms",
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
