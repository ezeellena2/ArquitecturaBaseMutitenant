using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Solo despacha destinos inequívocos. La decisión persistida de crear o conciliar corresponde al turno.</summary>
internal sealed class HelpdeskTicketIssuer(IHelpdeskTicketClient client, HelpdeskClassificationRequester? classification = null)
{
    private static readonly Task<HelpdeskTicketResult> Invalid = Task.FromResult(new HelpdeskTicketResult(HelpdeskTicketOutcome.Inaccessible));

    internal Task<HelpdeskTicketResult> FindAsync(HelpdeskTicketTarget target, CancellationToken ct) =>
        target.IsValid ? client.FindAsync(target, ct) : Invalid;

    internal Task<HelpdeskTicketResult> CreateAsync(HelpdeskTicketDraft draft, CancellationToken ct)
    {
        if (draft.Classification is not null || !draft.Target.IsValid || !Enum.IsDefined(draft.Type)
            || !Uri.TryCreate(draft.InboxUrl, UriKind.Absolute, out var link)
            || link.Scheme != Uri.UriSchemeHttps && !(link.IsLoopback && link.Scheme == Uri.UriSchemeHttp)
            || link.UserInfo.Length != 0 || link.Query.Length != 0 || link.Fragment.Length != 0
            || !link.AbsolutePath.Equals(ReturnUrls.PlatformRequest(draft.Target.RequestId), StringComparison.OrdinalIgnoreCase))
            return Invalid;
        return classification is null
            ? client.CreateAsync(draft, ct)
            : classification.CreateAsync(draft,
                (choice, token) => client.CreateAsync(draft with { Classification = choice }, token), ct);
    }

    internal Task<HelpdeskTicketResult> ReadAsync(HelpdeskTicketTarget target, string jiraId, CancellationToken ct) =>
        target.IsValid && !string.IsNullOrEmpty(jiraId) && jiraId.All(char.IsAsciiDigit)
            ? client.ReadAsync(target, jiraId, ct) : Invalid;

    internal Task<HelpdeskTicketChanges> ChangesAsync(string? nextPageToken, CancellationToken ct) =>
        client.ChangesAsync(nextPageToken, ct);
}
