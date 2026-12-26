using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// Cuenta las consultas de un contexto, para probar que una lectura no crece con sus filas (sin N+1): hace las mismas
/// consultas con una fila que con muchas. Se suma al host con <c>AddDbContext(options =&gt; options.AddInterceptors(...))</c>
/// y cuenta solo lo que lee <see cref="Target"/>, el contexto del alcance que se mide. <see cref="Commands"/> suma además lo que no
/// devuelve filas, como un bloqueo o una escritura.
/// </summary>
internal sealed class QueryCounter : DbCommandInterceptor
{
    private int count;
    private int commands;

    public DbContext? Target { get; set; }

    public int Count => Volatile.Read(ref count);

    public int Commands => Volatile.Read(ref commands);

    public void Reset()
    {
        Interlocked.Exchange(ref count, 0);
        Interlocked.Exchange(ref commands, 0);
    }

    public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData,
        InterceptionResult<DbDataReader> result)
    {
        Track(eventData);
        return result;
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
        CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        Track(eventData);
        return ValueTask.FromResult(result);
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData,
        InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (IsTarget(eventData)) Interlocked.Increment(ref commands);
        return ValueTask.FromResult(result);
    }

    private void Track(CommandEventData eventData)
    {
        if (!IsTarget(eventData)) return;
        Interlocked.Increment(ref count);
        Interlocked.Increment(ref commands);
    }

    private bool IsTarget(CommandEventData eventData) => Target is not null && ReferenceEquals(eventData.Context, Target);
}
