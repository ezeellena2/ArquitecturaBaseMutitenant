using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantConversationReadPolicy(IUserStatusReader users, IAssistantConversationReader conversations)
{
    internal async Task<Result<IReadOnlySet<Guid>>> InspectSubjectsAsync(Guid owner, bool isSaved, IReadOnlyCollection<Guid> subjects,
        CancellationToken ct)
    {
        var ids = subjects.Where(id => id != Guid.Empty).Append(owner).Distinct().ToArray();
        var states = await users.ListDeletionStatesAsync(ids, ct);
        return states.IsSuccess ? InspectDeletedSubjects(owner, isSaved, subjects, states.Value) : states.Error;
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

    internal async Task<Result<IReadOnlySet<Guid>>> InspectConversationAsync(Guid owner, Access currentAccess, Guid id, CancellationToken ct)
    {
        if (await conversations.FindByIdAsync(owner, currentAccess, id, ct) is not { } conversation)
            return AssistantErrors.ConversationNotFound;
        return await InspectSubjectsAsync(owner, conversation.IsSaved,
            await conversations.ListConversationSubjectsAsync(owner, currentAccess, id, ct), ct);
    }
}
