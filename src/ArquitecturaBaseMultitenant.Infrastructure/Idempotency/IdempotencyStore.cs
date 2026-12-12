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
    internal const int MaxCleanupBatches = 100;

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

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        await using (var expired = connection.CreateCommand())
        {
            expired.Transaction = transaction;
            expired.CommandText = """
                DELETE FROM platform."IdempotencyKeys"
                WHERE "TenantId" IS NOT DISTINCT FROM @tenant
                  AND "UserId" = @user AND "Key" = @key AND "ExpiresAtUtc" <= @now
                """;
            AddScope(expired, tenantId, userId, key);
            expired.Parameters.AddWithValue("now", nowUtc);
            await expired.ExecuteNonQueryAsync(cancellationToken);
        }

        var id = Guid.NewGuid();
        await using (var insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT INTO platform."IdempotencyKeys"
                  ("Id", "TenantId", "UserId", "Key", "BodyHash", "Route", "CreatedAtUtc", "ExpiresAtUtc")
                VALUES (@id, @tenant, @user, @key, @bodyHash, @route, @now, @expires)
                ON CONFLICT ("TenantId", "UserId", "Key") DO NOTHING
                RETURNING "Id"
                """;
            insert.Parameters.AddWithValue("id", id);
            AddScope(insert, tenantId, userId, key);
            insert.Parameters.AddWithValue("bodyHash", bodyHash);
            insert.Parameters.AddWithValue("route", route);
            insert.Parameters.AddWithValue("now", nowUtc);
            insert.Parameters.AddWithValue("expires", nowUtc.Add(_validity));
            if (await insert.ExecuteScalarAsync(cancellationToken) is Guid insertedId)
            {
                await transaction.CommitAsync(cancellationToken);
                return new IdempotencyReservation(insertedId, IdempotencyReservationState.Reserved);
            }
        }

        Guid existingId;
        bool sameRequest;
        int? responseStatusCode;
        string? responseBody;
        string? responseLocation;
        IdempotentReference? reference;
        await using (var existing = connection.CreateCommand())
        {
            existing.Transaction = transaction;
            existing.CommandText = """
                SELECT "Id", "BodyHash", "Route", "ResponseStatusCode", "ResponseBody", "ReferenceKind", "ReferenceId", "ResponseLocation"
                FROM platform."IdempotencyKeys"
                WHERE "TenantId" IS NOT DISTINCT FROM @tenant AND "UserId" = @user AND "Key" = @key
                """;
            AddScope(existing, tenantId, userId, key);
            await using var reader = await existing.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                throw new InvalidOperationException("An idempotency reservation disappeared during conflict resolution.");
            }

            existingId = reader.GetGuid(0);
            sameRequest = string.Equals(reader.GetString(1), bodyHash, StringComparison.Ordinal)
                && string.Equals(reader.GetString(2), route, StringComparison.Ordinal);
            responseStatusCode = reader.IsDBNull(3) ? null : reader.GetInt32(3);
            responseBody = reader.IsDBNull(4) ? null : reader.GetString(4);
            responseLocation = reader.IsDBNull(7) ? null : reader.GetString(7);
            reference = reader.IsDBNull(5) || reader.IsDBNull(6) || responseStatusCode is null ? null
                : new IdempotentReference(reader.GetString(5), reader.GetGuid(6), responseStatusCode.Value,
                    responseLocation);
        }

        await transaction.CommitAsync(cancellationToken);

        return sameRequest
            ? responseStatusCode is { } completedStatus
                ? new IdempotencyReservation(existingId, IdempotencyReservationState.Replay, completedStatus, responseBody, reference, responseLocation)
                : new IdempotencyReservation(existingId, IdempotencyReservationState.InProgress)
            : new IdempotencyReservation(existingId, IdempotencyReservationState.Reused);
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
        if (await command.ExecuteNonQueryAsync(cancellationToken) != 1)
            throw new InvalidOperationException("The durable transport reservation could not be completed.");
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
        CleanupExpiredAsync(CleanupBatchSize, MaxCleanupBatches, cancellationToken);

    internal async Task<int> CleanupExpiredAsync(int batchSize, int maxBatches, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(batchSize, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxBatches, 0);

        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        var totalDeleted = 0;

        for (var batch = 0; batch < maxBatches; batch++)
        {
            cancellationToken.ThrowIfCancellationRequested();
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
            var deleted = await command.ExecuteNonQueryAsync(cancellationToken);
            totalDeleted += deleted;
            if (deleted < batchSize) break;
        }

        return totalDeleted;
    }

    private static void AddScope(NpgsqlCommand command, Guid? tenantId, Guid userId, Guid key)
    {
        command.Parameters.AddWithValue("tenant", NpgsqlDbType.Uuid, (object?)tenantId ?? DBNull.Value);
        command.Parameters.AddWithValue("user", userId);
        command.Parameters.AddWithValue("key", key);
    }
}
