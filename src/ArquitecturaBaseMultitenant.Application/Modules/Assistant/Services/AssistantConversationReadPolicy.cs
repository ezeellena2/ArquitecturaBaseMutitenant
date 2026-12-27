using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Aplica la privacidad de sujetos citados (cuentas globales e invitaciones sin cuenta) en las lecturas de conversaciones del
/// Asistente y centraliza las reglas del contexto de pantalla y sus fuentes «Ver…».
/// </summary>
internal sealed class AssistantConversationReadPolicy(IUserStatusReader users, IAssistantConversationReader conversations,
    IMemberReader members, AssistantScreenContextPolicy screenContext)
{
    internal bool IsContextWritesEnabled => screenContext.IsWritesEnabled;

    internal Result<string?> PrepareContext(Access access, AssistantMessageContextInput? input) =>
        screenContext.PrepareInput(access, input);

    internal Task<IReadOnlyList<AssistantMessageSourceResponse>?> ProjectSourcesAsync(Access access,
        IReadOnlyList<AssistantStoredSource>? stored, CultureInfo culture, CancellationToken ct) =>
        screenContext.ProjectSourcesAsync(access, stored, culture, ct);

    internal string? ScreenDisplayName(Access access, string screenKey, CultureInfo culture) =>
        screenContext.ScreenDisplayName(access, screenKey, culture);

    internal Task<Result<IReadOnlySet<Guid>>> InspectSubjectsAsync(Guid owner, bool isSaved, IReadOnlyCollection<Guid> subjects,
        CancellationToken ct) =>
        InspectAllSubjectsAsync(owner, Access.Consumer, isSaved, new AssistantConversationSubjectsRow([.. subjects], []), ct);

    internal async Task<Result<IReadOnlySet<Guid>>> InspectAllSubjectsAsync(Guid owner, Access access, bool isSaved,
        AssistantConversationSubjectsRow subjects, CancellationToken ct)
    {
        var memberIds = access == Access.Business
            ? subjects.MemberIds.Where(id => id != Guid.Empty).Distinct().ToArray()
            : [];
        var memberRows = memberIds.Length > 0
            ? (await members.ListSubjectStatesAsync(memberIds, ct)).ToDictionary(row => row.MemberId)
            : new Dictionary<Guid, MemberSubjectStateRow>();
        var linkedUserIds = memberRows.Values.Where(row => row.UserId is not null).Select(row => row.UserId!.Value);
        var ids = subjects.UserIds.Concat(linkedUserIds).Where(id => id != Guid.Empty).Append(owner).Distinct().ToArray();
        var states = await users.ListDeletionStatesAsync(ids, ct);
        if (states.IsFailure) return states.Error;

        var map = states.Value.ToDictionary(row => row.UserId, row => row.HasDeletionStarted);
        if (!map.TryGetValue(owner, out var ownerDeleted) || ownerDeleted)
            return AssistantErrors.ConversationNotFound;

        var deleted = subjects.UserIds
            .Where(id => id != Guid.Empty && (!map.TryGetValue(id, out var started) || started))
            .ToHashSet();
        foreach (var memberId in memberIds)
        {
            if (IsMemberGone(memberId, memberRows, map, out var deletedLinkedUser))
            {
                deleted.Add(memberId);
                if (deletedLinkedUser is { } uid) deleted.Add(uid);
            }
        }

        if (deleted.Count > 0 && !isSaved)
            return AssistantErrors.ConversationNotFound;
        return Result.Success<IReadOnlySet<Guid>>(deleted);
    }

    internal async Task<Result> CheckMemberSubjectsAsync(Access access, IReadOnlyCollection<Guid> memberIds, CancellationToken ct)
    {
        if (access != Access.Business || memberIds.Count == 0) return Result.Success();
        var distinct = memberIds.Where(id => id != Guid.Empty).Distinct().ToArray();
        if (distinct.Length == 0) return Result.Success();
        var memberRows = (await members.ListSubjectStatesAsync(distinct, ct)).ToDictionary(row => row.MemberId);
        var linkedUserIds = memberRows.Values.Where(row => row.UserId is not null).Select(row => row.UserId!.Value).Distinct().ToArray();
        var userMap = new Dictionary<Guid, bool>();
        if (linkedUserIds.Length > 0)
        {
            var states = await users.ListDeletionStatesAsync(linkedUserIds, ct);
            if (states.IsFailure) return states.Error;
            foreach (var row in states.Value) userMap[row.UserId] = row.HasDeletionStarted;
        }

        return distinct.Any(id => IsMemberGone(id, memberRows, userMap, out _))
            ? AssistantErrors.ConversationNotFound
            : Result.Success();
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

    internal async Task<Result<IReadOnlyList<AssistantConversationSummaryResponse>>> FilterDeletedListAsync(
        Guid ownerUserId, Access currentAccess, IReadOnlyList<AssistantConversationSummaryResponse> items, CancellationToken ct)
    {
        var ids = items.Where(item => item.Available).Select(item => item.Id).ToArray();
        if (ids.Length == 0) return Result.Success(items);
        var subjectsByConversation = await conversations.ListPageAllSubjectsAsync(ownerUserId, currentAccess, ids, ct);
        var distinctMembers = currentAccess == Access.Business
            ? subjectsByConversation.Values.SelectMany(row => row.MemberIds).Where(id => id != Guid.Empty).Distinct().ToArray()
            : [];
        var memberRows = distinctMembers.Length > 0
            ? (await members.ListSubjectStatesAsync(distinctMembers, ct)).ToDictionary(row => row.MemberId)
            : new Dictionary<Guid, MemberSubjectStateRow>();
        var distinctUsers = subjectsByConversation.Values.SelectMany(row => row.UserIds)
            .Concat(memberRows.Values.Where(row => row.UserId is not null).Select(row => row.UserId!.Value))
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToArray();
        if (distinctUsers.Length == 0 && distinctMembers.Length == 0) return Result.Success(items);

        var states = await users.ListDeletionStatesAsync(distinctUsers.Append(ownerUserId).Distinct().ToArray(), ct);
        if (states.IsFailure) return states.Error;
        var map = states.Value.ToDictionary(row => row.UserId, row => row.HasDeletionStarted);
        if (!map.TryGetValue(ownerUserId, out var ownerDeleted) || ownerDeleted)
            return AssistantErrors.ConversationNotFound;

        var updated = new List<AssistantConversationSummaryResponse>(items.Count);
        foreach (var item in items)
        {
            if (!item.Available || !subjectsByConversation.TryGetValue(item.Id, out var row) || row.IsEmpty)
            {
                updated.Add(item);
                continue;
            }

            var hasDeleted = row.UserIds.Any(id => !map.TryGetValue(id, out var started) || started)
                || (currentAccess == Access.Business && row.MemberIds.Any(id => IsMemberGone(id, memberRows, map, out _)));
            if (hasDeleted && !item.IsSaved) continue;
            updated.Add(hasDeleted ? item with { HasDeletedAccount = true } : item);
        }
        return Result.Success<IReadOnlyList<AssistantConversationSummaryResponse>>(updated);
    }

    internal async Task<Result<IReadOnlySet<Guid>>> InspectConversationAsync(Guid owner, Access currentAccess, Guid id, CancellationToken ct)
    {
        if (await conversations.FindByIdAsync(owner, currentAccess, id, ct) is not { } conversation)
            return AssistantErrors.ConversationNotFound;
        return await InspectAllSubjectsAsync(owner, currentAccess, conversation.IsSaved,
            await conversations.ListConversationAllSubjectsAsync(owner, currentAccess, id, ct), ct);
    }

    private static bool IsMemberGone(Guid memberId, Dictionary<Guid, MemberSubjectStateRow> rows,
        Dictionary<Guid, bool> userDeletionMap, out Guid? deletedLinkedUser)
    {
        deletedLinkedUser = null;
        if (!rows.TryGetValue(memberId, out var row)) return true;
        if (row.UserId is { } userId)
        {
            if (!userDeletionMap.TryGetValue(userId, out var started) || started)
            {
                deletedLinkedUser = userId;
                return true;
            }
            return false;
        }
        return row.Status == MemberStatus.Removed;
    }
}
