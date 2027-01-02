using System.Data;
using System.Data.Common;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Interceptors;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence;

/// <summary>Único límite de transacción y guardado de los casos de uso.</summary>
internal sealed partial class UnitOfWork(
    ApplicationDbContext dbContext,
    ITenantContext tenantContext,
    IRecentPlatformProofContext recentProofs,
    TimeProvider clock,
    ILogger<UnitOfWork> logger,
    Lazy<IMessageQueue?>? messageQueue = null,
    NoticeRecipientCollector? recipients = null,
    Lazy<IEnumerable<INoticeRecipientObserver>>? recipientObservers = null) : IUnitOfWork
{
    private IDbContextTransaction? _transaction;

    public async Task<TResult> ExecuteInTransactionAsync<TResult>(
        Func<CancellationToken, Task<TResult>> work,
        CommitPolicy policy,
        CancellationToken cancellationToken)
        where TResult : Result
    {
        ArgumentNullException.ThrowIfNull(work);
        policy.ThrowIfUndefined();

        if (_transaction is not null)
        {
            throw new InvalidOperationException("A use case cannot nest UnitOfWork transactions.");
        }

        if (dbContext.Database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException("A transaction from another owner is active in this scope.");
        }

        var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted, cancellationToken);
        _transaction = transaction;
        recipients?.Clear();
        var confirming = false;

        try
        {
            var tenantId = tenantContext.TenantId?.ToString("D") ?? string.Empty;
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT set_config('app.tenant_id', {tenantId}, true)", cancellationToken);
            if (recentProofs.RequiredSessionId is { } platformSessionId)
            {
                await RequireRecentProofAsync(platformSessionId, cancellationToken);
            }

            var result = await work(cancellationToken);
            if (!policy.Commits(result))
            {
                await RollbackAsync(transaction);
                return result;
            }

            await EnqueueOutboxSignalsAsync(cancellationToken);

            await dbContext.SaveChangesAsync(cancellationToken);
            await NotifyRecipientsAsync(cancellationToken);
            confirming = true;
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch (Exception exception)
        {
            await RollbackAsync(transaction);

            if (Translate(exception, confirming) is { } translated)
            {
                throw translated;
            }

            throw;
        }
        finally
        {
            _transaction = null;
            await transaction.DisposeAsync();
        }
    }

    /// <summary>La falla como la entiende un caso de uso; null si sale tal cual.</summary>
    private static Exception? Translate(Exception exception, bool confirming) => exception switch
    {
        DbUpdateConcurrencyException => new ConcurrencyConflictException("The row changed since it was read.", exception),
        // Cancelado con el commit ya pedido, sin que la base diga que lo deshizo: pudo haber guardado igual.
        OperationCanceledException canceled when confirming && !DatabaseFailure.IsRejectedByDatabase(exception) =>
            new CommitCanceledException("The commit was canceled before the database answered.", exception, canceled.CancellationToken),
        _ => ConstraintViolations.Translate(exception),
    };

    // DrainInBackground controla al consumidor local. Otra copia puede drenar las filas de este commit.
    // La reserva deja su propio aviso antes de la llamada externa. Si la copia cae, al vencer se concilia como
    // «Sin confirmar» sin repetir el envío. Un reintento guarda su nueva fecha y el aviso en el mismo commit.
    private async Task EnqueueOutboxSignalsAsync(CancellationToken ct)
    {
        var immediate = false;
        HashSet<DateTime>? dueDates = null;
        foreach (var entry in dbContext.ChangeTracker.Entries<OutboxMessage>())
        {
            if (entry.State == EntityState.Added) immediate = true;
            if (entry.State == EntityState.Modified && entry.Property(message => message.LeaseId).IsModified
                && (entry.Entity.LeaseExpiresAtUtc ?? entry.Entity.NextAttemptAtUtc) is { } dueUtc)
                (dueDates ??= []).Add(dueUtc);
        }
        if (!immediate && dueDates is null) return;
        if (EnabledQueue() is not { } queue) return;
        if (dueDates is not null)
        {
            foreach (var dueUtc in dueDates)
            {
                var delay = dueUtc - clock.GetUtcNow().UtcDateTime;
                if (delay > TimeSpan.Zero) await queue.SendAsync(new DrainOutbox(null), delay, ct);
                else immediate = true;
            }
        }
        if (immediate) await queue.SendAsync(new DrainOutbox(null), ct);
    }

    // El aviso de un módulo que nació sin a quién mandárselo espera este cambio: la señal que lo despierta se confirma con él.
    private async Task NotifyRecipientsAsync(CancellationToken ct)
    {
        if (recipients?.Take() is not { } change || recipientObservers is null || EnabledQueue() is null) return;
        foreach (var observer in recipientObservers.Value) await observer.OnRecipientsChangedAsync(change, ct);
    }

    private IMessageQueue? EnabledQueue() => messageQueue?.Value is { } queue and not DisabledMessageQueue ? queue : null;

    /// <summary>
    /// E9: una acción sensible de Plataforma vuelve a exigir, dentro de la transacción que escribe, la sesión vigente con
    /// el mismo sello y la prueba reciente. La sesión y la cuenta quedan bloqueadas para compartir hasta el commit: una
    /// revocación concurrente espera o ya ganó, y entonces la acción no se ejecuta.
    /// </summary>
    private async Task RequireRecentProofAsync(Guid platformSessionId, CancellationToken cancellationToken)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var proven = await dbContext.Database.SqlQuery<int>($"""
            SELECT 1 AS "Value" FROM identity."PlatformSessions" s
            JOIN identity."AspNetUsers" u ON u."Id" = s."UserId"
            WHERE s."Id" = {platformSessionId} AND s."RevokedAtUtc" IS NULL
              AND s."RecentProofUntilUtc" > {nowUtc} AND s."SecurityStamp" = u."SecurityStamp"
            FOR SHARE OF s, u
            """).ToListAsync(cancellationToken);
        if (proven.Count == 0)
        {
            throw new PlatformReauthenticationRequiredException();
        }
    }

    private async Task RollbackAsync(IDbContextTransaction transaction)
    {
        try
        {
            // El token del pedido ya puede estar cancelado: los locks se sueltan igual.
            await transaction.RollbackAsync(CancellationToken.None);
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            LogRollbackFailed(logger, exception.GetType().Name);
        }
        finally
        {
            dbContext.ChangeTracker.Clear();
        }
    }

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Rolling back a unit of work failed with {ExceptionType}")]
    private static partial void LogRollbackFailed(ILogger logger, string exceptionType);
}
