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
/// organización, cierre y retención va en su scope. La reserva de la cuenta vence si se interrumpe el proceso, y su aviso la retoma.
/// </summary>
internal sealed partial class AccountDeletionRunner(
    IServiceScopeFactory scopes,
    ILogger<AccountDeletionRunner> logger) : IAccountDeletionRunner
{
    public async Task DeleteAccountAsync(Guid userId, CancellationToken ct)
    {
        // Si falla el reclamo no quedó nada a medias, y la cola repite este mismo aviso.
        if ((await InScopeAsync(service => service.ClaimAsync(userId, ct))).Value is not { } claim) return;
        if (!await TryAsync(() => DeleteClaimedAsync(claim, ct), ct)) await PostponeAsync(service => service.PostponeAsync(claim, ct));
    }

    public async Task ReplaceRetainedCopiesAsync(Guid consumerTenantId, CancellationToken ct)
    {
        for (RetentionCursor? after = null; ;)
        {
            // El cursor pasa también por la que falla: se intenta una vez por aviso.
            var page = (await InScopeAsync(service => service.ListExpiredRetentionsAsync(consumerTenantId, after, ct))).Value;
            var failed = new List<ConsumerDataRetentionRow>();
            foreach (var expired in page.Items)
                if (!await TryAsync(() => InScopeAsync(service => service.ProcessRetentionAsync(expired, ct)), ct)) failed.Add(expired);
            if (failed.Count > 0) await PostponeAsync(service => service.PostponeRetentionsAsync(failed, ct));
            if (page.Next is not { } next) return;
            after = next;
        }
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

    /// <summary>Falso si falló: queda en el registro y quien llama deja el próximo intento. La cancelación sí sale.</summary>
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

    private async Task PostponeAsync(Func<IAccountDeletionProcessingService, Task<Result>> postpone)
    {
        var postponed = await InScopeAsync(postpone);
        if (postponed.IsFailure) LogFailed(logger, postponed.Error.Code);
    }

    private async Task<TResult> InScopeAsync<TResult>(Func<IAccountDeletionProcessingService, Task<TResult>> step)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await step(scope.ServiceProvider.GetRequiredService<IAccountDeletionProcessingService>());
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Account deletion processing failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}
