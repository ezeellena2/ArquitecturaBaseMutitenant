using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Configuration.Security;
using Npgsql;
using NpgsqlTypes;

namespace ArquitecturaBaseMultitenant.Infrastructure.Idempotency;

/// <summary>Reserva y completa claves idempotentes en transacciones PostgreSQL propias, fuera de la transacción del caso de uso. Permite reproducir la respuesta después de un corte del cliente y liberar la reserva ante un fallo del servidor.</summary>
public sealed class IdempotencyStore : IIdempotencyStore
{
    internal const int CleanupBatchSize = 5_000;

    private readonly TimeSpan _validity;
    private readonly string _connectionString;
    private readonly TimeProvider _timeProvider;

    public IdempotencyStore(string connectionString, TimeProvider timeProvider)
        : this(connectionString, timeProvider, TimeSpan.FromHours(new IdempotencyOptions().ValidityHours))
    {
    }

    /// <summary>Con la vigencia de Idempotency:ValidityHours (E9).</summary>
    public IdempotencyStore(string connectionString, TimeProvider timeProvider, TimeSpan validity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(validity, TimeSpan.Zero);
        _connectionString = connectionString;
        _timeProvider = timeProvider;
        _validity = validity;
    }

    /// <summary>Inserta la reserva antes de ejecutar la acción, en una transacción ajena al UoW.</summary>
    public async Task<IdempotencyReservation> ReserveAsync(
        Guid? tenantId,
        Guid userId,
        Guid key,
        string bodyHash,
        string route,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bodyHash);
        ArgumentException.ThrowIfNullOrWhiteSpace(route);
        if (key == Guid.Empty)
        {
            throw new ArgumentException("An idempotency key cannot be empty.", nameof(key));
        }

        // Otra petición puede liberar la clave, o vencer, entre el INSERT que la encuentra tomada y la lectura: se intenta una
        // vez más y, si vuelve a pasar, la clave está en disputa y el pedido responde como uno en curso.
        return await TryReserveAsync(tenantId, userId, key, bodyHash, route, cancellationToken)
            ?? await TryReserveAsync(tenantId, userId, key, bodyHash, route, cancellationToken)
            ?? new IdempotencyReservation(Guid.Empty, IdempotencyReservationState.InProgress);
    }

    /// <summary>Un intento en su propia transacción; null si la fila que impidió reservar ya no estaba al leerla.</summary>
    private async Task<IdempotencyReservation?> TryReserveAsync(
        Guid? tenantId,
        Guid userId,
        Guid key,
        string bodyHash,
        string route,
        CancellationToken cancellationToken)
    {
        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        await DeleteExpiredKeyAsync(transaction, tenantId, userId, key, nowUtc, cancellationToken);
        var reservation = await InsertAsync(transaction, tenantId, userId, key, bodyHash, route, nowUtc, cancellationToken)
            ?? await ReadExistingAsync(transaction, tenantId, userId, key, bodyHash, route, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return reservation;
    }

    private static async Task DeleteExpiredKeyAsync(NpgsqlTransaction transaction, Guid? tenantId, Guid userId, Guid key,
        DateTime nowUtc, CancellationToken cancellationToken)
    {
        await using var expired = CommandIn(transaction);
        expired.CommandText = """
            DELETE FROM platform."IdempotencyKeys"
            WHERE "TenantId" IS NOT DISTINCT FROM @tenant
              AND "UserId" = @user AND "Key" = @key AND "ExpiresAtUtc" <= @now
            """;
        AddScope(expired, tenantId, userId, key);
        expired.Parameters.AddWithValue("now", nowUtc);
        await expired.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>La reserva nueva, o null si la clave ya está tomada.</summary>
    private async Task<IdempotencyReservation?> InsertAsync(NpgsqlTransaction transaction, Guid? tenantId, Guid userId, Guid key,
        string bodyHash, string route, DateTime nowUtc, CancellationToken cancellationToken)
    {
        await using var insert = CommandIn(transaction);
        insert.CommandText = """
            INSERT INTO platform."IdempotencyKeys"
              ("Id", "TenantId", "UserId", "Key", "BodyHash", "Route", "CreatedAtUtc", "ExpiresAtUtc")
            VALUES (@id, @tenant, @user, @key, @bodyHash, @route, @now, @expires)
            ON CONFLICT ("TenantId", "UserId", "Key") DO NOTHING
            RETURNING "Id"
            """;
        insert.Parameters.AddWithValue("id", Guid.NewGuid());
        AddScope(insert, tenantId, userId, key);
        insert.Parameters.AddWithValue("bodyHash", bodyHash);
        insert.Parameters.AddWithValue("route", route);
        insert.Parameters.AddWithValue("now", nowUtc);
        insert.Parameters.AddWithValue("expires", nowUtc.Add(_validity));
        return await insert.ExecuteScalarAsync(cancellationToken) is Guid insertedId
            ? new IdempotencyReservation(insertedId, IdempotencyReservationState.Reserved)
            : null;
    }

    /// <summary>Lo que hay guardado en la clave, comparado con este pedido; null si la fila ya no está.</summary>
    private static async Task<IdempotencyReservation?> ReadExistingAsync(NpgsqlTransaction transaction, Guid? tenantId, Guid userId,
        Guid key, string bodyHash, string route, CancellationToken cancellationToken)
    {
        await using var existing = CommandIn(transaction);
        existing.CommandText = """
            SELECT "Id", "BodyHash", "Route", "ResponseStatusCode", "ResponseBody", "ReferenceKind", "ReferenceId", "ResponseLocation"
            FROM platform."IdempotencyKeys"
            WHERE "TenantId" IS NOT DISTINCT FROM @tenant AND "UserId" = @user AND "Key" = @key
            """;
        AddScope(existing, tenantId, userId, key);
        await using var reader = await existing.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) return null;

        var existingId = reader.GetGuid(0);
        if (!string.Equals(reader.GetString(1), bodyHash, StringComparison.Ordinal)
            || !string.Equals(reader.GetString(2), route, StringComparison.Ordinal))
            return new IdempotencyReservation(existingId, IdempotencyReservationState.Reused);
        if (reader.IsDBNull(3)) return new IdempotencyReservation(existingId, IdempotencyReservationState.InProgress);

        var status = reader.GetInt32(3);
        var body = reader.IsDBNull(4) ? null : reader.GetString(4);
        var location = reader.IsDBNull(7) ? null : reader.GetString(7);
        var reference = reader.IsDBNull(5) || reader.IsDBNull(6) ? null
            : new IdempotentReference(reader.GetString(5), reader.GetGuid(6), status, location);
        return new IdempotencyReservation(existingId, IdempotencyReservationState.Replay, status, body, reference, location);
    }

    public async Task CompleteReferenceAsync(Guid id, IdempotentReference reference, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reference);
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE platform."IdempotencyKeys"
            SET "ResponseStatusCode" = @status, "ResponseBody" = NULL,
                "ReferenceKind" = @kind, "ReferenceId" = @reference, "ResponseLocation" = @location
            WHERE "Id" = @id AND "ResponseStatusCode" IS NULL
            """;
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("status", reference.StatusCode);
        command.Parameters.AddWithValue("kind", reference.Kind);
        command.Parameters.AddWithValue("reference", reference.Id);
        command.Parameters.AddWithValue("location", NpgsqlDbType.Text, (object?)reference.Location ?? DBNull.Value);
        // Sin fila, otra copia ya la retomó: lo guardado vale igual, y quien la tiene encuentra el vínculo confirmado.
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>Se llama solo después de que terminó el UoW de la acción.</summary>
    public async Task CompleteAsync(Guid id, int statusCode, string responseBody, string? responseLocation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(responseBody);
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE platform."IdempotencyKeys"
            SET "ResponseStatusCode" = @status, "ResponseBody" = @body, "ResponseLocation" = @location
            WHERE "Id" = @id AND "ResponseStatusCode" IS NULL
            """;
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("status", statusCode);
        command.Parameters.AddWithValue("body", responseBody);
        command.Parameters.AddWithValue("location", NpgsqlDbType.Text, (object?)responseLocation ?? DBNull.Value);
        if (await command.ExecuteNonQueryAsync(cancellationToken) != 1)
        {
            throw new InvalidOperationException("The idempotency reservation could not be completed.");
        }
    }

    public async Task ReleaseAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM platform.\"IdempotencyKeys\" WHERE \"Id\" = @id";
        command.Parameters.AddWithValue("id", id);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<Guid?> TakeOverStaleAsync(Guid id, DateTime createdBeforeUtc, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE platform."IdempotencyKeys"
            SET "Id" = @next, "CreatedAtUtc" = @now
            WHERE "Id" = @id AND "ResponseStatusCode" IS NULL AND "CreatedAtUtc" <= @before AND "ExpiresAtUtc" > @now
            RETURNING "Id"
            """;
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("next", Guid.NewGuid());
        command.Parameters.AddWithValue("before", createdBeforeUtc);
        command.Parameters.AddWithValue("now", _timeProvider.GetUtcNow().UtcDateTime);
        return await command.ExecuteScalarAsync(cancellationToken) is Guid taken ? taken : null;
    }

    /// <summary>Lee una clave vigente sin reservarla; vencida no cuenta, porque la próxima reserva la borra.</summary>
    public async Task<IdempotencyKeyState?> FindAsync(Guid? tenantId, Guid userId, Guid key, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT "ResponseStatusCode", "Route", "ResponseLocation"
            FROM platform."IdempotencyKeys"
            WHERE "TenantId" IS NOT DISTINCT FROM @tenant AND "UserId" = @user AND "Key" = @key AND "ExpiresAtUtc" > @now
            """;
        AddScope(command, tenantId, userId, key);
        command.Parameters.AddWithValue("now", _timeProvider.GetUtcNow().UtcDateTime);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) return null;
        return new IdempotencyKeyState(reader.IsDBNull(0) ? null : reader.GetInt32(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2));
    }

    public Task<int> CleanupExpiredAsync(CancellationToken cancellationToken) =>
        CleanupExpiredAsync(CleanupBatchSize, cancellationToken);

    internal async Task<int> CleanupExpiredAsync(int batchSize, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(batchSize, 0);

        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            DELETE FROM platform."IdempotencyKeys"
            WHERE "Id" IN (
                SELECT "Id" FROM platform."IdempotencyKeys"
                WHERE "ExpiresAtUtc" <= @now
                ORDER BY "ExpiresAtUtc"
                LIMIT @batchSize
                FOR UPDATE SKIP LOCKED)
            """;
        command.Parameters.AddWithValue("now", _timeProvider.GetUtcNow().UtcDateTime);
        command.Parameters.AddWithValue("batchSize", batchSize);
        return await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static NpgsqlCommand CommandIn(NpgsqlTransaction transaction)
    {
        var command = transaction.Connection!.CreateCommand();
        command.Transaction = transaction;
        return command;
    }

    private static void AddScope(NpgsqlCommand command, Guid? tenantId, Guid userId, Guid key)
    {
        command.Parameters.AddWithValue("tenant", NpgsqlDbType.Uuid, (object?)tenantId ?? DBNull.Value);
        command.Parameters.AddWithValue("user", userId);
        command.Parameters.AddWithValue("key", key);
    }
}
