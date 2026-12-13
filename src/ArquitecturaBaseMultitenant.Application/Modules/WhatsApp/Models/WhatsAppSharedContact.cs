namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

public sealed record WhatsAppSharedContact(string Name, string Phone)
{
    public static WhatsAppSharedContact? Read(string? json) =>
        WhatsAppFlowLocationPayload.Read<WhatsAppSharedContact>(json) is { } shared
            && !string.IsNullOrWhiteSpace(shared.Name) && !string.IsNullOrWhiteSpace(shared.Phone) ? shared : null;

    public override string ToString() => nameof(WhatsAppSharedContact);
}
