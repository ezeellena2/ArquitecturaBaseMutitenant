using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Retention;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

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

    /// <summary>
    /// Quien hizo cincuenta consultas por día, el tope de fábrica, durante dos años y en una sola organización, todas hablando, y guardó mil
    /// quinientas conversaciones con un archivo cada una.
    /// </summary>
    [Fact(Explicit = true)]
    public async Task An_account_with_years_of_questions_is_deleted_within_one_notice()
    {
        const int Questions = 36_500;
        const int Conversations = 1_500;
        const string FirstOrganization = "(@organizations)[1]";
        await using var world = await World.StartAsync(organizations: 2);
        var (userId, _) = await world.RegisterMemberAsync();
        var usd = CurrencyCode.Create("USD").Value;
        var createdAtUtc = World.UtcNow.AddDays(-40);
        var price = AssistantPriceSnapshot.Create(Guid.CreateVersion7(), "medicion", "medicion-v1", new(.1m, usd), new(.5m, usd), new(.125m, usd),
            new(.2m, usd), new(.01m, usd), null, null, null, null, null, null);
        var operation = AssistantFinancialOperation.Create(Guid.CreateVersion7(), new(userId, Access.Business, world.OrganizationIds[0]),
            AssistantKeyFunding.PlatformKey, DateOnly.FromDateTime(createdAtUtc), 50, null, null, new(.01m, usd), price, null, createdAtUtc);
        operation.MarkInvoked();
        var call = AssistantFinancialCall.Create(operation.Id, 1, false, price, 1_000, 100, new(.01m, usd));
        call.FinalizeUsage();
        operation.Complete(createdAtUtc);
        var fact = AssistantUsageFact.Create(operation, call);
        await using (var scope = world.Factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(world.OrganizationIds[0], TenantKind.Business);
            Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                services.GetRequiredService<ApplicationDbContext>().AddRange(operation, call, fact);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        }

        await world.CopyAsync("platform", "AssistantFinancialOperations", operation.Id, Questions);
        await world.CopyAsync("tenant", "AssistantUsageFacts", fact.Id, Questions, ("TenantId", FirstOrganization),
            ("OperationId", World.CopyId("AssistantFinancialOperations")), ("CallId", "gen_random_uuid()"));

        var work = AssistantTurnWork.Create(Guid.CreateVersion7(), userId, Access.Business, world.OrganizationIds[0], TenantKind.Business, "es-AR", "UTC",
            null, price.ModelId, "medicion", "medium", AssistantKeyFunding.PlatformKey, createdAtUtc, createdAtUtc.AddMinutes(5));
        var conversation = AssistantConversation.Create(userId, Access.Business, createdAtUtc);
        var attachment = AssistantAttachment.Create(conversation.Id, "medicion.txt", "text/plain", "medicion-0", 3, createdAtUtc);
        await world.SaveAsync(work, conversation, conversation.Activity, attachment);
        await world.CopyAsync("platform", "AssistantTurnWorks", work.Id, Questions, ("Status", "'Complete'"));
        await world.CopyAsync("tenant", "AssistantConversations", conversation.Id, Conversations, ("TenantId", FirstOrganization));
        await world.CopyAsync("tenant", "AssistantConversationActivities", conversation.Id, Conversations, ("TenantId", FirstOrganization),
            ("Id", World.CopyId("AssistantConversations")));
        await world.CopyAsync("tenant", "AssistantAttachments", attachment.Id, Conversations, ("TenantId", FirstOrganization),
            ("ConversationId", World.CopyId("AssistantConversations")), ("StorageKey", "'medicion-' || n"));
        await AddRecordingsAsync();

        await MeasureDeletionAsync(world, userId, $"{Questions:N0} spoken questions and {Conversations:N0} files in one organization");

        async Task AddRecordingsAsync()
        {
            var recording = AssistantReleasedFiles.Recording("grabacion-0", userId, createdAtUtc, conversation.Id);
            await world.SaveAsync(recording);
            await world.CopyAsync("tenant", "StoredFiles", recording.OfType<StoredFile>().Single().Id, Questions, ("TenantId", FirstOrganization),
                ("StorageKey", "'grabacion-' || n"));
            await world.CopyAsync("tenant", "AssistantAudios", recording.OfType<AssistantAudio>().Single().Id, Questions, ("TenantId", FirstOrganization),
                ("RequestId", "gen_random_uuid()"), ("FileId", World.CopyId("StoredFiles")));
        }
    }
}
