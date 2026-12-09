using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppLoginCodeChannel(IWhatsAppChannelSettings settings, WhatsAppSettingsResolver configuration,
    IWhatsAppTemplateRenderer templates, IOutbox outbox, TimeProvider clock) : ILoginCodeChannel
{
    public string Key => "whatsapp";
    public LoginMethodType SupportedMethodType => LoginMethodType.Phone;
    public LoginAuditMethod AuditMethod => LoginAuditMethod.WhatsAppCode;
    public bool IsAvailable => settings.IsEnabled;
    public async ValueTask<bool> IsAvailableAsync(CancellationToken ct) => (await settings.GetSnapshotAsync(ct)).IsEnabled;
    public Task<IReadOnlyList<string>> CountriesAsync(CancellationToken ct) => configuration.AllowedCountriesAsync(ct);
    public string? ContactPhone => settings.ContactPhone;
    public async Task<Result> ValidateNewDestinationAsync(LoginCodeDestination destination, string? country, CancellationToken ct) =>
        await IsAvailableAsync(ct) ? settings.ValidateNewDestination(destination, await configuration.AllowedCountriesAsync(ct))
            : LoginChannelErrors.Unavailable;
    public async Task<string> RenderLoginCodeAsync(string destination, string code, int lifetimeMinutes, CultureProfile culture,
        CancellationToken ct) => JsonSerializer.Serialize(await templates.RenderCodeAsync(destination, code, lifetimeMinutes, culture, ct));
    // Un código contesta a quien lo pidió: sale antes que los avisos, detrás de lo anterior a ese número y con su vigencia en la cola (ADR 0066, KAN-471).
    public void EnqueueRenderedLoginCode(string payload, int lifetimeMinutes, Guid? userId = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(lifetimeMinutes, 1);
        if (!IsAvailable) return;
        var message = JsonSerializer.Deserialize<WhatsAppOutboundMessage>(payload)
            ?? throw new InvalidOperationException("A rendered WhatsApp code is required.");
        var discardAfterUtc = clock.GetUtcNow().UtcDateTime.AddMinutes(lifetimeMinutes);
        outbox.Enqueue(Key, payload, userId, message.QueueOptions(OutboxPriority.Reply, discardAfterUtc));
    }
    public Task EnqueueSignupAsync(string destination, string code, int lifetimeMinutes, CultureProfile culture,
        CancellationToken ct) => EnqueueVerificationAsync(null, destination, code, lifetimeMinutes, culture, ct);

    public async Task EnqueueVerificationAsync(Guid? userId, string destination, string code, int lifetimeMinutes,
        CultureProfile culture, CancellationToken ct)
    {
        if (!await IsAvailableAsync(ct)) return;
        EnqueueRenderedLoginCode(await RenderLoginCodeAsync(destination, code, lifetimeMinutes, culture, ct), lifetimeMinutes, userId);
    }
}
