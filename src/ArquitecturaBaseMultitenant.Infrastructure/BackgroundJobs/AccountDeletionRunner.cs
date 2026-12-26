using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Borra una cuenta cuya baja venció, o reemplaza las copias de un espacio personal cuya retención legal terminó. Cada reclamo, plan,
/// organización, cierre y retención va en su scope. La reserva de la cuenta vence si se interrumpe el proceso, y el aviso la retoma.
/// </summary>
internal sealed partial class AccountDeletionRunner(
    IServiceScopeFactory scopes,
    TimeProvider clock,
    ILogger<AccountDeletionRunner> logger) : IAccountDeletionRunner
{
    /// <summary>Lo menos que se espera para volver a mirar lo que otra transacción tenía tomado.</summary>
    internal static readonly TimeSpan BusyWait = TimeSpan.FromSeconds(30);

    /// <summary>Lo que se espera para volver a intentar lo que falló: no se abandona, y tampoco se insiste cada medio minuto.</summary>
    internal static readonly TimeSpan FailureWait = TimeSpan.FromHours(1);

    public async Task<DateTime?> DeleteAccountAsync(Guid userId, CancellationToken ct)
    {
        DateTime? retryAtUtc = null;
        var deleted = await TryAsync(async () =>
        {
            var reserved = await InScopeAsync(service => service.ClaimAsync(userId, ct));
            if (reserved.IsFailure) return reserved.Error;
            if (reserved.Value.Claim is { } claim) return await DeleteClaimedAsync(claim, ct);
            if (reserved.Value.RetryAtUtc is { } sinceUtc) retryAtUtc = NotBefore(sinceUtc);
            return Result.Success();
        }, ct);
        return deleted ? retryAtUtc : clock.GetUtcNow().UtcDateTime + FailureWait;
    }

    public async Task<DateTime?> ReplaceRetainedCopiesAsync(Guid consumerTenantId, CancellationToken ct)
    {
        var replaced = true;
        for (RetentionCursor? after = null; ;)
        {
            // El cursor pasa también por la que falla: se intenta una vez por aviso.
            var page = await ListExpiredAsync(consumerTenantId, after, ct);
            foreach (var expired in page.Items)
                replaced &= await TryAsync(() => InScopeAsync(service => service.ProcessRetentionAsync(expired, ct)), ct);
            if (page.Next is not { } next) break;
            after = next;
        }

        var left = await ListExpiredAsync(consumerTenantId, after: null, ct);
        return left.Items.Count == 0 ? null : clock.GetUtcNow().UtcDateTime + (replaced ? BusyWait : FailureWait);
    }

    private async Task<Result> DeleteClaimedAsync(AccountDeletionClaim claim, CancellationToken ct)
    {
        var planned = await InScopeAsync(service => service.PlanAsync(claim, ct));
        if (planned.IsFailure) return planned.Error;
        foreach (var tenant in planned.Value.Tenants)
        {
            var processed = await InScopeAsync(service => service.ProcessTenantAsync(planned.Value, tenant, ct));
            if (processed.IsFailure) return processed;
        }

        return await InScopeAsync(service => service.CompleteAsync(planned.Value, ct));
    }

    private async Task<ConsumerDataRetentionPage> ListExpiredAsync(Guid consumerTenantId, RetentionCursor? after, CancellationToken ct) =>
        (await InScopeAsync(service => service.ListExpiredRetentionsAsync(consumerTenantId, after, ct))).Value;

    /// <summary>Falso si falló: queda en el registro y quien llama vuelve más tarde. La cancelación sí sale.</summary>
    private async Task<bool> TryAsync(Func<Task<Result>> step, CancellationToken ct)
    {
        try
        {
            var result = await step();
            if (result.IsFailure) LogFailed(logger, result.Error.Code);
            return result.IsSuccess;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            ExceptionLog.Write(logger, nameof(AccountDeletionRunner), exception);
            return false;
        }
    }

    private DateTime NotBefore(DateTime sinceUtc)
    {
        var earliestUtc = clock.GetUtcNow().UtcDateTime + BusyWait;
        return sinceUtc > earliestUtc ? sinceUtc : earliestUtc;
    }

    private async Task<TResult> InScopeAsync<TResult>(Func<IAccountDeletionProcessingService, Task<TResult>> step)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await step(scope.ServiceProvider.GetRequiredService<IAccountDeletionProcessingService>());
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Account deletion processing failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}
