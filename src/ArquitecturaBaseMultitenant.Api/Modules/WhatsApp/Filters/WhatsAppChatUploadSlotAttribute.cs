using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Uploads;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Filters;

[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
internal sealed class WhatsAppChatUploadSlotAttribute : UploadSlotAttribute
{
    // Deja lugar para las cabeceras y el texto del multipart además del documento más grande admitido por Meta.
    internal const long MaxMultipartBytes = WhatsAppChatFileBase.MaxBytes + 64 * 1024;
    internal const string Scope = "whatsapp-chat-upload";
    private const int RetryAfterSeconds = 1;

    protected override long? MaxRequestBytes => MaxMultipartBytes;
    protected override Error TooLarge => WhatsAppErrors.ChatUploadTooLarge(WhatsAppChatFileBase.MaxBytes);
    protected override IActionResult TimedOut(HttpContext http) =>
        FilterProblemResult.From(http, WhatsAppErrors.ChatUploadTimedOut);
    protected override TimeSpan BodyTimeout(IServiceProvider services) =>
        services.GetRequiredService<IOptions<WhatsAppChatUploadOptions>>().Value.BodyTimeout;
    protected override Task<Result<IAsyncDisposable>> TakeAsync(IServiceProvider services, CancellationToken ct) =>
        UploadLease.TryTakeAsync(services, Scope, services.GetRequiredService<WhatsAppChatUploadQueue>(),
            WhatsAppErrors.ChatUploadBusy(RetryAfterSeconds), WhatsAppErrors.ChatUploadQueueFull(RetryAfterSeconds), ct);
}
