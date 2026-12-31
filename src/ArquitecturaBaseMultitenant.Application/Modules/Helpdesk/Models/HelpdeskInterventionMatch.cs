namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Referencia verificada para resolver el vínculo sin importar el contenido del ticket.</summary>
public sealed record HelpdeskInterventionMatch(string JiraId, string Key, DateTime CreatedAtUtc)
{
    public override string ToString() => nameof(HelpdeskInterventionMatch);
}
