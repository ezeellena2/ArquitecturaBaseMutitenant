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

    /// <summary>
    /// Diez mil personas que empiezan dos conversaciones por día en su propio espacio, con dos consultas cada una. Son dos por dueño: el
    /// reparto en el que más pesa abrir cada alcance.
    /// </summary>
    [Fact(Explicit = true)]
    public Task Assistant_conversations_of_a_day_fit_in_one_run() => MeasureAsync<AssistantRetentionJob>(20_000, 4_000,
        """SELECT count(*) FROM tenant."AssistantConversations" """, async world =>
        {
            const string Number = "(1 + (n - 1) % 4000)";
            (string, string)[] owned =
            [
                ("ConversationId", $"md5('AssistantConversations' || {Number})::uuid"),
                ("TenantId", $"(@organizations)[1 + {Number} % cardinality(@organizations)]"),
            ];
            var createdAtUtc = World.UtcNow.AddDays(-31);
            var conversation = AssistantConversation.Create(Guid.CreateVersion7(), Access.Business, createdAtUtc);
            var message = AssistantMessage.Create(conversation.Id, "User", "Complete", "medición", createdAtUtc);
            var operation = AssistantDurableOperation.Create(conversation.OwnerUserId, Access.Business, Guid.CreateVersion7(), new string('a', 64),
                "/api/medicion", conversation.Id, "assistant.quick", 200, null, """{"texto":"medición"}""", "fixture", createdAtUtc);
            await world.SaveAsync(conversation, conversation.Activity, message, operation);
            await world.CopyAsync("tenant", "AssistantConversations", conversation.Id, 4_000, ("OwnerUserId", World.CopyId("Owner")));
            await world.CopyAsync("tenant", "AssistantConversationActivities", conversation.Id, 4_000, ("Id", World.CopyId("AssistantConversations")),
                ("OwnerUserId", World.CopyId("Owner")));
            await world.CopyAsync("tenant", "AssistantMessages", message.Id, 16_000, owned);
            await world.CopyAsync("tenant", "AssistantDurableOperations", operation.Id, 12_000,
                [.. owned, ("OwnerUserId", $"md5('Owner' || {Number})::uuid"), ("Key", "gen_random_uuid()")]);
        }, organizations: 2_000);
}
