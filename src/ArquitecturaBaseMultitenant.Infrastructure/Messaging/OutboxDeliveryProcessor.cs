using ArquitecturaBaseMultitenant.Application.Configuration.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
namespace ArquitecturaBaseMultitenant.Infrastructure.Messaging;

/// <summary>
/// Orquesta vencimiento en bloque, commit del claim, transporte sin transacción y commit del receipt en scopes separados (ADR 0066):
/// <list type="bullet">
/// <item>antes de reclamar, vence en bloque las filas sin lease con <c>DiscardAfterUtc</c> vencido y notifica observadores en transacción aparte;</item>
/// <item>si el apagado llega antes de llamar al transporte, la reserva vuelve a pendiente sin gastar el intento;</item>
/// <item>lo que falla antes de llamar al transporte (abrir el payload) vuelve a pendiente con su espera;</item>
/// <item>una excepción durante la llamada deja el mensaje «Sin confirmar»: pudo haber salido;</item>
/// <item>el apagado no corta un transporte iniciado: lo acota la espera propia del canal, que con la confirmación cabe en
/// el apagado del host (<see cref="OutboxOptionsValidator"/>).</item>
/// </list>
/// </summary>
internal sealed class OutboxDeliveryProcessor(IServiceScopeFactory scopes, IPayloadProtector protector,
    TimeProvider clock, IOptions<OutboxOptions> options, ILogger<OutboxDeliveryProcessor> logger,
    TenantJobRunner? tenantRunner = null)
{
    internal const string NotStartedCode = "Outbox.Delivery.NotStarted";
    internal const string TransportFailedCode = "Outbox.Transport.Failed";

    internal async Task<int> ProcessOnceAsync(IReadOnlyCollection<IChannelSender> senders, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var keys = senders.Select(static value => value.Key).ToArray();
        await ExpireDueAsync(keys, shouldCutOff: null, ct);
        return await DeliverOneAsync(senders, keys, ct);
    }

    internal async Task<bool> ExpireDueAsync(string[] keys, Func<bool>? shouldCutOff, CancellationToken ct)
    {
        if (keys.Length == 0 || !await HasExpiredAsync(keys, ct))
        {
            return false;
        }

        var batchCount = 0;
        while (!ct.IsCancellationRequested)
        {
            if (batchCount > 0 && shouldCutOff?.Invoke() == true)
            {
                return true;
            }

            IReadOnlyList<OutboxExpiredMessage> expiredBatch;
            HashSet<string> observedChannels;
            TenantJobRunner? resolvedRunner;
            await using (var expireScope = scopes.CreateAsyncScope())
            {
                expiredBatch = (await expireScope.ServiceProvider.GetRequiredService<IOutboxDispatchService>()
                    .ExpireNextBatchAsync(keys, ct)).Value;
                if (expiredBatch.Count == 0)
                {
                    return false;
                }

                observedChannels = expireScope.ServiceProvider.GetServices<IOutboxDeliveryObserver>()
                    .Select(static observer => observer.Key)
                    .ToHashSet(StringComparer.Ordinal);
                resolvedRunner = tenantRunner ?? expireScope.ServiceProvider.GetService<TenantJobRunner>();
            }

            batchCount++;
            if (observedChannels.Count == 0)
            {
                continue;
            }

            foreach (var item in expiredBatch)
            {
                if (!observedChannels.Contains(item.Channel))
                {
                    continue;
                }

                await RecordExpiredItemAsync(item, resolvedRunner, ct);
            }
        }

        return false;
    }

    internal async Task<int> DeliverOneAsync(IReadOnlyCollection<IChannelSender> senders, string[] keys, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        OutboxDispatchClaim? claim;
        await using (var scope = scopes.CreateAsyncScope())
            claim = (await scope.ServiceProvider.GetRequiredService<IOutboxDispatchService>()
                .ClaimNextAsync(keys, ct)).Value;
        if (claim is null) return 0;
        if (ct.IsCancellationRequested)
        {
            // Se apagó entre la reserva y el envío: no salió nada, y le toca enseguida a otra copia.
            await SettleAsync((service, token) => service.ReleaseAsync(claim.MessageId, claim.LeaseId, token));
            ct.ThrowIfCancellationRequested();
        }
        OutboxDeliveryReceipt receipt;
        IChannelSender sender;
        string payload;
        try
        {
            sender = senders.Single(value => value.Key == claim.Channel);
            payload = protector.Unprotect(claim.EncryptedPayload);
        }
        catch (Exception exception)
        {
            Log(claim.MessageId, exception);
            await CompleteAsync(claim, OutboxDeliveryReceipt.Rejected(NotStartedCode, retryable: true));
            return 1;
        }
        // Stop frena el siguiente claim; no cancela un transporte iniciado que pudo ser aceptado.
        using var delivery = new CancellationTokenSource(options.Value.DeliveryTimeoutFor(claim.Channel), clock);
        try
        {
            if (sender is IChannelReceiptSender receiptSender)
                receipt = await receiptSender.SendWithReceiptAsync(payload, claim.TenantId, claim.MessageId, claim.LeaseId, delivery.Token);
            else
            {
                await sender.SendAsync(payload, delivery.Token);
                receipt = OutboxDeliveryReceipt.Accepted();
            }
        }
        catch (Exception exception)
        {
            // El transporte ya empezó: no se sabe si salió, y repetirlo podría mandarlo dos veces.
            Log(claim.MessageId, exception);
            receipt = OutboxDeliveryReceipt.Uncertain(TransportFailedCode);
        }
        if (receipt.IsAccepted)
            await SettleAsync((service, token) => service.CompleteAcceptedAsync(claim, receipt, payload, token), claim.TenantId);
        else
            await CompleteAsync(claim, receipt);
        return 1;
    }

    private async Task<bool> HasExpiredAsync(string[] keys, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        return scope.ServiceProvider.GetService<IOutboxDispatchStore>() is { } store
            && await store.HasExpiredAsync(keys, ct);
    }

    private async Task RecordExpiredItemAsync(OutboxExpiredMessage item, TenantJobRunner? runner, CancellationToken ct)
    {
        using var completion = new CancellationTokenSource(TimeSpan.FromSeconds(options.Value.CompletionTimeoutSeconds), clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, completion.Token);
        try
        {
            if (runner is not null)
            {
                await runner.RunInScopeAsync(item.TenantId, async (services, token) =>
                {
                    await services.GetRequiredService<IOutboxDispatchService>()
                        .RecordExpiredAsync(item.Channel, item.MessageId, item.ExpiredAtUtc, token);
                }, linked.Token);
                return;
            }

            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IOutboxDispatchService>()
                .RecordExpiredAsync(item.Channel, item.MessageId, item.ExpiredAtUtc, linked.Token);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Log(item.MessageId, exception);
        }
    }

    private Task CompleteAsync(OutboxDispatchClaim claim, OutboxDeliveryReceipt receipt) =>
        SettleAsync((service, token) => service.CompleteAsync(claim.MessageId, claim.LeaseId, receipt, token));

    /// <summary>Anotar el resultado tiene su propio plazo, independiente del apagado.</summary>
    private async Task SettleAsync(Func<IOutboxDispatchService, CancellationToken, Task> settle, Guid? tenantId = null)
    {
        using var completion = new CancellationTokenSource(TimeSpan.FromSeconds(options.Value.CompletionTimeoutSeconds), clock);
        if (tenantId is { } organization && tenantRunner is not null)
        {
            await tenantRunner.RunForTenantAsync(organization, (services, token) =>
                settle(services.GetRequiredService<IOutboxDispatchService>(), token), completion.Token);
            return;
        }

        await using var scope = scopes.CreateAsyncScope();
        await settle(scope.ServiceProvider.GetRequiredService<IOutboxDispatchService>(), completion.Token);
    }

    private void Log(Guid messageId, Exception exception)
    {
        using var logScope = logger.BeginScope(new Dictionary<string, object> { ["MessageId"] = messageId });
        ExceptionLog.Write(logger, nameof(OutboxDeliveryProcessor), exception);
    }
}
