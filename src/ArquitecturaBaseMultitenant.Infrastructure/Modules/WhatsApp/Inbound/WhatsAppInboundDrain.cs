using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Inbound;

/// <summary>
/// Drena la cola durable de entrada de WhatsApp despertado por <see cref="DrainWhatsAppInbound"/> o por rescate (ADR 0076,
/// KAN-423). Conserva <c>SetFromAccess</c> por organización, <see cref="DrainGate"/> por réplica y corte a los 30 s que
/// reencola otra señal.
/// </summary>
internal sealed class WhatsAppInboundDrain(
    IServiceScopeFactory scopes,
    IOptions<WhatsAppOptions> options,
    IEnumerable<IKeyRingReadiness> keyRings,
    TimeProvider clock,
    ILogger<WhatsAppInboundDrain> logger) : IWhatsAppInboundDrain
{
    private const int BatchSize = 50;
    private const int MaxBatchesPerIteration = 20;

    private readonly DrainGate _gate = new();

    public Task DrainBackgroundAsync(CancellationToken cancellationToken) =>
        options.Value.ProcessInboundInBackground ? DrainAsync(cancellationToken) : Task.CompletedTask;

    public Task DrainAsync(CancellationToken cancellationToken) =>
        DrainWithCutoffAsync(cutoff: null, cancellationToken);

    internal async Task DrainWithCutoffAsync(TimeSpan? cutoff, CancellationToken cancellationToken)
    {
        var outcome = await _gate.RunAsync(clock, RunPassAsync, cancellationToken, cutoff);
        if (outcome == DrainGateOutcome.CutOff)
        {
            await using var scope = scopes.CreateAsyncScope();
            if (scope.ServiceProvider.GetService<IWhatsAppInboundDrainService>() is { } service)
            {
                var queued = await service.EnqueueSignalAsync(TimeSpan.Zero, cancellationToken);
                if (queued.IsFailure) throw new InvalidOperationException(queued.Error.Code);
            }
        }
    }

    public async Task<int> ProcessPendingAsync(CancellationToken cancellationToken)
    {
        var totalProcessed = 0;
        for (var batch = 0; batch < MaxBatchesPerIteration && !cancellationToken.IsCancellationRequested; batch++)
        {
            var (claimed, processed) = await ProcessBatchAsync(cancellationToken);
            totalProcessed += processed;
            if (claimed < BatchSize) return totalProcessed;
        }

        return totalProcessed;
    }

    internal Task<(int Claimed, int Processed)> ProcessBatchAsync(CancellationToken ct) =>
        ProcessBatchCoreAsync(shouldCutOff: null, ct);

    private async Task<bool> RunPassAsync(Func<bool> shouldCutOff, CancellationToken ct)
    {
        if (!await keyRings.AllMatchAsync(ct))
            throw new InvalidOperationException("WhatsApp inbound keys changed after dispatch.");

        for (var batch = 0; batch < MaxBatchesPerIteration && !ct.IsCancellationRequested; batch++)
        {
            if (batch > 0 && shouldCutOff())
            {
                return true;
            }

            var (claimed, _) = await ProcessBatchCoreAsync(shouldCutOff, ct);
            if (claimed < BatchSize)
            {
                if (shouldCutOff() && claimed > 0) return true;
                if (_gate.AnotherPassRequested) return false;

                // SKIP LOCKED puede ocultar la última fila. Solo se comprueba al terminar una señal real.
                await using var scope = scopes.CreateAsyncScope();
                var services = scope.ServiceProvider;
                if (!services.GetServices<IWhatsAppInboundConsumer>().Any()) return false;
                var nowUtc = clock.GetUtcNow().UtcDateTime;
                var next = await services.GetRequiredService<IWhatsAppMessageRepository>().FindInboundWakeupAsync(nowUtc, ct);
                if (next is null) return false;
                // Una entrada ya lista quedó bloqueada. Conservar los reintentos acotados de la entrega original.
                if (next <= nowUtc) throw new InvalidOperationException("WhatsApp inbound work is still locked.");
                var queued = await services.GetRequiredService<IWhatsAppInboundDrainService>().EnqueueSignalAsync(next.Value - nowUtc, ct);
                if (queued.IsFailure) throw new InvalidOperationException(queued.Error.Code);
                return false;
            }
        }

        return !ct.IsCancellationRequested;
    }

    private async Task<(int Claimed, int Processed)> ProcessBatchCoreAsync(Func<bool>? shouldCutOff, CancellationToken ct)
    {
        var claimed = 0;
        var processed = 0;
        for (var index = 0; index < BatchSize && !ct.IsCancellationRequested; index++)
        {
            if (index > 0 && shouldCutOff is not null && shouldCutOff())
            {
                break;
            }

            WhatsAppInboundClaim? claim;
            await using (var scope = scopes.CreateAsyncScope())
            {
                claim = (await scope.ServiceProvider.GetRequiredService<IWhatsAppInboundService>().ClaimAsync(ct)).Value;
            }

            if (claim is null) break;
            claimed++;
            try
            {
                var result = claim.IsFlowReply
                    ? await ProcessFlowReplyAsync(claim, ct)
                    : await ProcessAsync(claim, ct);
                if (result.IsSuccess) processed++;
                else await FailClaimAsync(claim, ct, result.Error);
            }
            catch (Exception exception) when (!ct.IsCancellationRequested)
            {
                using var logScope = logger.BeginScope(new Dictionary<string, object> { ["MessageId"] = claim.MessageId });
                ExceptionLog.Write(logger, nameof(WhatsAppInboundDrain), exception);
                await FailClaimAsync(claim, ct);
            }
        }

        return (claimed, processed);
    }

    private async Task<Result> ProcessAsync(WhatsAppInboundClaim claim, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        if (claim.OrganizationId is { } organizationId)
        {
            scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(organizationId, TenantKind.Business);
        }

        return await scope.ServiceProvider.GetRequiredService<IWhatsAppInboundService>().ProcessAsync(claim, ct);
    }

    private async Task<Result> ProcessFlowReplyAsync(WhatsAppInboundClaim claim, CancellationToken ct)
    {
        WhatsAppFlowReplyClaimResult claimedResult;
        await using (var claimScope = scopes.CreateAsyncScope())
        {
            if (claim.OrganizationId is { } orgId)
            {
                claimScope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(orgId, TenantKind.Business);
            }

            var claimed = await claimScope.ServiceProvider.GetRequiredService<IWhatsAppFlowReplyService>().ClaimAsync(claim, ct);
            if (claimed.IsFailure) return claimed.Error;
            claimedResult = claimed.Value;
        }

        if (claimedResult.PendingCapture is not { } pending)
        {
            return Result.Success();
        }

        Result<Application.Models.StructuredData.StructuredRecordReceipt> captured;
        await using (var captureScope = scopes.CreateAsyncScope())
        {
            captureScope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(pending.OrganizationId, TenantKind.Business);
            captured = pending.Files is { } files
                ? await captureScope.ServiceProvider.GetRequiredService<WhatsAppFlowFileCapture>().CaptureAsync(pending, files, ct)
                : await captureScope.ServiceProvider.GetRequiredService<IStructuredRecordSink>().CaptureAsync(pending.Capture, ct);
        }

        if (captured.IsFailure && captured.Error.Type is ErrorType.Failure or ErrorType.ServiceUnavailable)
        {
            return captured.Error;
        }

        await using var completeScope = scopes.CreateAsyncScope();
        completeScope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(pending.OrganizationId, TenantKind.Business);
        return await completeScope.ServiceProvider.GetRequiredService<IWhatsAppFlowReplyService>().CompleteAsync(pending, captured, ct);
    }

    private async Task FailClaimAsync(WhatsAppInboundClaim claim, CancellationToken ct, Error? error = null)
    {
        await using var failed = scopes.CreateAsyncScope();
        if (claim.IsFlowReply)
        {
            if (claim.OrganizationId is { } orgId)
            {
                failed.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(orgId, TenantKind.Business);
            }

            await failed.ServiceProvider.GetRequiredService<IWhatsAppFlowReplyService>().FailAsync(claim, ct, error);
            return;
        }

        await failed.ServiceProvider.GetRequiredService<IWhatsAppInboundService>().FailAsync(claim, ct);
    }
}
