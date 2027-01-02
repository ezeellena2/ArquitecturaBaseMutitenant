using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Uploads;
using ArquitecturaBaseMultitenant.Domain.Branding;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Controllers.Organization;

/// <summary>Da un lugar por persona y por copia antes de leer el logo o el ícono: abrir una imagen ocupa memoria.</summary>
internal sealed class BrandUploadSlotAttribute : UploadSlotAttribute
{
    internal const string Scope = "brand-image";

    // La imagen pesa hasta 1 MiB. El resto cubre la versión y las cabeceras del formulario.
    internal const long MaxMultipartBytes = 1024 * 1024 + 64 * 1024;
    private const int RetryAfterSeconds = 1;

    protected override long? MaxRequestBytes => MaxMultipartBytes;
    protected override Error TooLarge => BrandErrors.ImageTooLarge;
    protected override IActionResult TimedOut(HttpContext http) => FilterProblemResult.From(http, BrandErrors.UploadQueueFull(RetryAfterSeconds));
    protected override TimeSpan BodyTimeout(IServiceProvider services) => TimeSpan.FromMinutes(1);

    protected override Task<Result<IAsyncDisposable>> TakeAsync(IServiceProvider services, CancellationToken ct) =>
        UploadLease.TryTakeAsync(services, Scope, services.GetRequiredService<BrandUploadQueue>(),
            BrandErrors.UploadBusy(RetryAfterSeconds), BrandErrors.UploadQueueFull(RetryAfterSeconds), ct);
}

/// <summary>Las imágenes de marca que esta copia abre a la vez, con lugar para otras organizaciones.</summary>
internal sealed class BrandUploadQueue() : UploadQueue(concurrencyLimit: 2, queueLimit: 8, queuePerOrganization: 2);
