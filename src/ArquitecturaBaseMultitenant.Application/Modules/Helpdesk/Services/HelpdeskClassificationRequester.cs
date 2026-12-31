using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Solo en el alta inicial. La clasificación opcional no reintenta el envío ni decide el permiso de entregar.</summary>
internal sealed class HelpdeskClassificationRequester(IHelpdeskClassificationSource source,
    IRequestClassifier classifier, TimeProvider clock)
{
    internal async Task<HelpdeskTicketResult> CreateAsync(HelpdeskTicketDraft draft,
        Func<RequestClassification?, CancellationToken, Task<HelpdeskTicketResult>> issue, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!draft.Target.IsValid || !Enum.IsDefined(draft.Type)) return Denied;
        var initial = await source.ReadAsync(draft.Target, ct);
        ct.ThrowIfCancellationRequested();
        if (initial is null || !CanDeliver(initial, draft.Target)) return Denied;

        var input = Prepare(draft, initial);
        var choice = input is null ? null : await ClassifyAsync(initial, input, ct);
        ct.ThrowIfCancellationRequested();
        var latest = await source.ReadAsync(draft.Target, ct);
        ct.ThrowIfCancellationRequested();
        if (!CanDeliver(latest, draft.Target)) return Denied;
        if (choice is not null && !StillAllowed(initial, input!, latest)) choice = null;

        // El envío queda fuera del manejo de errores del clasificador. Nunca repetir un alta incierta.
        return await issue(choice, ct);
    }

    private static readonly HelpdeskTicketResult Denied = new(HelpdeskTicketOutcome.Inaccessible);

    private static bool CanDeliver(HelpdeskClassificationAccess? access, HelpdeskTicketTarget target) =>
        access is { CanDeliver: true } && access.Target == target;

    private static RequestClassificationInput? Prepare(HelpdeskTicketDraft draft, HelpdeskClassificationAccess access)
    {
        if (!access.CanClassify || !access.HasQuota || access.AuthorizationId == Guid.Empty
            || !Valid(access.Priorities) || !Valid(access.Components)) return null;

        return new(draft.Type.ToString(), draft.Title, draft.Description,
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
        current is { CanDeliver: true, CanClassify: true, HasQuota: true }
        && current.Target == original.Target && current.AuthorizationId == original.AuthorizationId
        && input.Priorities.SequenceEqual(current.Priorities) && input.Components.SequenceEqual(current.Components);

    private async Task<RequestClassification?> ClassifyAsync(HelpdeskClassificationAccess original,
        RequestClassificationInput input, CancellationToken ct)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1), clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, ct);
        var token = linked.Token;
        var requested = 0;
        var authorized = false;

        async Task<bool> BeforeAttemptAsync(CancellationToken attemptToken)
        {
            if (token.IsCancellationRequested || attemptToken.IsCancellationRequested
                || Interlocked.Exchange(ref requested, 1) != 0) return false;
            var current = await source.ReadAsync(original.Target, token);
            authorized = !token.IsCancellationRequested && !attemptToken.IsCancellationRequested
                && StillAllowed(original, input, current);
            return authorized;
        }

        try
        {
            var answer = await classifier.ClassifyAsync(input, BeforeAttemptAsync, token).WaitAsync(token);
            if (token.IsCancellationRequested || !authorized || answer.IsFailure) return null;
            var choice = answer.Value;
            return choice is not null && input.Priorities.Any(p => p.Id == choice.PriorityId)
                && input.Components.Any(c => c.Id == choice.ComponentId) ? choice : null;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return null; }
        catch (TimeoutException) { return null; }
        catch (HttpRequestException) { return null; }
        finally
        {
            await linked.CancelAsync();
        }
    }
}
