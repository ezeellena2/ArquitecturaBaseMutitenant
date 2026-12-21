namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

/// <summary>Una cuenta por WABA. El canal de formularios recibe solo las aptas para Flows de la organización actual.</summary>
public interface IWhatsAppAccountReader
{
    Task<IReadOnlyList<WhatsAppTemplateAccountRow>> ListTemplateAccountsAsync(bool platform, CancellationToken ct);
}
