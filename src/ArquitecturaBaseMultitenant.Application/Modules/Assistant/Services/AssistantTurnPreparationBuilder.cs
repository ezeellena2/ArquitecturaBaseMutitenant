using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Actions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed record AssistantTurnPreparation(ExecutionActor Actor, string OrganizationTimeZoneId,
    IReadOnlyList<AssistantHistoryMessageRow> History, Guid[] Subjects, TimeSpan TurnTimeout)
{
    /// <summary>
    /// 0068 §6: las acciones que se le pueden ofrecer a quien pide, leídas antes de la transacción, como dato del turno. Al
    /// aceptarlo, el turno sella las calificadas con su modelo.
    /// </summary>
    public IReadOnlyList<AssistantActionDefinition> Actions { get; init; } = [];
    public string? ContextJson { get; init; }
    public Guid[] MemberSubjects { get; init; } = [];
}
internal sealed class AssistantTurnPreparationBuilder(IExecutionActorFactory actors, AssistantQuotaDayResolver days,
    IAssistantTurnRepository turns, AssistantSnapshotPrivacyGuard privacy, AssistantConversationPolicy policy,
    AssistantActionCatalog actions, AssistantRuntimePolicy runtime, AssistantAuthoringAdmissionPolicy authoring, IOptions<AssistantOptions> options)
{
    internal async Task<Result<AssistantTurnPreparation>> BuildAsync(Guid? conversationId, CancellationToken ct,
        AssistantMessageContextInput? context = null, bool channel = false)
    {
        var actor = await actors.CaptureAsync(ct);
        if (actor.IsFailure) return actor.Error;
        var preparedContext = policy.PrepareContext(actor.Value.Access, context);
        if (preparedContext.IsFailure) return preparedContext.Error;
        // 271: la zona de la organización corta el día y el mes; fuera de una, la del perfil. La hora del pedido que lee el
        // proveedor va con la zona del perfil (0064 §9), que el turno lleva en su actor.
        var zone = await days.ZoneAsync(actor.Value.Access, actor.Value.TimeZoneId, ct);
        IReadOnlyList<AssistantHistoryMessageRow> history = [];
        if (conversationId is { } id)
        {
            var allowed = await policy.AuthorizeAsync(ct);
            if (allowed.IsFailure) return allowed.Error;
            history = await turns.ListHistoryPrivacyAsync(actor.Value.OwnerUserId, actor.Value.Access, id, ct);
            // 0064 §6: lo que esta versión no sabe leer no recibe un turno, como su GET, antes de reservar el cupo.
            if (!IsReadable(history)) return AssistantErrors.ConversationUnavailable;
            if (!HasKnownProvenance(history)) return AssistantErrors.ConversationNotFound;
        }
        var subjects = history.SelectMany(message => message.SubjectUserIds).Distinct().Order().ToArray();
        var memberSubjects = history.SelectMany(message => message.SubjectMemberIds ?? []).Distinct().Order().ToArray();
        var safe = await privacy.CheckAsync(actor.Value.OwnerUserId, subjects, ct);
        if (safe.IsFailure) return safe.Error;
        var membersSafe = await policy.CheckMemberSubjectsAsync(actor.Value.Access, memberSubjects, ct);
        if (membersSafe.IsFailure) return membersSafe.Error;
        // Solo un turno nuevo (con su conversación) ofrece acciones; detener o subir un adjunto no las lee. La primera pregunta del día por un
        // canal todavía no tiene la suya, y el canal las ofrece recién cuando todas las copias saben guardar con su botón (ADR 0060).
        var offers = channel ? options.Value.Channel.PersonActionsEnabled : conversationId is not null;
        IReadOnlyList<AssistantActionDefinition> offered = offers ? await actions.ListAsync(null, ct) : [];
        var timeout = await runtime.TurnTimeoutAsync(ct);
        return new AssistantTurnPreparation(actor.Value, zone, history, subjects, timeout)
        {
            Actions = offered,
            ContextJson = preparedContext.Value,
            MemberSubjects = memberSubjects,
        };
    }

    /// <summary>0068 §6: lo que sella el turno al aceptarlo, de lo preparado, solo lo calificado con su modelo.</summary>
    internal IReadOnlyList<string> Seal(AssistantTurnPreparation prepared, string providerModelId) =>
        actions.Seal(prepared.Actions, providerModelId);
    internal Task<Result<AssistantAuthoringAdmission?>> ResolveAuthoringAsync(ExecutionActor actor, Guid conversationId,
        IReadOnlyList<Guid> attachmentIds, AssistantAuthoringKind? kind, CancellationToken ct) => authoring.ResolveAsync(actor, conversationId, attachmentIds, kind, ct);
    internal Task<IReadOnlySet<string>> OfferHomeAuthoringAsync(ExecutionActor actor, CancellationToken ct) => authoring.OfferHomeAuthoringAsync(actor, ct);
    internal static bool IsReadable(IReadOnlyList<AssistantHistoryMessageRow> rows) => rows.All(message => message.Readable);
    internal static bool HasKnownProvenance(IReadOnlyList<AssistantHistoryMessageRow> rows) =>
        rows.All(message => message.Role == nameof(AssistantMessageRole.User) || message.PrivacySubjectsKnown);
}
