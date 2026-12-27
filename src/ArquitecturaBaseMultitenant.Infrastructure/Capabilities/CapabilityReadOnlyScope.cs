using System.Data;
using System.Data.Common;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Infrastructure.Capabilities;

/// <summary>
/// ADR 0068 §5, subido al núcleo por la ADR 0074: cada capacidad o fuente corre en un alcance de DI nuevo, con su propio
/// contexto de EF. En el worker entra con el mismo actor que el worker ya revalidó; en una petición, con la organización que
/// fijó su acceso (el claim, ya comprobado por el middleware) y la persona de su identidad firmada. Nunca hereda un
/// <c>ITenantScope.Enter</c> técnico ni lo usa. La transacción es <c>READ ONLY</c>, con un <c>statement_timeout</c> local que
/// muere con ella, y siempre se deshace: lo que quede en memoria se descarta con el alcance.
/// </summary>
internal sealed partial class CapabilityReadOnlyScope(IServiceScopeFactory scopes, IExecutionActorContext actors,
    TenantContext tenant, ICurrentUser user, ITenantReader tenants, ILogger<CapabilityReadOnlyScope> logger)
    : ICapabilityReadOnlyScope, IChannelCapabilityReadOnlyScope, ILinkedChannelCapabilityReadOnlyScope
{
    private static readonly int StatementTimeoutMilliseconds = (int)CapabilityLimits.StatementTimeout.TotalMilliseconds;

    public async Task<TResult> RunAsync<TService, TResult>(Func<TService, CancellationToken, Task<TResult>> work,
        CancellationToken cancellationToken) where TService : notnull
    {
        ArgumentNullException.ThrowIfNull(work);
        var actor = actors.Actor;
        if (actor is null && tenant.HasTechnicalScope)
            throw new InvalidOperationException("The capability read-only scope never inherits a technical tenant scope.");
        var access = actor is null ? tenant.AccessBinding : null;
        return await RunCoreAsync(work, actor, access, cancellationToken);
    }

    public async Task<TResult> RunForChannelAsync<TService, TResult>(Func<TService, CancellationToken, Task<TResult>> work,
        CancellationToken ct) where TService : notnull
    {
        ArgumentNullException.ThrowIfNull(work);
        EnsureChannelCaller();
        var access = await FindChannelTenantAsync(ct)
            ?? throw new InvalidOperationException("A queued channel capability requires an active business tenant.");
        return await RunCoreAsync(work, null, access, ct);
    }

    public async Task<Result<TResult>> RunForLinkedAccountAsync<TService, TResult>(Guid linkedAccountId,
        Func<TService, CancellationToken, Task<Result<TResult>>> work, CancellationToken ct) where TService : notnull
    {
        ArgumentNullException.ThrowIfNull(work);
        EnsureChannelCaller();
        if (linkedAccountId == Guid.Empty || await FindChannelTenantAsync(ct) is not { } access) return AccessErrors.Wrong;

        // La fábrica relee cuenta, membresía y preferencias en un scope hijo que todavía no tiene tenant ni transacción.
        await using var validation = scopes.CreateAsyncScope();
        var factory = validation.ServiceProvider.GetRequiredService<IExecutionActorFactory>();
        var actor = await factory.RevalidateAsync(new ExecutionActor(linkedAccountId, Access.Business, access.TenantId,
            string.Empty, string.Empty)
        { TenantKind = TenantKind.Business, Channel = CapabilityChannel.WhatsApp }, ct);
        return actor.IsSuccess ? await RunCoreAsync(work, actor.Value, null, ct) : actor.Error;
    }

    private void EnsureChannelCaller()
    {
        if (actors.Actor is not null || user.UserId is not null || user.Access is not null)
            throw new InvalidOperationException("A channel capability requires its validated business binding without an account.");
    }

    private async Task<(Guid TenantId, TenantKind Kind)?> FindChannelTenantAsync(CancellationToken ct)
    {
        if (tenant.AccessBinding is { Kind: TenantKind.Business } access)
            return access;

        if (!tenant.HasTechnicalScope || tenant.TenantKind == TenantKind.Personal || tenant.TenantId is not { } tenantId
            || await tenants.FindByIdAsync(tenantId, ct) is not { Kind: TenantKind.Business, Status: TenantStatus.Active })
            return null;
        return (tenantId, TenantKind.Business);
    }

    private async Task<TResult> RunCoreAsync<TService, TResult>(Func<TService, CancellationToken, Task<TResult>> work,
        ExecutionActor? actor, (Guid TenantId, TenantKind Kind)? access, CancellationToken cancellationToken) where TService : notnull
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var entered = actor is null ? null : services.GetRequiredService<IExecutionActorScope>().Enter(actor);
        if (access is { } bound) services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(bound.TenantId, bound.Kind);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        try
        {
            // Primera sentencia de la transacción: desde acá PostgreSQL rechaza cualquier escritura (SQLSTATE 25006).
            await db.Database.ExecuteSqlAsync($"SET TRANSACTION READ ONLY", cancellationToken);
            // Local a la transacción (como SET LOCAL): no queda en la conexión cuando vuelve al pool.
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('statement_timeout', ({StatementTimeoutMilliseconds})::text, true)", cancellationToken);
            var tenantId = services.GetRequiredService<ITenantContext>().TenantId?.ToString("D") ?? string.Empty;
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.tenant_id', {tenantId}, true)", cancellationToken);
            return await work(services.GetRequiredService<TService>(), cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested && IsStatementTimeout(exception))
        {
            throw new CapabilityTimeoutException("A capability statement exceeded its statement timeout.", exception);
        }
        finally
        {
            try
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }
            catch (Exception exception) when (exception is DbException or InvalidOperationException)
            {
                LogRollbackFailed(logger, exception.GetType().Name);
            }
            finally
            {
                db.ChangeTracker.Clear();
                await transaction.DisposeAsync();
            }
        }
    }

    // El statement_timeout cancela la sentencia con 57014; el mismo código por un token cancelado queda afuera del filtro de quien llama.
    public bool IsStatementTimeout(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
            if (current is CapabilityTimeoutException or PostgresException { SqlState: PostgresErrorCodes.QueryCanceled }) return true;
        return false;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rolling back the capability read-only scope failed with {ExceptionType}")]
    private static partial void LogRollbackFailed(ILogger logger, string exceptionType);
}
