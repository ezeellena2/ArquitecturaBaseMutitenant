using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Wolverine;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>
/// Ejecutor único de todos los <see cref="IQueuedMessageConsumer{TMessage}"/> (ADR 0076 §4): con
/// <see cref="TenantJobRunner.RunInScopeAsync{TResult}"/> abre un scope propio antes de acceder a datos privados. Si el mensaje
/// exige la clase del tenant, la consulta antes en el directorio global. Posterga
/// sin gastar intento cuando falta el anillo de claves (<see cref="IKeyRingReadiness"/>), no reintenta un
/// <see cref="Result"/> fallido, sanea toda excepción antes de que Wolverine la persista y ejecuta
/// <see cref="IQueuedMessageConsumer{TMessage}.GiveUpAsync"/> en un scope propio en el último intento. Un mensaje con su
/// interruptor apagado en esta copia (<see cref="QueuedMessageCopySwitch"/>) no se consume: vuelve a la cola compartida para
/// otra copia, con un tope de devoluciones.
/// </summary>
public sealed partial class QueuedMessageRunner(
    TenantJobRunner tenantJobs,
    QueuedMessageCatalog catalog,
    IEnumerable<IKeyRingReadiness> keyRingReadiness,
    IEnumerable<QueuedMessageCopySwitch> copySwitches,
    TimeProvider clock,
    IOptions<QueueOptions> options,
    ILogger<QueuedMessageRunner> logger)
{
    private static readonly Func<ILogger, Guid, IDisposable?> BeginTenantScope =
        LoggerMessage.DefineScope<Guid>("TenantId:{TenantId}");

    /// <summary>La cabecera de transporte que cuenta las devoluciones de un mensaje que esta copia no consume.</summary>
    internal const string HandBackHeaderKey = "mt-copy-hand-backs";

    private readonly IKeyRingReadiness[] _keyRingChecks = [.. keyRingReadiness];
    private readonly HashSet<Type> _notConsumedHere = [.. copySwitches.Where(static value => !value.ConsumesHere).Select(static value => value.MessageType)];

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

        if (definition.RunsAsPlatform && message.TenantId is not null)
        {
            LogPlatformScopeRejected(logger, definition.Identity, attempt);
            throw new QueuedMessageFailedException(definition.Identity, "InvalidPlatformScope", isPermanentFailure: true);
        }

        if (_notConsumedHere.Contains(typeof(TMessage)))
        {
            await HandBackAsync(message, definition.Identity, context);
            return;
        }

        if (definition.RequiresKeyRing && !await _keyRingChecks.AllMatchAsync(cancellationToken))
        {
            await DeferForKeyRingAsync(message, definition.Identity, context);
            return;
        }

        try
        {
            var result = await RunInScopeAsync(message.TenantId, definition,
                (services, ct) => services.GetRequiredService<IQueuedMessageConsumer<TMessage>>().ConsumeAsync(message, ct),
                cancellationToken);

            if (result.IsFailure)
            {
                LogBusinessFailure(logger, definition.Identity, attempt, message.TenantId, result.Error.Code);
                if (definition.RetriesFailures) throw new InvalidOperationException(result.Error.Code);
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
                await RunGiveUpAsync(message, definition, cancellationToken);
            }

            throw new QueuedMessageFailedException(definition.Identity, exception.GetType().Name);
        }
    }

    /// <summary>Sin el llavero de claves, el mensaje vuelve más tarde y el intento no cuenta.</summary>
    private async Task DeferForKeyRingAsync<TMessage>(TMessage message, string identity, IMessageContext context)
        where TMessage : class, IQueuedMessage
    {
        if (context.Envelope is { Attempts: > 0 } envelope)
        {
            envelope.Attempts--;
        }

        var retrySeconds = options.Value.KeyRingRetrySeconds;
        LogKeyRingDeferred(logger, identity, message.TenantId, retrySeconds);
        await context.ReScheduleCurrentAsync(clock.GetUtcNow().AddSeconds(retrySeconds));
    }

    /// <summary>
    /// La copia no consume este mensaje: lo manda otra vez a la cola compartida para que lo tome una copia que sí, en vez de
    /// confirmarlo sin hacer nada. Pasado el tope lo suelta; si ninguna copia lo consume, lo retoma el rescate por minuto.
    /// </summary>
    private async Task HandBackAsync<TMessage>(TMessage message, string identity, IMessageContext context)
        where TMessage : class, IQueuedMessage
    {
        var handBacks = 0;
        if (context.Envelope is { } envelope
            && envelope.TryGetHeader(HandBackHeaderKey, out var rawHandBacks)
            && int.TryParse(rawHandBacks, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
        {
            handBacks = parsed;
        }

        if (handBacks >= options.Value.CopySwitchHandBacks)
        {
            LogHandBackExhausted(logger, identity, handBacks);
            return;
        }

        LogHandedBack(logger, identity, handBacks + 1);
        await context.SendAsync(message, new DeliveryOptions().WithHeader(HandBackHeaderKey, VersionWireFormatter.Format(handBacks + 1L)));
    }

    private async Task RunGiveUpAsync<TMessage>(
        TMessage message,
        QueuedMessageDefinition definition,
        CancellationToken cancellationToken)
        where TMessage : class, IQueuedMessage
    {
        try
        {
            await RunInScopeAsync(message.TenantId, definition, async (services, ct) =>
                {
                    await services.GetRequiredService<IQueuedMessageConsumer<TMessage>>().GiveUpAsync(message, ct);
                    return Result.Success();
                },
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception giveUpException)
        {
            using (message.TenantId is { } tenantId ? BeginTenantScope(logger, tenantId) : null)
            {
                LogGiveUpFailed(logger, definition.Identity, message.TenantId, giveUpException.GetType().Name);
                ExceptionLog.Write(logger, definition.Identity + ".GiveUp", giveUpException);
            }
        }
    }

    private Task<Result> RunInScopeAsync(Guid? tenantId, QueuedMessageDefinition definition,
        Func<IServiceProvider, CancellationToken, Task<Result>> consume, CancellationToken ct) => definition.ResolvesTenantKind
        ? tenantJobs.RunInResolvedScopeAsync(tenantId, consume, ct) : tenantJobs.RunInScopeAsync(tenantId, consume, ct);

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

    [LoggerMessage(
        EventId = 7105,
        Level = LogLevel.Error,
        Message = "Rejected RunsAsPlatform queued message '{MessageIdentity}' on attempt {Attempt} because TenantId was not null.")]
    private static partial void LogPlatformScopeRejected(
        ILogger logger,
        string messageIdentity,
        int attempt);

    [LoggerMessage(
        EventId = 7106,
        Level = LogLevel.Debug,
        Message = "Queued message '{MessageIdentity}' is not consumed by this copy; handed back to the shared queue ({HandBacks}).")]
    private static partial void LogHandedBack(
        ILogger logger,
        string messageIdentity,
        int handBacks);

    [LoggerMessage(
        EventId = 7107,
        Level = LogLevel.Debug,
        Message = "Queued message '{MessageIdentity}' is not consumed by this copy and reached {HandBacks} hand-backs; the minute rescue takes it over.")]
    private static partial void LogHandBackExhausted(
        ILogger logger,
        string messageIdentity,
        int handBacks);
}
