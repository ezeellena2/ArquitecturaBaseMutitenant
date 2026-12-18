using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Npgsql;
using RabbitMQ.Client;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

internal sealed class RabbitMqDispatchSettings
{
    internal required string Origin { get; init; }
    internal required string Publisher { get; init; }
    internal required string Receiver { get; init; }
    internal required ConnectionFactory Broker { get; init; }

    internal static RabbitMqDispatchSettings Read(IConfiguration configuration, DatabaseConnections connections)
    {
        var app = new NpgsqlConnectionStringBuilder(connections.App);
        var origin = configuration["FileDispatch:Origin"];
        if (string.IsNullOrWhiteSpace(origin) || origin.Trim() != origin)
            throw new InvalidOperationException("FileDispatch:Origin is required.");

        return new RabbitMqDispatchSettings
        {
            Origin = origin,
            Publisher = ForRole(configuration.GetConnectionString("file-publisher"), "file_publisher", app),
            Receiver = ForRole(configuration.GetConnectionString("file-receiver"), "file_receiver", app),
            Broker = CreateBroker(configuration.GetConnectionString("file-broker"))
        };
    }

    private static string ForRole(string? raw, string role, NpgsqlConnectionStringBuilder app)
    {
        var db = new NpgsqlConnectionStringBuilder(raw);
        if (db.Username != role || db.Database != app.Database || db.Port != app.Port ||
            !string.Equals(db.Host, app.Host, StringComparison.OrdinalIgnoreCase) || db.Multiplexing)
            throw new InvalidOperationException($"RabbitMQ dispatch requires {role} on the application database.");
        return db.ConnectionString;
    }

    private static ConnectionFactory CreateBroker(string? raw)
    {
        if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri) || uri.Scheme is not ("amqp" or "amqps")
            || string.IsNullOrEmpty(uri.Host) || string.IsNullOrEmpty(uri.UserInfo))
            throw new InvalidOperationException("RabbitMQ dispatch requires an AMQP connection string.");
        return new ConnectionFactory { Uri = uri, AutomaticRecoveryEnabled = false };
    }

    internal async Task<bool> HasActiveRoutesAsync(IEnumerable<string> families, CancellationToken ct)
    {
        var names = families.Distinct(StringComparer.Ordinal).ToArray();
        await using var db = DatabaseConnections.ForRoleValidation(Publisher);
        await db.OpenAsync(ct);
        await using var check = new NpgsqlCommand("""
            SELECT count(*) FROM dispatch.routes WHERE family=ANY($1) AND origin=$2 AND rabbit
            """, db);
        check.Parameters.AddWithValue(names);
        check.Parameters.AddWithValue(Origin);
        return await check.ExecuteScalarAsync(ct) is long count && count == names.Length;
    }

    internal async Task VerifyOriginAsync(CancellationToken ct)
    {
        foreach (var connection in new[] { Publisher, Receiver })
        {
            await using var db = DatabaseConnections.ForRoleValidation(connection);
            await db.OpenAsync(ct);
            await using var check = new NpgsqlCommand("""
                SELECT EXISTS (SELECT FROM dispatch.dispatch_owner WHERE origin=$1)
                    AND NOT (SELECT rolsuper OR rolbypassrls FROM pg_roles WHERE rolname=current_user)
                """, db);
            check.Parameters.AddWithValue(Origin);
            if (await check.ExecuteScalarAsync(ct) is not true)
                throw new InvalidOperationException("Invalid RabbitMQ dispatch origin or privileged database role.");
        }
    }
}
