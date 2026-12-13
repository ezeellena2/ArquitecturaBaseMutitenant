using System.Data.Common;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// Graba cada comando SQL que corre dentro de un pedido HTTP a <c>/api</c>, con sus parámetros, para medir cuántas
/// consultas hace una ruta (<see cref="ConstantQueryCount"/>). Lo que corre fuera de un pedido (trabajos de fondo, la
/// preparación de datos) no cuenta. Se suma a un host propio con <see cref="Attach"/>.
/// </summary>
internal sealed class RequestSqlRecorder : DbCommandInterceptor
{
    private readonly List<Command> commands = [];
    private readonly HttpContextAccessor http = new();

    /// <summary>Un host de la misma base que <paramref name="factory"/> cuyo contexto pasa por este grabador.</summary>
    internal WebApplicationFactory<Program> Attach(WebApplicationFactory<Program> factory) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.ConfigureDbContext<ApplicationDbContext>(options => options.AddInterceptors(this))));

    /// <summary>Devuelve lo grabado desde la última llamada y empieza de cero.</summary>
    internal Command[] Take()
    {
        lock (commands)
        {
            Command[] result = [.. commands];
            commands.Clear();
            return result;
        }
    }

    public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData,
        InterceptionResult<DbDataReader> result)
    {
        Record(command, eventData);
        return result;
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
        CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        Record(command, eventData);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<object> ScalarExecuting(DbCommand command, CommandEventData eventData,
        InterceptionResult<object> result)
    {
        Record(command, eventData);
        return result;
    }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand command,
        CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken = default)
    {
        Record(command, eventData);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<int> NonQueryExecuting(DbCommand command, CommandEventData eventData,
        InterceptionResult<int> result)
    {
        Record(command, eventData);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command,
        CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Record(command, eventData);
        return ValueTask.FromResult(result);
    }

    /// <summary>
    /// Las tablas de las entidades marcadas con <see cref="IGrowsWithoutBound"/>, en la forma <c>esquema."Tabla"</c> del SQL de
    /// EF. Salen del modelo del contexto que ejecutó el primer comando grabado (KAN-726).
    /// </summary>
    internal IReadOnlySet<string> GrowingTables => growingTables ?? new HashSet<string>(StringComparer.Ordinal);

    private HashSet<string>? growingTables;

    private void Record(DbCommand command, CommandEventData eventData)
    {
        if (http.HttpContext?.Request.Path.StartsWithSegments("/api") != true) return;
        if (growingTables is null && eventData.Context is { } context) growingTables = GrowingTablesOf(context.Model);

        lock (commands)
            commands.Add(new(command.CommandText,
                [.. command.Parameters.Cast<NpgsqlParameter>().Select(parameter => parameter.Clone())]));
    }

    private static HashSet<string> GrowingTablesOf(IModel model) =>
    [
        .. model.GetEntityTypes()
            .Where(entity => typeof(IGrowsWithoutBound).IsAssignableFrom(entity.ClrType) && entity.GetTableName() is not null)
            .Select(entity => $"{entity.GetSchema() ?? "public"}.\"{entity.GetTableName()}\""),
    ];

    internal sealed record Command(string Sql, NpgsqlParameter[] Parameters);
}
