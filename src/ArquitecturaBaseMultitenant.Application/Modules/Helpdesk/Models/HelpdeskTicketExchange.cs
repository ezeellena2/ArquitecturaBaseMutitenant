using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Identidad del pedido en un proyecto compartido. Ninguna etiqueta por sí sola autoriza un vínculo.</summary>
public readonly record struct HelpdeskTicketTarget(Guid OrganizationId, Guid RequestId)
{
    private const string OrganizationPrefix = "org-";
    private const string RequestPrefix = "pedido-";

    public string OrganizationLabel => $"{OrganizationPrefix}{OrganizationId:N}";
    public string RequestLabel => $"{RequestPrefix}{RequestId:N}";
    public bool IsValid => OrganizationId != Guid.Empty && RequestId != Guid.Empty;

    public static bool TryFromLabels(IEnumerable<string> labels, string customerLabel, out HelpdeskTicketTarget target)
    {
        target = default;
        var customer = false;
        Guid organization = default, request = default;
        foreach (var label in labels)
        {
            if (string.IsNullOrWhiteSpace(label)) return false;
            if (label.StartsWith("cliente-", StringComparison.OrdinalIgnoreCase))
            {
                if (customer || label != customerLabel) return false;
                customer = true;
            }
            else if (label.StartsWith(OrganizationPrefix, StringComparison.OrdinalIgnoreCase))
            {
                if (!ReadId(label, OrganizationPrefix, ref organization)) return false;
            }
            else if (label.StartsWith(RequestPrefix, StringComparison.OrdinalIgnoreCase)
                && !ReadId(label, RequestPrefix, ref request)) return false;
        }

        if (!customer || organization == Guid.Empty || request == Guid.Empty) return false;
        target = new(organization, request);
        return true;
    }

    private static bool ReadId(string label, string prefix, ref Guid id) =>
        id == Guid.Empty && Guid.TryParseExact(label.AsSpan(prefix.Length), "N", out id)
        && id != Guid.Empty && label == $"{prefix}{id:N}";

    public override string ToString() => nameof(HelpdeskTicketTarget);
}

/// <summary>Única proyección que puede salir. No incluye autor, credencial, privacidad ni vínculos a archivos.</summary>
public sealed record HelpdeskTicketDraft(HelpdeskTicketTarget Target, HelpdeskRequestType Type, string Title, string Description,
    string OrganizationName, string? Screen, string? ScreenPath, string? ApiVersion, string? LastTraceId, string InboxUrl)
{
    public RequestClassification? Classification { get; internal init; }
    public override string ToString() => nameof(HelpdeskTicketDraft);
}

public enum HelpdeskTicketOutcome { Unavailable, Linked, Missing, Rejected, Uncertain, Ambiguous, Inaccessible }

/// <summary>Un rechazo puntual es distinto de un corte o de un alta cuyo acuse pudo perderse.</summary>
public sealed record HelpdeskTicketResult(HelpdeskTicketOutcome Outcome, string? JiraId = null, string? JiraKey = null,
    DateTime? UpdatedAtUtc = null, HelpdeskRequestStatus? Status = null, TimeSpan? RetryAfter = null)
{
    public HelpdeskConversationResult? Conversation { get; init; }

    public override string ToString() => nameof(HelpdeskTicketResult);
}

/// <summary>Un destino inválido es un ticket de la instalación que no identifica un pedido, como una falla de Plataforma.</summary>
public sealed record HelpdeskTicketChange(HelpdeskTicketTarget Target, string JiraId, DateTime UpdatedAtUtc)
{
    public override string ToString() => nameof(HelpdeskTicketChange);
}

public sealed record HelpdeskTicketChanges(HelpdeskTicketOutcome Outcome, IReadOnlyList<HelpdeskTicketChange> Items,
    string? NextPageToken = null, TimeSpan? RetryAfter = null)
{
    public override string ToString() => nameof(HelpdeskTicketChanges);
}
