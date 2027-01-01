using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Uploads;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Helpdesk;

/// <summary>Acota por copia y organización el multipart antes de leerlo, incluso al calcular la huella idempotente.</summary>
internal sealed class HelpdeskUploadSlotAttribute : UploadSlotAttribute
{
    internal const string Scope = "helpdesk-request";

    // Un MiB extra cubre los campos de texto y las cabeceras del formulario.
    internal const long MaxMultipartBytes = (HelpdeskSettingsLimits.MaxCaptures * HelpdeskSettingsLimits.MaxCaptureMegabytes + 1L)
        * HelpdeskCapture.BytesPerMiB;

    protected override long? MaxRequestBytes => MaxMultipartBytes;
    protected override Error TooLarge => HelpdeskRequestErrors.FileTooLarge;
    protected override IActionResult TimedOut(HttpContext http) => FilterProblemResult.From(http, HelpdeskRequestErrors.UploadQueueFull);
    protected override TimeSpan BodyTimeout(IServiceProvider services) => TimeSpan.FromMinutes(2);

    protected override Task<Result<IAsyncDisposable>> TakeAsync(IServiceProvider services, CancellationToken ct) =>
        TakeSlotAsync(services, ct);

    internal static async Task<Result<IAsyncDisposable>> TakeSlotAsync(IServiceProvider services, CancellationToken ct)
    {
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
        wait.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            return await UploadLease.TryTakeAsync(services, Scope, services.GetRequiredService<HelpdeskUploadQueue>(),
                HelpdeskRequestErrors.UploadBusy, HelpdeskRequestErrors.UploadQueueFull, wait.Token);
        }
        catch (OperationCanceledException) when (wait.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            return HelpdeskRequestErrors.UploadQueueFull;
        }
    }
}

/// <summary>Limita las subidas simultáneas de esta copia y reserva lugar para otras organizaciones.</summary>
internal sealed class HelpdeskUploadQueue() : UploadQueue(concurrencyLimit: 2, queueLimit: 8, queuePerOrganization: 2);
