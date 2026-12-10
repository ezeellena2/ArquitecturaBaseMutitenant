using ArquitecturaBaseMultitenant.Api.Uploads;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Filters;

internal sealed class WhatsAppChatUploadOptions
{
    internal const string Section = "WhatsApp:ChatUploads";

    public int ConcurrencyLimit { get; set; } = 2;
    public int QueueLimit { get; set; } = 8;
    public int QueuePerOrganization { get; set; } = 2;
    public TimeSpan BodyTimeout { get; set; } = TimeSpan.FromSeconds(90);

    internal static bool IsValid(WhatsAppChatUploadOptions options) =>
        options.ConcurrencyLimit > 0 && options.QueueLimit >= 0
        && options.QueuePerOrganization > 0 && options.QueuePerOrganization <= Math.Max(1, options.QueueLimit)
        && options.BodyTimeout > TimeSpan.Zero && options.BodyTimeout <= TimeSpan.FromMinutes(5);
}

internal sealed class WhatsAppChatUploadQueue(IOptions<WhatsAppChatUploadOptions> options) :
    UploadQueue(options.Value.ConcurrencyLimit, options.Value.QueueLimit, options.Value.QueuePerOrganization);
