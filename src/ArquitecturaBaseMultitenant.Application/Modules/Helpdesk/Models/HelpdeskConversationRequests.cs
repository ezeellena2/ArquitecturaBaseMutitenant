using ArquitecturaBaseMultitenant.Application.Common.Text;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Entrada limpia. La confirmación positiva no incorpora texto libre al comentario.</summary>
public sealed class HelpdeskReplyRequest(string? text)
{
    public string? Text { get; } = TextNormalizer.Clean(text);
}

/// <summary>Identifica la resolución que vio la persona para no confirmar otra posterior.</summary>
public sealed class HelpdeskConfirmationRequest(bool? fixedIssue, Guid resolution, string? text)
{
    public bool? Fixed { get; } = fixedIssue;
    public Guid Resolution { get; } = resolution;
    public string? Text { get; } = TextNormalizer.Clean(text);
}
