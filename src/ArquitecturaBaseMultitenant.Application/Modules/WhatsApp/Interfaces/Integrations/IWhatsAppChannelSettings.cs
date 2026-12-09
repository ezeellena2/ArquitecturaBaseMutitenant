using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
/// <summary>
/// Configuración funcional del canal de Plataforma; las opciones y la región real del E.164 se resuelven en su adaptador
/// técnico. Desde la E11 manda el número conectado (decisión 3): sin número conectado, códigos y avisos van por correo.
/// </summary>
public interface IWhatsAppChannelSettings
{
    /// <summary>Carga el estado inicial en consumidores que pueden correr antes que el arranque del host.</summary>
    ValueTask<WhatsAppChannelSnapshot> GetSnapshotAsync(CancellationToken ct) =>
        ValueTask.FromResult(new WhatsAppChannelSnapshot(IsEnabled, IsAttending, PhoneNumberId, PlatformChannelId));
    /// <summary>El número de Plataforma está conectado con medio de pago: salen códigos, invitaciones y avisos.</summary>
    bool IsEnabled { get; }
    /// <summary>El identificador de Meta del número de Plataforma mientras atiende (conectado o sin medio de pago).</summary>
    string? PhoneNumberId { get; }
    string? ContactPhone { get; }
    /// <summary>
    /// Los países de <c>WhatsApp:AllowedCountries</c>: solo el respaldo mientras Plataforma no guarda los suyos (270, 0060). Lo
    /// que vale en cada pedido lo da <c>WhatsAppSettingsResolver.AllowedCountriesAsync</c>.
    /// </summary>
    IReadOnlyList<string> ConfiguredCountries { get; }
    /// <summary>El país (ISO 3166) de un número E.164, o null si no se reconoce.</summary>
    string? CountryOf(string e164) => null;
    int DailyAuthCodeLimit { get; }
    decimal ProtectedAuthCodeFraction => 0.2m;
    int DailyNewAuthCodeIpLimit => 20;
    int DailyNewAuthCodeLimit => DailyAuthCodeLimit - (int)Math.Ceiling(DailyAuthCodeLimit * ProtectedAuthCodeFraction);
    /// <summary>Los códigos por WhatsApp que una cuenta pide desde Mi cuenta en las últimas 24 horas (ADR 0063).</summary>
    int DailyAccountCodeLimit => 10;
    /// <summary>El número de Plataforma recibe y responde dentro del cupo gratis, aunque le falte el medio de pago.</summary>
    bool IsAttending => IsEnabled;
    Guid? PlatformChannelId => null;
    /// <summary>Plataforma atiende consultas con su número (si no, el bot es el de la E8).</summary>
    bool ConsultationsEnabled => false;
    /// <summary>Datos públicos del alta embebida; null si la instalación no configuró la app de Meta.</summary>
    WhatsAppSignupConfigResponse? Signup => null;
    /// <summary>Un destino nuevo: el canal atiende y el número es de uno de <paramref name="allowedCountries"/> (los vigentes).</summary>
    Result ValidateNewDestination(LoginCodeDestination destination, IReadOnlyList<string> allowedCountries);
}
