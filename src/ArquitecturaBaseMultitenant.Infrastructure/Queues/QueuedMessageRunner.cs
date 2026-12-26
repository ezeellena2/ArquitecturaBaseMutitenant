using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>
/// Ejecutor único de todos los <see cref="IQueuedMessageConsumer{TMessage}"/> (ADR 0076 §4): con
/// <see cref="TenantJobRunner.RunInScopeAsync{TResult}"/> abre un scope propio antes de acceder a datos privados. Si el mensaje
/// exige la clase del tenant, la consulta antes en el directorio global. Posterga
/// sin gastar intento cuando falta el anillo de claves (<see cref="IKeyRingReadiness"/>), respeta la política para un
/// <see cref="Result"/> fallido, registra solo el tipo de excepción y ejecuta
/// <see cref="IQueuedMessageConsumer{TMessage}.GiveUpAsync"/> en un scope propio en el último intento. Un mensaje con su
/// interruptor apagado en esta copia (<see cref="QueuedMessageCopySwitch"/>) queda en RabbitMQ para una copia habilitada.
/// </summary>
public sealed partial class QueuedMessageRunner(
    TenantJobRunner tenantJobs,
    IEnumerable<IKeyRingReadiness> keyRingReadiness,
    IEnumerable<QueuedMessageCopySwitch> copySwitches,
    ILogger<QueuedMessageRunner> logger)
{
    private static readonly Func<ILogger, Guid, IDisposable?> BeginTenantScope =
        LoggerMessage.DefineScope<Guid>("TenantId:{TenantId}");

    private readonly IKeyRingReadiness[] _keyRingChecks = [.. keyRingReadiness];
    private readonly Dictionary<Type, bool> _switches = copySwitches.GroupBy(entry => entry.MessageType)
        .ToDictionary(group => group.Key, group => group.All(entry => entry.ConsumesHere));

    internal IReadOnlyDictionary<string, bool> SharedSubscriptions(QueuedMessageCatalog catalog) =>
        catalog.All.Where(definition => definition.Queue == QueuesRegistration.WorkQueueName && _switches.ContainsKey(definition.MessageType))
            .ToDictionary(definition => definition.Identity, ConsumesHere, StringComparer.Ordinal);

    internal async Task<bool> CanDispatchAsync(QueuedMessageDefinition definition, CancellationToken ct)
    {
        try
        {
            return ConsumesHere(definition) && await IsReadyAsync(definition, ct);
        }
        catch (Exception error) when (!ct.IsCancellationRequested)
        {
            ExceptionLog.Write(logger, definition.Identity, error);
            return false;
        }
    }

    private bool ConsumesHere(QueuedMessageDefinition definition) => _switches.GetValueOrDefault(definition.MessageType, true);

    private async Task<bool> IsReadyAsync(QueuedMessageDefinition definition, CancellationToken ct) =>
        !definition.RequiresKeyRing || await _keyRingChecks.AllMatchAsync(ct);

    internal sealed record AttemptFailure(string ExceptionType, bool GiveUpFailed);

    // El transporte decide cómo reprogramar. Cada intento y su cierre tienen alcances propios.
    internal async Task<AttemptFailure?> RunAttemptAsync<TMessage>(
        TMessage message, QueuedMessageDefinition definition, int attempt, CancellationToken cancellationToken)
        where TMessage : class, IQueuedMessage
    {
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

            return null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            // Un proveedor puede traducir la cancelación en otra excepción. El transporte debe
            // resolver la interrupción antes de que un reintento ordinario repita una llamada.
            cancellationToken.ThrowIfCancellationRequested();
            using (message.TenantId is { } tenantId ? BeginTenantScope(logger, tenantId) : null)
            {
                LogAttemptFailed(logger, definition.Identity, attempt, message.TenantId, exception.GetType().Name);
                ExceptionLog.Write(logger, definition.Identity, exception);
            }

            var maxAttempts = 1 + definition.RetryDelays.Count +
                (message is IOrganizationTurnMessage || definition.IsDrainSignal ? 1 : 0);
            // Para RetryThenClose el receptor unifica excepción, vencimiento y caída con un plazo de cierre propio.
            var giveUpFailed = attempt >= maxAttempts && definition.OnInterruption != QueuedMessageInterruption.RetryThenClose
                && !await RunGiveUpAsync(message, definition, cancellationToken);
            return new AttemptFailure(exception.GetType().Name, giveUpFailed);
        }
    }

    /// <summary>
    /// Un intento cortado por tiempo no deja ninguna excepción: sin esto, un mensaje que nunca entra en su plazo se repetiría sin que nadie lo vea.
    /// </summary>
    internal void ReportTimeCut(QueuedMessageDefinition definition, int attempt, Guid? tenantId, TimeSpan allowed)
    {
        using (tenantId is { } id ? BeginTenantScope(logger, id) : null)
            LogTimeCut(logger, definition.Identity, attempt, tenantId, allowed.TotalSeconds);
    }

    // Solo después de confirmar el cierre. La reserva comprueba el ID y el carril del dueño.
    internal async Task ReleaseTurnAsync(IOrganizationTurnMessage turn, QueuedMessageDefinition definition, CancellationToken ct)
    {
        if (turn.TurnId is null) return;
        try
        {
            await RunInScopeAsync(turn.TenantId, definition, async (services, token) =>
            {
                await services.GetRequiredService<IOrganizationTurnQueue>().ReleaseAsync(turn, token);
                return Result.Success();
            }, ct);
        }
        catch (Exception error) when (!ct.IsCancellationRequested)
        {
            // La reserva también caduca si el almacén no está disponible durante el cierre.
            LogGiveUpFailed(logger, definition.Identity, turn.TenantId, error.GetType().Name);
        }
    }

    internal async Task<bool> RunGiveUpAsync<TMessage>(
        TMessage message,
        QueuedMessageDefinition definition,
        CancellationToken cancellationToken)
        where TMessage : class, IQueuedMessage
    {
        try
        {
            var result = await RunInScopeAsync(message.TenantId, definition, async (services, ct) =>
                {
                    await services.GetRequiredService<IQueuedMessageConsumer<TMessage>>().GiveUpAsync(message, ct);
                    return Result.Success();
                },
                cancellationToken);
            return result.IsSuccess;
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

            return false;
        }
    }

    private Task<Result> RunInScopeAsync(Guid? tenantId, QueuedMessageDefinition definition,
        Func<IServiceProvider, CancellationToken, Task<Result>> consume, CancellationToken ct) => definition.ResolvesTenantKind
        ? tenantJobs.RunInResolvedScopeAsync(tenantId, consume, ct) : tenantJobs.RunInScopeAsync(tenantId, consume, ct);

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
        Message = "Queued message '{MessageIdentity}' ran out of time on attempt {Attempt} (TenantId={TenantId}): it has {AllowedSeconds} s.")]
    private static partial void LogTimeCut(
        ILogger logger,
        string messageIdentity,
        int attempt,
        Guid? tenantId,
        double allowedSeconds);
}
