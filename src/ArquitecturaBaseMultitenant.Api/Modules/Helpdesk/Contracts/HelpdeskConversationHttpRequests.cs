namespace ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Contracts;

/// <summary>Texto de una respuesta de la cuenta actual, sin identidad aportada por el cliente.</summary>
public sealed record HelpdeskReplyHttpRequest(string? Text)
{
    public override string ToString() => nameof(HelpdeskReplyHttpRequest);
}

public sealed record HelpdeskConfirmationHttpRequest(bool? Fixed, Guid Resolution, string? Text)
{
    public override string ToString() => nameof(HelpdeskConfirmationHttpRequest);
}
