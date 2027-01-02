using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>Ejecuta trabajo técnico en un scope independiente por organización.</summary>
public sealed class TenantJobRunner(IServiceScopeFactory scopeFactory, ILogger<TenantJobRunner> logger)
{
    private static readonly AsyncLocal<TenantJobScope?> Ambient = new();

    /// <summary>El trabajo en curso, para saber de quién es una falla que se registra adentro. Nulo fuera de un trabajo.</summary>
    internal static TenantJobScope? Current => Ambient.Value;

    private static readonly Func<ILogger, Guid, IDisposable?> BeginTenantScope =
        LoggerMessage.DefineScope<Guid>("TenantId:{TenantId}");

    /// <summary>Obtiene las organizaciones activas fuera de sus scopes de trabajo.</summary>
    public async Task RunActiveBusinessesAsync(
        Func<IServiceProvider, CancellationToken, Task> job,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        IReadOnlyList<TenantRow> active;
        await using (var listingScope = scopeFactory.CreateAsyncScope())
        {
            active = await listingScope.ServiceProvider.GetRequiredService<ITenantReader>()
                .ListActiveBusinessesAsync(cancellationToken);
        }

        await RunAsync(active.Select(tenant => tenant.Id), job, cancellationToken);
    }

    /// <summary>
    /// Recorre todas las organizaciones, también las suspendidas y las cerradas: para la retención de datos personales,
    /// que no depende de que la organización esté activa (ADR 0062).
    /// </summary>
    public async Task RunBusinessesAsync(
        Func<IServiceProvider, CancellationToken, Task> job,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        IReadOnlyList<TenantRow> businesses;
        await using (var listingScope = scopeFactory.CreateAsyncScope())
        {
            businesses = await listingScope.ServiceProvider.GetRequiredService<ITenantReader>()
                .ListBusinessesAsync(cancellationToken);
        }

        await RunAsync(businesses.Select(tenant => tenant.Id), job, cancellationToken);
    }

    /// <summary>Ejecuta el trabajo en un scope propio de una organización y propaga cualquier falla al llamador.</summary>
    public Task RunForTenantAsync(
        Guid tenantId,
        Func<IServiceProvider, CancellationToken, Task> job,
        CancellationToken cancellationToken) =>
        RunInScopeAsync(tenantId, job, cancellationToken);

    /// <summary>
    /// Ejecuta el trabajo en un scope propio: con <paramref name="tenantId"/> entra a esa organización antes de abrir una
    /// conexión, y sin ella corre como Plataforma. Propaga cualquier falla al llamador.
    /// </summary>
    public async Task RunInScopeAsync(
        Guid? tenantId,
        Func<IServiceProvider, CancellationToken, Task> job,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        await RunInScopeAsync(tenantId, async (services, ct) =>
        {
            await job(services, ct);
            return true;
        }, cancellationToken);
    }

    /// <inheritdoc cref="RunInScopeAsync(Guid?, Func{IServiceProvider, CancellationToken, Task}, CancellationToken)"/>
    public async Task<TResult> RunInScopeAsync<TResult>(
        Guid? tenantId,
        Func<IServiceProvider, CancellationToken, Task<TResult>> job,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        cancellationToken.ThrowIfCancellationRequested();
        await using var scope = scopeFactory.CreateAsyncScope();
        using var tenantScope = tenantId is { } id
            ? scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(id)
            : null;
        // El valor vale para este trabajo y lo que inicia. Al volver, quien llamó conserva el suyo.
        Ambient.Value = new(tenantId);
        return await job(scope.ServiceProvider, cancellationToken);
    }

    /// <summary>
    /// El carril de una organización para <see cref="CleanupDrain"/>: cada lote en su scope propio. Una falla se registra con la
    /// organización y cierra solo su carril. Con <paramref name="rethrow"/> además se propaga, para quien junta las fallas.
    /// </summary>
    internal CleanupLane Lane(Guid tenantId, Func<IServiceProvider, CancellationToken, Task<bool>> batch, bool rethrow = false)
    {
        ArgumentNullException.ThrowIfNull(batch);
        return async ct =>
        {
            try
            {
                return await RunInScopeAsync(tenantId, batch, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                using var _ = BeginTenantScope(logger, tenantId);
                ExceptionLog.Write(logger, nameof(TenantJobRunner), ex);
                if (rethrow) throw;
                return false;
            }
        };
    }

    /// <summary>
    /// Un carril por cada organización que encuentra <paramref name="discover"/>, fuera de sus alcances, para
    /// <see cref="CleanupDrain.RunAllAsync"/>: la falla de una se propaga. Si no se puede saber cuáles son, devuelve un carril que
    /// falla con ese motivo: lo demás de la corrida se limpia igual y la falla queda a la vista.
    /// </summary>
    internal async Task<IReadOnlyList<CleanupLane>> DiscoverLanesAsync(
        Func<IServiceProvider, CancellationToken, Task<IReadOnlyList<Guid>>> discover,
        Func<IServiceProvider, CancellationToken, Task<bool>> batch,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(discover);
        try
        {
            var tenantIds = await RunInScopeAsync(null, discover, cancellationToken);
            return [.. tenantIds.Select(tenantId => Lane(tenantId, batch, rethrow: true))];
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return [_ => Task.FromException<bool>(exception)];
        }
    }

    /// <summary>Consulta el registro global antes de entrar a un ámbito que exige conocer la clase del tenant.</summary>
    internal async Task<Result> RunInResolvedScopeAsync(Guid? tenantId, Func<IServiceProvider, CancellationToken, Task<Result>> job,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        if (tenantId is not { } id) return await RunInScopeAsync(tenantId, job, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        await using var scope = scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        if (await services.GetRequiredService<ITenantReader>().FindByIdAsync(id, cancellationToken) is not { } tenant)
            return Result.Success();

        using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(id, tenant.Kind);
        return await job(services, cancellationToken);
    }

    /// <summary>
    /// Recorre cada organización en su propio scope. Una falla técnica se cuenta, se registra y no frena a las demás; la
    /// cancelación pedida en <paramref name="cancellationToken"/> sí se propaga.
    /// </summary>
    public Task<int> RunAsync(
        IEnumerable<Guid> tenantIds,
        Func<IServiceProvider, CancellationToken, Task> job,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        return RunEachAsync(tenantIds, (tenantId, ct) => RunForTenantAsync(tenantId, job, ct), cancellationToken);
    }

    /// <summary>Recorre las organizaciones descubiertas para un trabajo que requiere un ámbito Business confirmado.</summary>
    internal Task<int> RunResolvedBusinessesAsync(IEnumerable<Guid> tenantIds, Func<IServiceProvider, CancellationToken, Task> job,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        return RunEachAsync(tenantIds, (tenantId, ct) => RunInResolvedScopeAsync(tenantId, async (services, token) =>
        {
            if (services.GetRequiredService<ITenantContext>().TenantKind == TenantKind.Business) await job(services, token);
            return Result.Success();
        }, ct), cancellationToken);
    }

    private async Task<int> RunEachAsync(IEnumerable<Guid> tenantIds, Func<Guid, CancellationToken, Task> job,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tenantIds);

        var failures = 0;
        foreach (var tenantId in tenantIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await job(tenantId, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                using var _ = BeginTenantScope(logger, tenantId);
                ExceptionLog.Write(logger, nameof(TenantJobRunner), ex);
                failures++;
            }
        }

        return failures;
    }
}

/// <summary>Organización del trabajo en curso. Nula cuando corre como Plataforma.</summary>
internal sealed record TenantJobScope(Guid? TenantId);
