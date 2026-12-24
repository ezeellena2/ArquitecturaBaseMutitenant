using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Uploads;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

namespace ArquitecturaBaseMultitenant.Api.Modules.Assistant;

/// <summary>Admite las subidas del Inicio después de comprobar el cupo diario y mensual (ADR 0064 §2 y §4).</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
internal sealed class AssistantUploadSlotAttribute : UploadSlotAttribute
{
    internal const string Scope = "assistant-upload";
    private const int RetryAfterSeconds = 1;
    private const int MultipartOverheadBytes = 64 * 1024;
    internal const long MaxAttachmentMultipartBytes = AssistantTechnicalLimits.MaxAttachmentBytes + MultipartOverheadBytes;
    internal const long MaxAudioMultipartBytes = AssistantTechnicalLimits.MaxAudioBytes + MultipartOverheadBytes;

    protected override Error TooLarge => AssistantErrors.AttachmentTooLarge;

    protected override IActionResult TimedOut(HttpContext http) =>
        FilterProblemResult.From(http, AssistantErrors.AttachmentUploadTimedOut);

    protected override TimeSpan BodyTimeout(IServiceProvider services) =>
        services.GetService<AssistantUploadRequestSettings>()?.Snapshot is { } snapshot
            ? TimeSpan.FromSeconds(snapshot.UploadBodyTimeoutSeconds)
            : services.GetRequiredService<IOptions<AssistantOptions>>().Value.Uploads.BodyTimeout;

    protected override async Task<Result<IAsyncDisposable>> TakeAsync(IServiceProvider services, CancellationToken ct)
    {
        var admitted = await services.GetRequiredService<IAssistantUploadAdmission>().AdmitAsync(ct);
        if (admitted.IsFailure) return admitted.Error;
        var limiter = services.GetRequiredService<AssistantUploadLimiter>();
        if (services.GetService<IAssistantOperationsReader>() is { } operations)
        {
            var snapshot = await operations.ReadAsync(ct);
            services.GetRequiredService<AssistantUploadRequestSettings>().Snapshot = snapshot;
            limiter.Configure(snapshot.UploadConcurrencyLimit, snapshot.UploadQueueLimit, snapshot.UploadQueuePerOrganization, snapshot.Version);
        }
        return await UploadLease.TryTakeAsync(services, Scope, limiter,
            AssistantErrors.AttachmentUploadBusy(RetryAfterSeconds), AssistantErrors.AttachmentUploadQueueFull(RetryAfterSeconds), ct);
    }
}

internal sealed class AssistantUploadRequestSettings
{
    internal AssistantOperationsResponse? Snapshot { get; set; }
}
