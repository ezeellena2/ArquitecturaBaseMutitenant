using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Retention;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>Cuánto limpian en una pasada los trabajos del Asistente.</summary>
public sealed partial class CleanupCapacityTests
{
    /// <summary>
    /// Diez mil personas con cuarenta consultas repartidas en ocho horas, con diez kilobytes de respuesta, y una pasada por hora. Cada
    /// persona consulta en su propio espacio: son cinco copias por organización, el reparto que menos junta en cada transacción.
    /// </summary>
    [Fact(Explicit = true)]
    public Task Assistant_copies_of_an_hour_fit_in_one_run() => MeasureAsync<AssistantSnapshotRetentionJob>(50_000, 5_000,
        """SELECT count(*) FROM platform."AssistantSnapshotRetentionIndices" """, async world =>
        {
            var createdAtUtc = World.UtcNow.AddHours(-25);
            var operation = AssistantDurableOperation.Create(Guid.CreateVersion7(), Access.Business, Guid.CreateVersion7(), new string('a', 64),
                "/api/medicion", Guid.CreateVersion7(), "assistant.quick", 200, null, """{"texto":"medición"}""", "fixture", createdAtUtc);
            var index = AssistantSnapshotRetentionIndex.Create(operation.Id, world.OrganizationIds[0], createdAtUtc);
            await world.SaveAsync(operation, index);
            await world.CopyAsync("tenant", "AssistantDurableOperations", operation.Id, 5_000, ("OwnerUserId", "gen_random_uuid()"),
                ("Key", "gen_random_uuid()"),
                // Un texto que no se comprime: ocupa lo mismo en el disco.
                ("SnapshotJson", "'{\"texto\":\"' || (SELECT string_agg(md5(n || '-' || part), '') FROM generate_series(1, 312) AS part) || '\"}'"));
            await world.CopyAsync("platform", "AssistantSnapshotRetentionIndices", index.Id, 5_000,
                ("OperationId", World.CopyId("AssistantDurableOperations")), ("ScopeTenantId", World.OrganizationOfCopy));
        }, organizations: 1_000);
}
