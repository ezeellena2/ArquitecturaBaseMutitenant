using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Wolverine;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>
/// Ejecutor único de todos los <see cref="IQueuedMessageConsumer{TMessage}"/> (ADR 0076 §4): abre un scope propio, entra
/// a la organización del mensaje con <see cref="ITenantScope.Enter(Guid)"/> antes de abrir cualquier conexión, posterga
/// sin gastar intento cuando falta el anillo de claves (<see cref="IKeyRingReadiness"/>), no reintenta un
/// <see cref="Result"/> fallido, sanea toda excepción antes de que Wolverine la persista y ejecuta
/// <see cref="IQueuedMessageConsumer{TMessage}.GiveUpAsync"/> en un scope propio en el último intento.
/// </summary>
public sealed partial class QueuedMessageRunner(
    IServiceScopeFactory scopeFactory,
    QueuedMessageCatalog catalog,
    IEnumerable<IKeyRingReadiness> keyRingReadiness,
    TimeProvider clock,
    IOptions<QueueOptions> options,
    ILogger<QueuedMessageRunner> logger)
{
    private static readonly Func<ILogger, Guid, IDisposable?> BeginTenantScope =
        LoggerMessage.DefineScope<Guid>("TenantId:{TenantId}");

    private readonly IKeyRingReadiness[] _keyRingChecks = [.. keyRingReadiness];

    public async Task ExecuteAsync<TMessage>(
        TMessage message,
        IMessageContext context,
        CancellationToken cancellationToken)
        where TMessage : class, IQueuedMessage
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(context);

        var definition = catalog.GetRequired(typeof(TMessage));
        var attempt = Math.Max(1, context.Envelope?.Attempts ?? 1);

        if (definition.RequiresKeyRing && !await IsKeyRingReadyAsync(cancellationToken))
        {
            if (context.Envelope is { Attempts: > 0 } envelope)
            {
                envelope.Attempts--;
            }

            var retrySeconds = options.Value.KeyRingRetrySeconds;
            LogKeyRingDeferred(logger, definition.Identity, message.TenantId, retrySeconds);
            await context.ReScheduleCurrentAsync(clock.GetUtcNow().AddSeconds(retrySeconds));
            return;
        }

        try
        {
            Result result;
            await using (var scope = scopeFactory.CreateAsyncScope())
            {
                using var tenantScope = message.TenantId is { } tenantId
                    ? scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId)
                    : null;

                var consumer = scope.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<TMessage>>();
                result = await consumer.ConsumeAsync(message, cancellationToken);
            }

            if (result.IsFailure)
            {
                LogBusinessFailure(logger, definition.Identity, attempt, message.TenantId, result.Error.Code);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            using (message.TenantId is { } tenantId ? BeginTenantScope(logger, tenantId) : null)
            {
                LogAttemptFailed(logger, definition.Identity, attempt, message.TenantId, exception.GetType().Name);
                ExceptionLog.Write(logger, definition.Identity, exception);
            }

            var maxAttempts = 1 + definition.RetryDelays.Count;
            if (attempt >= maxAttempts)
            {
                await RunGiveUpAsync(message, definition.Identity, cancellationToken);
            }

            throw new QueuedMessageFailedException(definition.Identity, exception.GetType().Name);
        }
    }

    private async Task<bool> IsKeyRingReadyAsync(CancellationToken cancellationToken)
    {
        foreach (var check in _keyRingChecks)
        {
            if (!await check.MatchesAsync(cancellationToken))
            {
                return false;
            }
        }

        return true;
    }

    private async Task RunGiveUpAsync<TMessage>(
        TMessage message,
        string identity,
        CancellationToken cancellationToken)
        where TMessage : class, IQueuedMessage
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            using var tenantScope = message.TenantId is { } tenantId
                ? scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId)
                : null;

            var consumer = scope.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<TMessage>>();
            await consumer.GiveUpAsync(message, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception giveUpException)
        {
            using (message.TenantId is { } tenantId ? BeginTenantScope(logger, tenantId) : null)
            {
                LogGiveUpFailed(logger, identity, message.TenantId, giveUpException.GetType().Name);
                ExceptionLog.Write(logger, identity + ".GiveUp", giveUpException);
            }
        }
    }

    [LoggerMessage(
        EventId = 7101,
        Level = LogLevel.Warning,
        Message = "Deferred queued message '{MessageIdentity}' (TenantId={TenantId}) for {RetrySeconds}s because key ring is not ready.")]
    private static partial void LogKeyRingDeferred(
        ILogger logger,
        string messageIdentity,
        Guid? tenantId,
        int retrySeconds);

    [LoggerMessage(
        EventId = 7102,
        Level = LogLevel.Warning,
        Message = "Queued message '{MessageIdentity}' finished without retry on attempt {Attempt} (TenantId={TenantId}, ErrorCode={ErrorCode}).")]
    private static partial void LogBusinessFailure(
        ILogger logger,
        string messageIdentity,
        int attempt,
        Guid? tenantId,
        string errorCode);

    [LoggerMessage(
        EventId = 7103,
        Level = LogLevel.Error,
        Message = "Queued message '{MessageIdentity}' failed on attempt {Attempt} (TenantId={TenantId}) with {ExceptionType}.")]
    private static partial void LogAttemptFailed(
        ILogger logger,
        string messageIdentity,
        int attempt,
        Guid? tenantId,
        string exceptionType);

    [LoggerMessage(
        EventId = 7104,
        Level = LogLevel.Error,
        Message = "GiveUpAsync for queued message '{MessageIdentity}' (TenantId={TenantId}) failed with {ExceptionType}.")]
    private static partial void LogGiveUpFailed(
        ILogger logger,
        string messageIdentity,
        Guid? tenantId,
        string exceptionType);
}
