using ArquitecturaBaseMultitenant.Application.Common.Text;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>La adhesión toma la versión que vio la persona y una aclaración opcional sin capturas.</summary>
public sealed record HelpdeskJoinRequest(string? Text, uint? Version)
{
    public string? Text { get; } = TextNormalizer.Clean(Text);
    public override string ToString() => nameof(HelpdeskJoinRequest);
}
