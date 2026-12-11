using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Uploads;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Configuration;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms;

internal sealed class FormsEntryUploadSlotAttribute : UploadSlotAttribute
{
    internal const long MaxMultipartBytes = StructuredRecordFileLimits.ByteLength + FormFileLimits.BytesPerMiB;
    internal const string Scope = "forms-entry";
    private const int RetryAfterSeconds = 1;

    protected override long? MaxRequestBytes => MaxMultipartBytes;
    protected override Error TooLarge => FormEntryErrors.TooLarge;
    protected override IActionResult TimedOut(HttpContext http) => FilterProblemResult.From(http, FormEntryErrors.UploadTimedOut);
    protected override TimeSpan BodyTimeout(IServiceProvider services) =>
        services.GetRequiredService<IOptions<FormsOptions>>().Value.Uploads.BodyTimeout;
    protected override Task<Result<IAsyncDisposable>> TakeAsync(IServiceProvider services, CancellationToken ct) =>
        UploadLease.TryTakeAsync(services, Scope, services.GetRequiredService<FormsEntryUploadQueue>(),
            FormEntryErrors.UploadBusy(RetryAfterSeconds), FormEntryErrors.UploadQueueFull(RetryAfterSeconds), ct);
}

internal sealed class FormsEntryUploadQueue(IOptions<FormsOptions> options) :
    UploadQueue(options.Value.Uploads.ConcurrencyLimit, options.Value.Uploads.QueueLimit, options.Value.Uploads.QueuePerOrganization);
