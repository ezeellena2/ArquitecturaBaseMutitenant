using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Lo que deja guardado un pedido: la referencia para repetirlo, la respuesta y, si se creó recién, su fila.</summary>
internal sealed record AssistantDurableWrite(IdempotentReference Reference, AssistantDurableSnapshot Snapshot, IVersioned? Row)
{
    internal AssistantDurableSnapshot AfterSave() => Row is null ? Snapshot : Snapshot with
    {
        Conversation = Snapshot.Conversation with { Version = Row.Version },
        Messages = Snapshot.Messages.Select(message => message with { Version = Row.Version }).ToArray(),
    };
}

/// <summary>
/// Los cambios que una persona hace en sus conversaciones: crearlas, hacer una consulta rápida, cambiarles el nombre, guardarlas, opinar y
/// borrarlas. Cada uno va con el lock de la conversación, y repetir el pedido devuelve lo mismo.
/// </summary>
internal sealed class AssistantConversationWriter(AssistantConversationWriteGuard scope, IAssistantConversationRepository repository,
    IPlatformAssistantConversationRepository platform, IAssistantDurableRepository durable, AssistantConversationPolicy policy,
    AssistantSnapshotPrivacyGuard privacy, AssistantConversationRemover remover, AssistantFileReleaseIssuer releases, TimeProvider clock)
{
    internal async Task<Result<AssistantDurableWrite>> CreateAsync(CancellationToken ct)
    {
        var request = scope.Request;
        var states = await privacy.LockAsync(Owner, [], ct);
        if (states.IsFailure) return states.Error;
        await durable.LockAsync(Owner, Access, request.Key, null, ct);
        var allowed = await policy.AuthorizeAsync(ct);
        if (allowed.IsFailure) return allowed.Error;
        if (await durable.GetByKeyAsync(Owner, Access, request.Key, ct) is { } existing) return await ExistingAsync(request, existing, [], ct);
        var row = Create();
        var location = request.Origin + request.Route.Split('?')[0] + "/" + row.Id.ToString("D");
        var snapshot = new AssistantDurableSnapshot(AssistantSnapshotBuilder.Summary(row), [], null);
        return Stage(request, row, "assistant.conversation", 201, location, snapshot, null);
    }

    internal async Task<Result<AssistantDurableWrite>> QuickAsync(AssistantQuickPreparation prepared, CancellationToken ct)
    {
        var request = scope.Request;
        if (!scope.Matches(prepared.OwnerUserId, prepared.Access, prepared.TenantId))
            return AssistantErrors.ConversationNotFound;
        if (prepared.Request != request) return RequestErrors.IdempotencyKeyReused;
        var key = prepared.Key;
        var input = prepared.Input;
        // Identity shares precede every durable/conversation lock. No external composition runs in this transaction.
        var states = await privacy.LockAsync(Owner, prepared.Subjects, ct);
        if (states.IsFailure) return states.Error;
        await durable.LockAsync(Owner, Access, request.Key, input.ConversationId, ct);
        var allowed = await policy.AuthorizeQuickAsync(key, [], ct);
        if (allowed.IsFailure) return allowed.Error;
        if (await durable.GetByKeyAsync(Owner, Access, request.Key, ct) is { } existing)
            return await ExistingAsync(request, existing, prepared.Subjects, ct);
        if (prepared.Existing is not null) return AssistantErrors.ConversationNotFound;
        IAssistantConversation? row = input.ConversationId is { } id ? await GetAsync(id, input.Version, ct) : null;
        if (input.ConversationId is not null && row is null) return AssistantErrors.ConversationNotFound;
        if (row is not null) CheckVersion(row, input.Version);
        var composition = prepared.Composition ?? throw new InvalidOperationException("A new quick request requires a prepared composition.");
        if (composition.IsFailure) return composition.Error;
        composition = AssistantSnapshotPrivacyGuard.Protect(composition.Value, states.Value);
        if (composition.IsFailure) return composition.Error;
        allowed = await policy.AuthorizeQuickAsync(key, composition.Value.Result.Links, ct);
        if (allowed.IsFailure) return allowed.Error;
        row ??= Create();
        row.RecordQuick(composition.Value.Title, clock.GetUtcNow().UtcDateTime);
        if (input.ConversationId is not null) MarkUpdated(row);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var lastMessageAt = Access == Access.Platform ? await platform.LastMessageAtAsync(Owner, row.Id, ct)
            : await repository.LastMessageAtAsync(Owner, Access, row.Id, ct);
        // PostgreSQL stores microseconds. Serialize the pair and successive Quick calls under the conversation lock.
        nowUtc = new DateTime(nowUtc.Ticks - nowUtc.Ticks % 10, DateTimeKind.Utc);
        if (lastMessageAt is { } last && nowUtc <= last) nowUtc = last.AddTicks(10);
        var messages = new List<AssistantMessageResponse>();
        var question = AddMessage(row.Id, AssistantMessageRole.User, composition.Value.Title, [], nowUtc);
        messages.Add(question);
        messages.Add(AddMessage(row.Id, AssistantMessageRole.Assistant, composition.Value.Result.Text, composition.Value.Result.Links, nowUtc.AddTicks(10),
            composition.Value.SubjectCopies.Select(copy => copy.AccountId).Distinct().ToArray(), composition.Value.SubjectLabels));
        var snapshot = new AssistantDurableSnapshot(AssistantSnapshotBuilder.Summary(row), messages, composition.Value.Result);
        return Stage(request, row, "assistant.quick", 200, null, snapshot, key,
            composition.Value.SubjectCopies.Select(copy => copy.AccountId).Distinct().ToArray());
    }

    internal async Task<Result<IAssistantConversation>> UpdateAsync(Guid id, UpdateAssistantConversationRequest input, CancellationToken ct)
    {
        // Identity shares precede every durable/conversation lock, as in every other writer: the cited accounts are read
        // without a lock and fenced before the conversation lock, so a deletion that holds one is waited for first.
        var allSubjects = await policy.ListConversationAllSubjectsAsync(Owner, Access, id, ct);
        var subjects = allSubjects.UserIds;
        var states = await privacy.LockAsync(Owner, subjects, ct);
        if (states.IsFailure) return states.Error;
        await durable.LockAsync(Owner, Access, Guid.Empty, id, ct);
        var row = await GetAsync(id, input.Version, ct);
        var allowed = await policy.AuthorizeAsync(ct);
        if (allowed.IsFailure) return allowed.Error;
        if (row is null) return AssistantErrors.ConversationNotFound;
        CheckVersion(row, input.Version);
        // A turn that ended between the read and the lock can cite someone new: retry from a fresh read, never take late shares.
        var latestSubjects = await policy.ListConversationAllSubjectsAsync(Owner, Access, id, ct);
        if (latestSubjects.UserIds.Except(subjects).Any()) return RequestErrors.InProgress;
        // KAN-51: la regla del GET sobre los estados bloqueados. Si una cuenta citada empezó la baja, la conversación sin
        // guardar ya no existe: guardarla desde una pestaña vieja la dejaría legible, exportable y fuera de la retención.
        var deleted = AssistantConversationReadPolicy.InspectDeletedSubjects(Owner, row.IsSaved, subjects, states.Value);
        if (deleted.IsFailure) return deleted.Error;
        var memberDeleted = await policy.InspectAllSubjectsAsync(Owner, Access, row.IsSaved,
            new AssistantConversationSubjectsRow([], latestSubjects.MemberIds), ct);
        if (memberDeleted.IsFailure) return memberDeleted.Error;
        var hasDeleted = deleted.Value.Count > 0 || memberDeleted.Value.Deleted.Count > 0;
        // Guardada, es de solo lectura, como para un turno o una subida: dejar de guardarla la haría desaparecer sin aviso.
        if (hasDeleted && input.IsSaved == false) return AssistantErrors.ConversationNotFound;
        row.Update(input.Title, input.IsSaved!.Value, clock.GetUtcNow().UtcDateTime);
        MarkUpdated(row);
        return Result.Success(row);
    }

    internal async Task<Result> DeleteAsync(Guid id, uint? version, CancellationToken ct)
    {
        await durable.LockAsync(Owner, Access, Guid.Empty, id, ct);
        var row = await GetAsync(id, version, ct);
        var allowed = await policy.AuthorizeAsync(ct);
        if (allowed.IsFailure) return allowed;
        if (row is null) return AssistantErrors.ConversationNotFound;
        CheckVersion(row, version);
        if (await remover.RemoveAsync(row, Access, ct)) await releases.RequestAsync(ct);
        return Result.Success();
    }

    internal async Task<Result<IVersioned>> FeedbackAsync(Guid id, Guid messageId, AssistantFeedbackRequest input, CancellationToken ct)
    {
        await durable.LockAsync(Owner, Access, Guid.Empty, id, ct);
        var allowed = await policy.AuthorizeAsync(ct);
        if (allowed.IsFailure) return allowed.Error;
        if (await GetAsync(id, null, ct) is null) return AssistantErrors.ConversationNotFound;
        // KAN-51: la regla de la lectura; la que está oculta por una cuenta borrada tampoco se valora.
        var visible = await policy.InspectConversationAsync(Owner, Access, id, ct);
        if (visible.IsFailure) return visible.Error;
        if (Access == Access.Platform)
        {
            var row = await platform.GetMessageAsync(Owner, id, messageId, input.Version, ct);
            if (row is null || row.Role != nameof(AssistantMessageRole.Assistant)) return AssistantErrors.ConversationNotFound;
            CheckVersion(row, input.Version);
            row.SetFeedback(input.Rating is null ? null : input.Rating == AssistantRating.Up);
            platform.MarkUpdated(row);
            return Result.Success<IVersioned>(row);
        }
        else
        {
            var row = await repository.GetMessageAsync(Owner, Access, id, messageId, input.Version, ct);
            if (row is null || row.Role != nameof(AssistantMessageRole.Assistant)) return AssistantErrors.ConversationNotFound;
            CheckVersion(row, input.Version);
            row.SetFeedback(input.Rating is null ? null : input.Rating == AssistantRating.Up);
            repository.MarkUpdated(row);
            return Result.Success<IVersioned>(row);
        }
    }

    private Guid Owner => scope.Owner;
    private Access Access => scope.Access;
    private IAssistantConversation Create()
    {
        if (Access == Access.Platform)
        {
            var row = PlatformAssistantConversation.Create(Owner, clock.GetUtcNow().UtcDateTime);
            platform.Add(row);
            return row;
        }
        var privateRow = AssistantConversation.Create(Owner, Access, clock.GetUtcNow().UtcDateTime);
        repository.Add(privateRow);
        return privateRow;
    }
    private async Task<IAssistantConversation?> GetAsync(Guid id, uint? version, CancellationToken ct) => Access == Access.Platform
        ? await platform.GetByIdAsync(Owner, id, version, ct) : await repository.GetByIdAsync(Owner, Access, id, version, ct);
    private void MarkUpdated(IAssistantConversation row)
    {
        if (row is PlatformAssistantConversation global) platform.MarkUpdated(global);
        else repository.MarkUpdated((AssistantConversation)row);
    }
    private static void CheckVersion(IVersioned row, uint? version)
    {
        if (version is { } expected && row.Version != expected) throw new ConcurrencyConflictException("The row changed since it was read.");
    }
    private AssistantMessageResponse AddMessage(Guid id, AssistantMessageRole role, string text, IReadOnlyList<AssistantLinkResponse> links, DateTime nowUtc,
        IReadOnlyCollection<Guid>? subjects = null, IReadOnlyCollection<AssistantSubjectLabel>? subjectLabels = null)
    {
        Entity row;
        if (Access == Access.Platform)
        {
            var message = PlatformAssistantMessage.Create(id, role.ToString(), nameof(AssistantMessageStatus.Complete), text, nowUtc);
            message.SetLinks(JsonSerializer.Serialize(links));
            message.SetPrivacySubjects(subjects ?? []);
            if (subjectLabels is { Count: > 0 }) message.AddSubjectLabels(subjectLabels);
            platform.Add(message);
            row = message;
        }
        else
        {
            var message = AssistantMessage.Create(id, role.ToString(), nameof(AssistantMessageStatus.Complete), text, nowUtc);
            message.SetLinks(JsonSerializer.Serialize(links));
            message.SetPrivacySubjects(subjects ?? []);
            if (subjectLabels is { Count: > 0 }) message.AddSubjectLabels(subjectLabels);
            repository.Add(message);
            row = message;
        }
        return new AssistantMessageResponse(row.Id, role, text, AssistantMessageStatus.Complete, nowUtc, 0, [], links, null);
    }
    private AssistantDurableWrite Stage(IdempotentRequest request, IAssistantConversation conversation, string kind, int status,
        string? location, AssistantDurableSnapshot snapshot, string? quickKey, Guid[]? subjects = null)
    {
        var reference = new IdempotentReference(kind, Guid.Empty, status, location);
        var row = durable.Add(Owner, Access, request, conversation.Id, reference, AssistantSnapshotBuilder.Serialize(snapshot), quickKey,
            clock.GetUtcNow().UtcDateTime, subjects);
        return new AssistantDurableWrite(reference with { Id = row.Id }, snapshot, (IVersioned)row);
    }
    private async Task<Result<AssistantDurableWrite>> ExistingAsync(IdempotentRequest request, AssistantDurableOperationRow row,
        IReadOnlyCollection<Guid> lockedSubjects, CancellationToken ct)
    {
        if (row.BodyHash != request.BodyHash || row.Route != request.Route) return RequestErrors.IdempotencyKeyReused;
        // A concurrent winner can expose subjects absent from preparation. Retry from a new preflight, never take late shares.
        if (row.SubjectUserIds.Except(lockedSubjects.Append(Owner)).Any()) return RequestErrors.InProgress;
        await durable.LockAsync(Owner, Access, Guid.Empty, row.ConversationId, ct);
        if (!AssistantSnapshotRetentionPolicy.HasContent(row, clock.GetUtcNow().UtcDateTime) ||
            await GetAsync(row.ConversationId, null, ct) is null) return AssistantErrors.ConversationNotFound;
        var snapshot = AssistantSnapshotBuilder.Restore(row.SnapshotJson!, row.Version);
        var allowed = row.QuickKey is { } quickKey ? await policy.AuthorizeQuickAsync(quickKey, snapshot.Result!.Links, ct) : await policy.AuthorizeAsync(ct);
        if (allowed.IsFailure) return allowed.Error;
        var safe = await privacy.CheckAsync(Owner, row.SubjectUserIds, ct);
        if (safe.IsFailure) return safe.Error;
        var current = await durable.GetByIdAsync(Owner, Access, row.Reference.Id, ct);
        if (current is null || current.Reference != row.Reference ||
            !AssistantSnapshotRetentionPolicy.HasContent(current, clock.GetUtcNow().UtcDateTime))
            return AssistantErrors.ConversationNotFound;
        return new AssistantDurableWrite(current.Reference, AssistantSnapshotBuilder.Restore(current.SnapshotJson!, current.Version), null);
    }
}
