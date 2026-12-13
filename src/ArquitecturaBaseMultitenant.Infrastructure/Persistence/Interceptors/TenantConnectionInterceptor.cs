using System.Data;
using System.Data.Common;
using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Fija la sesión PostgreSQL cada vez que EF abre una conexión: el tenant y el tiempo máximo de cada sentencia. Dentro de un
/// pedido HTTP el tope es el de <see cref="DatabaseTimeoutOptions"/> (KAN-725); fuera de un pedido vuelve el valor por
/// defecto del rol, para que una conexión del pool que atendió un pedido no corte después a un trabajo de fondo. Una ruta con
/// <see cref="ILongRunningStatementsMetadata"/> (exportaciones e importaciones por planilla) usa el tope ampliado.
/// </summary>
internal sealed class TenantConnectionInterceptor(
    ITenantContext tenantContext,
    IHttpContextAccessor httpContextAccessor,
    IOptions<DatabaseTimeoutOptions> timeouts) : DbConnectionInterceptor
{
    // Sin tope de pedido, COALESCE toma el reset_val del rol: lo mismo que RESET statement_timeout, en la misma ida y vuelta.
    private const string SetSessionSql = """
        SELECT set_config('app.tenant_id', @tenant_id, false),
               set_config('statement_timeout',
                          COALESCE(@statement_timeout,
                                   (SELECT reset_val FROM pg_catalog.pg_settings WHERE name = 'statement_timeout')),
                          false)
        """;

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var command = CreateCommand(connection);
        command.ExecuteScalar();
    }

    public override async Task ConnectionOpenedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        await using var command = CreateCommand(connection);
        await command.ExecuteScalarAsync(cancellationToken);
    }

    private DbCommand CreateCommand(DbConnection connection)
    {
        var command = connection.CreateCommand();
        command.CommandText = SetSessionSql;
        AddText(command, "tenant_id", tenantContext.TenantId?.ToString("D") ?? string.Empty);
        AddText(command, "statement_timeout", RequestStatementTimeout(httpContextAccessor.HttpContext));
        return command;
    }

    // Una ruta que declara [LongRunningStatements] usa el tope de las planillas enteras; sin pedido, ninguno (el del rol).
    private string? RequestStatementTimeout(HttpContext? httpContext)
    {
        if (httpContext is null) return null;
        var seconds = httpContext.GetEndpoint()?.Metadata.GetMetadata<ILongRunningStatementsMetadata>() is null
            ? timeouts.Value.RequestStatementSeconds
            : timeouts.Value.LongRequestStatementSeconds;
        return (seconds * 1000).ToString(CultureInfo.InvariantCulture);
    }

    private static void AddText(DbCommand command, string name, string? value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.DbType = DbType.String;
        parameter.Value = value is null ? DBNull.Value : value;
        command.Parameters.Add(parameter);
    }
}
