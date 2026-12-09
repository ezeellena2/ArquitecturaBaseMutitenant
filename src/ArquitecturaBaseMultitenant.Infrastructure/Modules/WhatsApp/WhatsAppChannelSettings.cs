using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Options;
using PhoneNumbers;
namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
/// <summary>El canal de Plataforma sale del número conectado (decisión 3 de la E11); los países y topes, de la configuración.</summary>
internal sealed class WhatsAppChannelSettings(IOptions<WhatsAppOptions> options, WhatsAppPlatformChannelState state,
    TimeProvider clock) : IWhatsAppChannelSettings
{
    public bool IsEnabled => CanSend(state.Current);

    public async ValueTask<WhatsAppChannelSnapshot> GetSnapshotAsync(CancellationToken ct)
    {
        var current = await state.GetCurrentAsync(ct);
        var attending = current is { Status: not WhatsAppNumberStatus.Disconnected };
        return new WhatsAppChannelSnapshot(CanSend(current), attending,
            attending ? current?.PhoneNumberId : null, attending ? current?.Id : null);
    }

    private bool CanSend(WhatsAppPlatformChannelRow? current) => current is not null
        && WhatsAppChannel.ResolveStatus(current.Status, current.RestrictedUntilUtc, current.IsPermanentlyRestricted,
            clock.GetUtcNow().UtcDateTime) == WhatsAppNumberStatus.Connected;
    public bool IsAttending => state.Current is { Status: not WhatsAppNumberStatus.Disconnected };
    public string? PhoneNumberId => IsAttending ? state.Current?.PhoneNumberId : null;
    public Guid? PlatformChannelId => IsAttending ? state.Current?.Id : null;
    public bool ConsultationsEnabled => IsAttending && state.Current?.ConsultationsEnabled == true;
    public string? ContactPhone => IsAttending ? state.Current?.DisplayNumber : null;
    public WhatsAppSignupConfigResponse? Signup =>
        string.IsNullOrWhiteSpace(options.Value.AppId) || string.IsNullOrWhiteSpace(options.Value.EmbeddedSignupConfigId) ? null
            : new WhatsAppSignupConfigResponse(options.Value.AppId, options.Value.EmbeddedSignupConfigId, options.Value.GraphApiVersion);
    public IReadOnlyList<string> ConfiguredCountries => options.Value.AllowedCountries;
    public int DailyAuthCodeLimit => options.Value.DailyAuthCodeLimit;
    public decimal ProtectedAuthCodeFraction => options.Value.ProtectedAuthCodeFraction;
    public int DailyNewAuthCodeIpLimit => options.Value.DailyNewAuthCodeIpLimit;
    public int DailyAccountCodeLimit => options.Value.DailyAccountCodeLimit;
    public string? CountryOf(string e164)
    {
        try
        {
            var util = PhoneNumberUtil.GetInstance();
            return util.GetRegionCodeForNumber(util.Parse(e164, null)) is { Length: 2 } region ? region : null;
        }
        catch (NumberParseException) { return null; }
    }
    public Result ValidateNewDestination(LoginCodeDestination destination, IReadOnlyList<string> allowedCountries)
    {
        if (!IsEnabled || destination.Channel != "whatsapp") return LoginChannelErrors.Unavailable;
        try
        {
            var util = PhoneNumberUtil.GetInstance();
            var region = util.GetRegionCodeForNumber(util.Parse(destination.Value, null));
            return allowedCountries.Contains(region, StringComparer.Ordinal) ? Result.Success()
                : WhatsAppErrors.CountryNotAllowed;
        }
        catch (NumberParseException) { return WhatsAppErrors.CountryNotAllowed; }
    }
}
