using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Configuration.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Cada hora borra las cuentas cuya baja venció y reemplaza las copias compartidas cuya retención legal terminó. Son dos carriles de
/// <see cref="CleanupDrain"/>, de a una cuenta y de a una página: ni una falla ni un atraso de uno frena al otro. Cada reclamo, plan,
/// organización, cierre y retención va en su scope. El lease vence si se interrumpe el proceso, y otra corrida retoma.
/// </summary>
internal sealed partial class AccountDeletionJob(
    IServiceScopeFactory scopes,
    TimeProvider clock,
    ILogger<AccountDeletionJob> logger,
    IOptions<AccountDeletionOptions> options) : IScheduledJob
{
    public static string Id => "identity.account-deletion";

    public static string Cron => "5 * * * *";

    public async Task RunAsync(CancellationToken ct)
    {
        var accounts = 0;
        RetentionCursor? after = null;
        CleanupLane[] lanes =
        [
            async token => await DeleteNextAccountAsync(token) && ++accounts < options.Value.BatchSize,
            async token => (after = await ReplaceExpiredCopiesAsync(after, token)) is not null,
        ];
        await CleanupDrain.RunAllAsync(clock, lanes, exception => ExceptionLog.Write(logger, nameof(AccountDeletionJob), exception), ct);
    }

    /// <summary>Falso cuando no queda ninguna para tomar. La reserva ya quedó guardada: una que falla no vuelve en esta corrida.</summary>
    private async Task<bool> DeleteNextAccountAsync(CancellationToken ct)
    {
        var claimed = await InScopeAsync(service => service.ClaimNextAsync(ct));
        if (claimed.IsFailure) LogFailed(logger, claimed.Error.Code);
        if (claimed.IsFailure || claimed.Value is not { } claim) return false;
        await IsolateAsync(() => DeleteAccountAsync(claim, ct), ct);
        return true;
    }

    private async Task<Result> DeleteAccountAsync(AccountDeletionClaim claim, CancellationToken ct)
    {
        var planned = await InScopeAsync(service => service.PlanAsync(claim, ct));
        if (planned.IsFailure) return planned;
        foreach (var tenant in planned.Value.Tenants)
        {
            var processed = await InScopeAsync(service => service.ProcessTenantAsync(planned.Value, tenant, ct));
            if (processed.IsFailure) return processed;
        }

        return await InScopeAsync(service => service.CompleteAsync(planned.Value, ct));
    }

    /// <summary>Una página. El cursor pasa también por la que falla, que vuelve en la corrida siguiente.</summary>
    private async Task<RetentionCursor?> ReplaceExpiredCopiesAsync(RetentionCursor? after, CancellationToken ct)
    {
        var page = await InScopeAsync(service => service.ListExpiredRetentionsAsync(after, ct));
        if (page.IsFailure)
        {
            LogFailed(logger, page.Error.Code);
            return null;
        }

        foreach (var expired in page.Value.Items)
        {
            ct.ThrowIfCancellationRequested();
            await IsolateAsync(() => InScopeAsync(service => service.ProcessRetentionAsync(expired, ct)), ct);
        }

        return page.Value.Next;
    }

    private async Task IsolateAsync(Func<Task<Result>> step, CancellationToken ct)
    {
        try
        {
            var result = await step();
            if (result.IsFailure) LogFailed(logger, result.Error.Code);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            ExceptionLog.Write(logger, nameof(AccountDeletionJob), exception);
        }
    }

    private async Task<TResult> InScopeAsync<TResult>(Func<IAccountDeletionProcessingService, Task<TResult>> step)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await step(scope.ServiceProvider.GetRequiredService<IAccountDeletionProcessingService>());
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Account deletion processing failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}
