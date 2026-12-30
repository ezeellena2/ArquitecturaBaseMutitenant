namespace ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Contracts;

/// <summary>Última revisión continua mostrada y comprobante de esa página para la membresía actual.</summary>
public sealed record HelpdeskSeenHttpRequest(long SeenRevision, string Receipt)
{
    public override string ToString() => nameof(HelpdeskSeenHttpRequest);
}
