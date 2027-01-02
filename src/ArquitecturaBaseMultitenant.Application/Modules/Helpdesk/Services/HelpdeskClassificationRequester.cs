using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Services.OpenRouter;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Solo en el alta inicial. La clasificación opcional no reintenta el envío ni decide el permiso de entregar.</summary>
internal sealed class HelpdeskClassificationRequester(IHelpdeskClassificationSource source,
    IRequestClassifier classifier, TimeProvider clock, IPlatformClassificationBudget? budget,
    PlatformClassificationOutageGuard outage)
{
    internal async Task<HelpdeskTicketResult> CreateAsync(HelpdeskTicketDraft draft,
        Func<RequestClassification?, CancellationToken, Task<HelpdeskTicketResult>> issue, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!draft.Target.IsValid || !Enum.IsDefined(draft.Type)) return Invalid;
        var initial = await source.ReadAsync(draft.Target, ct);
        ct.ThrowIfCancellationRequested();
        if (Blocked(initial, draft.Target) is { } early) return early;

        var input = Prepare(draft, initial!);
        var choice = input is null || budget is null || !outage.TryEnter() ? null : await ClassifyAsync(initial!, input, budget, ct);
        ct.ThrowIfCancellationRequested();
        var latest = await source.ReadAsync(draft.Target, ct);
        ct.ThrowIfCancellationRequested();
        if (Blocked(latest, draft.Target) is { } late) return late;
        if (choice is not null && !StillAllowed(initial!, input!, latest)) choice = null;

        // El envío queda fuera del manejo de errores del clasificador. Nunca repetir un alta incierta.
        return await issue(choice, ct);
    }

    private static readonly HelpdeskTicketResult Invalid = new(HelpdeskTicketOutcome.Inaccessible);
    private static readonly HelpdeskTicketResult Paused = new(HelpdeskTicketOutcome.Unavailable);

    // Todavía no se llamó a Jira. Si el módulo se apagó o la organización se suspendió, el pedido espera a que vuelvan.
    private static HelpdeskTicketResult? Blocked(HelpdeskClassificationAccess? access, HelpdeskTicketTarget target) => access switch
    {
        { } current when current.Target != target => Invalid,
        { CanDeliver: true } => null,
        _ => Paused,
    };

    private static RequestClassificationInput? Prepare(HelpdeskTicketDraft draft, HelpdeskClassificationAccess access)
    {
        if (!access.CanClassify || access.AuthorizationId == Guid.Empty
            || !Valid(access.Priorities) || !Valid(access.Components)) return null;

        return new(draft.Type.ToString(), HelpdeskClassificationTextPolicy.Minimize(draft.Title),
            HelpdeskClassificationTextPolicy.Minimize(draft.Description),
            Array.AsReadOnly(access.Priorities.ToArray()), Array.AsReadOnly(access.Components.ToArray()));
    }

    private static bool Valid(IReadOnlyList<RequestClassificationOption> options)
    {
        if (options.Count is < 1 or > 50) return false;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        return options.All(option => option is not null && !string.IsNullOrWhiteSpace(option.Id)
            && !string.IsNullOrWhiteSpace(option.Name) && ids.Add(option.Id));
    }

    private static bool StillAllowed(HelpdeskClassificationAccess original, RequestClassificationInput input,
        HelpdeskClassificationAccess? current) =>
        current is { CanDeliver: true, CanClassify: true }
        && current.Target == original.Target && current.AuthorizationId == original.AuthorizationId
        && input.Priorities.SequenceEqual(current.Priorities) && input.Components.SequenceEqual(current.Components);

    private static bool Offered(RequestClassificationInput input, RequestClassification? choice) =>
        choice is not null && input.Priorities.Any(p => p.Id == choice.PriorityId) && input.Components.Any(c => c.Id == choice.ComponentId);

    private async Task<RequestClassification?> ClassifyAsync(HelpdeskClassificationAccess original,
        RequestClassificationInput input, IPlatformClassificationBudget platform, CancellationToken ct)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1), clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, ct);
        var token = linked.Token;
        var requested = 0;
        RequestClassificationPermit? authorized = null;

        async Task<RequestClassificationPermit?> BeforeAttemptAsync(CancellationToken attemptToken)
        {
            if (token.IsCancellationRequested || attemptToken.IsCancellationRequested
                || Interlocked.Exchange(ref requested, 1) != 0) return null;
            var current = await source.ReadAsync(original.Target, token);
            if (attemptToken.IsCancellationRequested || token.IsCancellationRequested || !StillAllowed(original, input, current))
                return null;
            var target = original.Target;
            var permit = await platform.TryClaimAsync(target.OrganizationId, target.RequestId, original.AuthorizationId, token);
            if (permit is null || token.IsCancellationRequested || attemptToken.IsCancellationRequested) return null;
            current = await source.ReadAsync(target, token);
            if (token.IsCancellationRequested || attemptToken.IsCancellationRequested || !StillAllowed(original, input, current))
                return null;
            authorized = permit;
            return permit;
        }

        try
        {
            // Al vencer el minuto no se suelta la consulta: comparte la conexión a la base con lo que sigue y puede estar
            // guardando la referencia de un cargo. Ese guardado tiene su propio plazo.
            var answer = await classifier.ClassifyAsync(input, BeforeAttemptAsync, token);
            if (token.IsCancellationRequested || authorized is not { } permit || answer.IsFailure) return null;
            if (!Offered(input, answer.Value)) return null;
            var target = original.Target;
            var current = await platform.CanDeliverAsync(target.OrganizationId, target.RequestId, original.AuthorizationId,
                permit, token);
            return current && !token.IsCancellationRequested ? answer.Value : null;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return null; }
        catch (Exception ex) when (DatabaseFailure.IsTransient(ex)
            || ex is TimeoutException or HttpRequestException or ConcurrencyConflictException)
        { return null; }
        finally
        {
            // Solo cuenta lo que llegó a salir. Una cancelación de quien espera no dice nada del proveedor.
            if (authorized is { Started: true } && !ct.IsCancellationRequested) outage.Record(timeout.IsCancellationRequested);
            await linked.CancelAsync();
        }
    }
}
