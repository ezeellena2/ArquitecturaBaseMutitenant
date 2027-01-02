using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Configuration.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Actions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Los intentos de guardar de una propuesta: la clave que terminó en 2xx, la última con su estado y si quedó sin confirmar.</summary>
internal sealed record AssistantProposalAttempts(IdempotencyKeyState? Saved, AssistantProposalAttemptKey? Latest, IdempotencyKeyState? LatestState,
    bool Unconfirmed);

/// <summary>Una propuesta como la ve quien la pidió ahora, con la acción y lo que la fuente volvió a resolver.</summary>
internal sealed record AssistantProposalView(AssistantProposalResponse Response, AssistantActionDefinition? Action, AssistantActionReview? Review)
{
    internal IReadOnlyDictionary<string, int>? PreviousNumbers { get; init; }
}

/// <summary>
/// Arma la propuesta como la ve quien la pidió (ADR 0068 §9 y §10). El estado se calcula en cada lectura y nunca se guarda:
/// la fuente vuelve a resolver el destino y cada id en el alcance de solo lectura, con los permisos de ahora y en la empresa
/// de la acción; los intentos se leen del almacén de idempotencia, y «Sin confirmar» es haber pasado la validez de la última
/// clave sin que ninguna terminara en 2xx.
/// </summary>
internal sealed class AssistantProposalBuilder(ICapabilityReadOnlyScope readOnly, IIdempotencyStore keys, IAssistantProposalRepository proposals,
    AssistantSnapshotPrivacyGuard privacy, IOptions<IdempotencyOptions> options, TimeProvider clock)
{
    internal async Task<AssistantProposalView> BuildAsync(AssistantProposalBase proposal, CancellationToken ct, uint? appliedVersion = null)
    {
        var stored = AssistantTurnJson.Restore<AssistantProposalValues>(proposal.Values);
        var outcome = await readOnly.RunAsync<AssistantActionCatalog, AssistantActionReviewOutcome>((catalog, c) =>
            catalog.ReviewAsync(proposal.ActionKey, proposal.TargetId, proposal.BaseVersion, stored.Values, c), ct);
        var attempts = await ReadAttemptsAsync(proposal, outcome.Action, ct);
        var seal = proposal.SealedJson is { } json ? AssistantTurnJson.Restore<AssistantProposalSeal>(json) : null;
        var expires = seal is null ? (DateTime?)null : proposal.CreatedAtUtc.AddHours(options.Value.ValidityHours);
        var stale = seal is not null && !Matches(proposal, seal, outcome.Review, appliedVersion);
        // Si una cuenta que nombra la propuesta se dio de baja, ya no se abre (0068 §8).
        var subjectGone = (await privacy.CheckAsync(proposal.OwnerUserId, await proposals.ListSubjectsAsync(proposal, ct), ct)).IsFailure;
        (AssistantProposalState State, AssistantProposalUnavailableReason? Reason, string? Location) shown = proposal.State switch
        {
            AssistantProposalStatus.Applied => (AssistantProposalState.Applied, null, proposal.AppliedLocation),
            AssistantProposalStatus.Replaced => (AssistantProposalState.Replaced, null, null),
            _ when attempts.Saved is { } saved => (AssistantProposalState.Applied, null, saved.ResponseLocation),
            _ when attempts.Unconfirmed => (AssistantProposalState.Unconfirmed, null, null),
            _ when subjectGone => (AssistantProposalState.Unavailable, AssistantProposalUnavailableReason.Subject, null),
            _ when outcome.Reason is { } reason => (AssistantProposalState.Unavailable, reason, null),
            _ when stale || expires <= clock.GetUtcNow().UtcDateTime => (AssistantProposalState.Unavailable, AssistantProposalUnavailableReason.Version, null),
            _ => (AssistantProposalState.New, null, null),
        };
        // Lo que muestra la tarjeta lo resuelve la fuente; nunca es texto del modelo. Sin resolver, no se muestra nada.
        var review = subjectGone || stale || shown.State == AssistantProposalState.Unavailable ? null : outcome.Review;
        var chat = shown.State == AssistantProposalState.New && seal is { NeedsScreen: false } && CanConfirm(outcome, stored);
        var view = View(proposal, outcome, review, shown, chat, expires);
        return shown.State == AssistantProposalState.Applied && !subjectGone
            ? WithPreviousLimits(view, proposal, seal, outcome, stored) : view;
    }

    private static AssistantProposalView WithPreviousLimits(AssistantProposalView view, AssistantProposalBase proposal,
        AssistantProposalSeal? seal, AssistantActionReviewOutcome outcome, AssistantProposalValues stored)
    {
        if (outcome.Reason is not null
            || seal?.PreviousNumbers is not { Count: > 0 } numbers || outcome.Action is not { } action
            || outcome.Review?.Target is not { } target || !Matches(proposal, seal, outcome.Review, target.Version)) return view;
        // Para deshacer solo valen los límites originales de campos que la misma acción todavía permite leer.
        var allowed = numbers.Where(pair => action.Fields.Any(field => field.Name == pair.Key && field.Type == AssistantActionFieldType.WholeNumber)
            && outcome.Review.Values.Any(value => value.Field == pair.Key && value.Doubt is null)
            && stored.Values.Any(value => value.Field == pair.Key && value.Doubt is null));
        return view with { PreviousNumbers = allowed.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal) };
    }

    private static AssistantProposalView View(AssistantProposalBase proposal, AssistantActionReviewOutcome outcome, AssistantActionReview? review,
        (AssistantProposalState State, AssistantProposalUnavailableReason? Reason, string? Location) shown, bool chat, DateTime? expires)
    {
        var values = review?.Values.Select(value => new AssistantProposalValueResponse(value.Field, value.Value, value.Label, value.Doubt)
        {
            FieldName = value.FieldName,
            Before = value.Before,
        }).ToArray() ?? [];
        var target = review?.Target is { } now ? new AssistantProposalTargetResponse(now.Id, now.Label, now.Version, now.Detail) : null;
        return new(new AssistantProposalResponse(proposal.Id, proposal.ConversationId, AssistantProposalKind.Action, proposal.ActionId!,
            proposal.ActionVersion!.Value, shown.State, shown.Reason, values, target, proposal.BaseVersion, shown.Location)
        {
            Title = review is null ? null : outcome.Title,
            Button = shown.State != AssistantProposalState.New ? null : chat ? outcome.Title : AssistantTexts.Get("Proposal.Review"),
            Effect = review is null ? null : outcome.Effect ?? (outcome.Action?.Effect switch
            {
                AssistantActionEffect.SendsMessage => AssistantTexts.Get("Proposal.Message"),
                AssistantActionEffect.ChangesWhatsApp => AssistantTexts.Get("Proposal.WhatsApp"),
                _ => null,
            }),
            ConfirmIn = chat ? "chat" : "screen",
            ExpiresAtUtc = expires,
        }, outcome.Action, review);
    }

    // Sin fila previa, el alta conserva null para guardar y la vista muestra cero. Una versión real exige igualdad.
    internal static bool MatchesBaseVersion(uint? stored, uint? shown) =>
        stored == shown || (stored is null && shown == 0);

    private static bool Matches(AssistantProposalBase proposal, AssistantProposalSeal seal, AssistantActionReview? review, uint? appliedVersion) =>
        review is not null && seal.Action == proposal.ActionKey && seal.TargetId == proposal.TargetId && seal.BaseVersion == proposal.BaseVersion
        && seal.TargetId == review.Target?.Id && (MatchesBaseVersion(seal.BaseVersion, review.Target?.Version)
            || (appliedVersion.HasValue && appliedVersion == review.Target?.Version
                && (seal.BaseVersion.HasValue || (review.RequiresWriteGuard && appliedVersion > 0))))
        && seal.References.Count == review.References.Count
        && seal.References.ToHashSet().SetEquals(review.References);

    private static bool CanConfirm(AssistantActionReviewOutcome outcome, AssistantProposalValues stored)
    {
        if (outcome is not { Action: { ConfirmIn: AssistantActionConfirmIn.Chat } action, Review: { NeedsScreen: false } review }
            || string.IsNullOrWhiteSpace(outcome.Title) || review.Values.Count > AssistantActionLimits.MaxChatFields
            || CountRows(action, review) > AssistantActionLimits.MaxChatRows
            || stored.Values.Any(input => !review.Values.Any(value => value.Field == input.Field))) return false;
        return review.Values.All(value => value.Doubt is null && !string.IsNullOrWhiteSpace(value.FieldName)
            && (action.Kind != AssistantActionKind.Edit || value.Before is not null)
            && (value.Value.ValueKind != JsonValueKind.Array || value.Value.GetArrayLength() <= AssistantActionLimits.MaxChatRows));
    }

    private static int CountRows(AssistantActionDefinition action, AssistantActionReview review)
    {
        var lists = action.Fields.Where(field => field.Type is AssistantActionFieldType.Choices or AssistantActionFieldType.Items)
            .Select(field => field.Name).ToHashSet(StringComparer.Ordinal);
        return review.Values.Where(value => lists.Contains(value.Field))
            .Sum(value => value.Value.ValueKind == JsonValueKind.Array ? value.Value.GetArrayLength() : 1);
    }

    /// <summary>
    /// Lo que el almacén sabe de las claves de la propuesta. Una clave cuenta como guardada solo si terminó en 2xx para esa persona
    /// y en esa organización: al crear, en la ruta que guarda la acción; desde otro canal, en el guardado de esa misma acción.
    /// </summary>
    internal async Task<AssistantProposalAttempts> ReadAttemptsAsync(AssistantProposalBase proposal, AssistantActionDefinition? action, CancellationToken ct)
    {
        var list = proposal.ReadAttemptKeys();
        if (list.Count == 0) return new(null, null, null, false);
        var values = action is { Kind: AssistantActionKind.Create } && action.SaveRoute.Contains('{')
            ? AssistantTurnJson.Restore<AssistantProposalValues>(proposal.Values).Values : [];
        IdempotencyKeyState? saved = null, latestState = null;
        for (var index = 0; index < list.Count; index++)
        {
            var state = await keys.FindAsync((proposal as AssistantProposal)?.TenantId, proposal.OwnerUserId, list[index].Key, ct);
            if (index == list.Count - 1) latestState = state;
            if (saved is null && state is { ResponseStatusCode: >= 200 and < 300 } && SavedBy(action, state.Route, values, state.ResponseLocation)) saved = state;
        }
        var latest = list[^1];
        var expired = latest.CreatedAtUtc.AddHours(options.Value.ValidityHours) <= clock.GetUtcNow().UtcDateTime;
        return new(saved, latest, latestState, saved is null && expired);
    }

    // La ruta que guarda, como la reserva el filtro de idempotencia: «POST api/roles» es «/api/roles».
    internal static bool SavedBy(AssistantActionDefinition? action, string route, IReadOnlyList<AssistantActionResolvedValue> values,
        string? location = null)
    {
        if (action is null) return false;
        // Guardada por el servidor desde otro canal: la ruta lógica nombra la acción entera, también al editar.
        if (string.Equals(route, AssistantActionSaved.RouteOf(action), StringComparison.Ordinal)) return true;
        if (action.Kind != AssistantActionKind.Create) return false;
        var path = "/" + action.SaveRoute[(action.SaveRoute.IndexOf(' ', StringComparison.Ordinal) + 1)..];
        if (!path.Contains('{')) return string.Equals(route, path, StringComparison.Ordinal);

        // Una elección resuelta puede ocupar un segmento entero. Nunca se toma el texto libre ni se aceptan escapes.
        var segments = path.Split('/');
        foreach (var field in action.Fields.Where(field => field.RouteParameter is not null))
        {
            var index = Array.IndexOf(segments, "{" + field.RouteParameter + "}");
            if (index < 0 || field is not { Required: true, Type: AssistantActionFieldType.Choice }
                || values.SingleOrDefault(value => value.Field == field.Name)?.Resolved is not { ValueKind: JsonValueKind.String } resolved
                || resolved.GetString() is not { Length: > 0 } key || key is "." or ".." || Uri.EscapeDataString(key) != key)
                return false;
            // El recibo y la ruta pertenecen a la misma clave de intento, cuenta y organización.
            if (ConfirmedChoice(field, key, route, index, location) is not { } confirmed) return false;
            segments[index] = confirmed;
        }
        path = string.Join('/', segments);
        return !path.Contains('{') && string.Equals(route, path, StringComparison.Ordinal);
    }

    private static string? ConfirmedChoice(AssistantActionField field, string original, string route, int index, string? location)
    {
        if (location is null || field.ChoiceReceipt is not { } template) return original;
        var parameter = "{" + field.RouteParameter + "}";
        var actual = route.Split('/').ElementAtOrDefault(index);
        if (actual is null or "" or "." or ".." || Uri.EscapeDataString(actual) != actual
            || !template.Contains(parameter, StringComparison.Ordinal)) return null;
        var receipt = Uri.TryCreate(location, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"
            ? uri.PathAndQuery : location;
        return string.Equals(receipt, template.Replace(parameter, actual, StringComparison.Ordinal), StringComparison.Ordinal)
            ? actual : null;
    }
}
