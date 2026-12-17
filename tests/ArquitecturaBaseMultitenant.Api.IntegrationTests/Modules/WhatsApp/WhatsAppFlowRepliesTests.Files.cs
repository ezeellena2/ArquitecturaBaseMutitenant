using System.Net;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using NpgsqlTypes;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

public sealed partial class WhatsAppFlowRepliesTests
{
    private static readonly string ValidFileHash = new('a', 64);
    private const string FileQuestionLabel = "Fotos del pedido";

    [Fact]
    public async Task File_reply_retries_the_exact_receipt_and_discards_every_staged_file_on_integrity_failure()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        await VerifyInterruptedReceiptAsync(isolated);
        // El Up reconstruye un índice parcial CONCURRENTLY. Antes de hacerlo hay que cerrar
        // la réplica de prueba que espera el bloqueo del publicador con una instantánea anterior.
        await AssertFlowFilesMigrationRoundTripAsync(isolated);
    }

    private static async Task VerifyInterruptedReceiptAsync(ApiFactory isolated)
    {
        var clock = new AdvancingTimeProvider(TimeProvider.System.GetUtcNow());
        var cloud = new CapturingCloudHandler();
        var media = new FlowMediaFake();
        var intake = new FlowIntakeFake();
        await using var baseHost = CreateHost(isolated, new FakeGraph(), new PublishingFakeFlowClient(), cloud: cloud, clock: clock);
        await using var host = baseHost.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IWhatsAppMediaClient>();
            services.AddSingleton<IWhatsAppMediaClient>(media);
            services.RemoveAll<IFileIntake>();
            services.AddSingleton<IFileIntake>(intake);
        }));
        using var anonymous = TestClockCookies.Client(host, new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var ownerClient = TestClockCookies.Client(host, new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(isolated, host, ownerClient, Ct);
        await FormsTestData.EnableAsync(isolated, tenantId);
        clock.SyncToAtLeast(TimeProvider.System.GetUtcNow().AddSeconds(2));
        var phoneId = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(ownerClient, phoneId, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var catalog = await FormsTestData.CreateManualAsync(isolated, tenantId, "Insumos", ("I-01", "Semillas"));
        var (formId, versionId, fields) = await CreateAndPublishRichFormAsync(ownerClient, host.Services, tenantId, catalog.Id);
        var fileField = fields.Single(field => field.Type == StructuredQuestionType.ShortText) with
        {
            Type = StructuredQuestionType.Photo,
            MaxLength = null,
            Label = FileQuestionLabel,
            MinFiles = 1,
            MaxFiles = 2,
        };
        var numberField = fields.Single(field => field.Type == StructuredQuestionType.Number);
        var choiceField = fields.Single(field => field.Type == StructuredQuestionType.Choice);
        var customerPhone = WhatsAppAttentionJourney.NewPhone();
        await ReceiveTextAndDrainAsync(host, anonymous, phoneId, customerPhone, "Hola", clock.GetUtcNow());
        var chatId = await FindChatIdAsync(ownerClient, CustomersInbox, customerPhone);
        var (sessionId, flowToken) = await SendFormAndExtractTokenAsync(ownerClient, host.Services, cloud, CustomersInbox, chatId, formId, versionId);
        var original = await ReadSessionAsync(host.Services, tenantId, sessionId);
        Assert.NotNull(original.ProtectedOffer);
        // El guardia de publicación permanece cerrado hasta B6. Se sella aquí el mismo mapa que devuelve B3.
        await SeedFileFieldMapAsync(isolated.AdminConnectionString, tenantId, original.BindingId, fileField, numberField, choiceField);

        var payload = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["flow_token"] = flowToken,
            [fileField.Key] = new[]
            {
                new { id = 11, file_name = "primera.png", mime_type = "image/png", sha256 = ValidFileHash },
                new { id = 12, file_name = "segunda.png", mime_type = "image/png", sha256 = ValidFileHash },
            },
            [numberField.Key] = "12",
            [choiceField.Key] = "o1",
        });
        var wamid = "wamid.flow.files." + Guid.NewGuid().ToString("N");
        await PostNfmReplyOnlyAsync(anonymous, phoneId, customerPhone, wamid, payload, clock.GetUtcNow());
        await WhatsAppAttentionJourney.ProcessInboundAsync(host, Ct);
        var waiting = await ReadSessionAsync(host.Services, tenantId, sessionId);
        Assert.Equal(WhatsAppFlowSessionState.Receiving, waiting.State);
        var responseId = Assert.IsType<Guid>(waiting.ResponseMessageId);
        Assert.Equal(2, waiting.ExpectedFileCount);
        Assert.Equal(original.ProtectedOffer, waiting.ProtectedOffer);
        var inboxMessage = await ReadWhatsAppMessageAsync(host.Services, wamid);
        Assert.Equal(clock.GetUtcNow().UtcDateTime.AddSeconds(30), inboxMessage.NextAttemptAtUtc!.Value, TimeSpan.FromSeconds(2));
        var receivingCard = await ReadResponseCardAsync(ownerClient, chatId, responseId);
        Assert.Equal("Receiving", receivingCard.GetProperty("state").GetString());
        Assert.True(receivingCard.GetProperty("retrying").GetBoolean());
        Assert.Equal(2, receivingCard.GetProperty("fileCount").GetInt32());
        await AssertActiveReceiptPreventsDowngradeAsync(isolated, tenantId, sessionId);

        await PostNfmReplyOnlyAsync(anonymous, phoneId, customerPhone, wamid + ".later", payload, clock.GetUtcNow());
        await WhatsAppAttentionJourney.ProcessInboundAsync(host, Ct);
        var stillWaiting = await ReadSessionAsync(host.Services, tenantId, sessionId);
        Assert.Equal(responseId, stillWaiting.ResponseMessageId);
        Assert.Equal(WhatsAppFlowSessionState.Receiving, stillWaiting.State);
        Assert.Equal(["11"], media.RequestedIds);

        media.Unavailable = false;
        clock.Advance(TimeSpan.FromSeconds(30));
        await WhatsAppAttentionJourney.ProcessInboundAsync(host, Ct);

        var rejected = await ReadSessionAsync(host.Services, tenantId, sessionId);
        Assert.Equal(WhatsAppFlowSessionState.Rejected, rejected.State);
        Assert.Equal(responseId, rejected.ResponseMessageId);
        Assert.Null(rejected.RecordId);
        Assert.Null(rejected.RecordNumber);
        Assert.Null(rejected.ExpectedFileCount);
        Assert.Equal(StructuredAnswerRules.FileRejectedCode, rejected.ErrorCode);
        Assert.Equal(FileQuestionLabel, rejected.ErrorFieldLabel);
        var rejectedCard = await ReadResponseCardAsync(ownerClient, chatId, responseId);
        Assert.Equal("Rejected", rejectedCard.GetProperty("state").GetString());
        Assert.Equal(FileQuestionLabel, rejectedCard.GetProperty("errorFieldLabel").GetString());
        Assert.False(rejectedCard.TryGetProperty("retrying", out _));
        Assert.Equal(["11", "11", "12"], media.RequestedIds);
        Assert.Same(Assert.Single(intake.Staged), Assert.Single(intake.Discarded));
        Assert.Null((await ReadWhatsAppMessageAsync(host.Services, wamid)).NextAttemptAtUtc);
    }

    private static async Task<JsonElement> ReadResponseCardAsync(HttpClient ownerClient, Guid chatId, Guid responseId)
    {
        using var response = await ownerClient.GetAsync($"{CustomersInbox}/conversations/{chatId}", Ct);
        response.EnsureSuccessStatusCode();
        var detail = await WhatsAppAttentionJourney.JsonAsync(response, Ct);
        return detail.GetProperty("messages").GetProperty("items").EnumerateArray()
            .Single(message => message.GetProperty("id").GetGuid() == responseId).GetProperty("form");
    }

    private static async Task SeedFileFieldMapAsync(string adminConnection, Guid tenantId, Guid bindingId, params WhatsAppFlowFieldEntry[] fields)
    {
        await using var connection = new NpgsqlConnection(adminConnection);
        await connection.OpenAsync(Ct);
        await using var transaction = await connection.BeginTransactionAsync(Ct);
        await using var scope = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, true)", connection, transaction);
        scope.Parameters.AddWithValue("tenant", tenantId.ToString("D"));
        await scope.ExecuteScalarAsync(Ct);
        await using var update = new NpgsqlCommand(
            """UPDATE tenant."WhatsAppFlowBindings" SET "Profile" = @profile, "FieldMap" = @fieldMap WHERE "Id" = @id""", connection, transaction);
        update.Parameters.AddWithValue("profile", WhatsAppFlowLimits.Profile);
        update.Parameters.AddWithValue("fieldMap", NpgsqlDbType.Jsonb,
            JsonSerializer.Serialize(new WhatsAppFlowFieldMap(WhatsAppFlowLimits.Profile, fields, 5 * 1024 * 1024), FieldMapJsonOptions));
        update.Parameters.AddWithValue("id", bindingId);
        Assert.Equal(1, await update.ExecuteNonQueryAsync(Ct));
        await transaction.CommitAsync(Ct);
    }

    private static async Task AssertActiveReceiptPreventsDowngradeAsync(ApiFactory isolated, Guid tenantId, Guid sessionId)
    {
        await using var db = OpenMigrationContext(isolated);
        var (migration, previous) = FlowFilesMigration(db);
        // La guarda pertenece a esta migración. El host conserva las columnas de las migraciones posteriores.
        var applied = (await db.Database.GetAppliedMigrationsAsync(Ct)).ToArray();
        var blocked = await Assert.ThrowsAsync<PostgresException>(() => TransactionalMigrationScripts.ApplyAsync(
            db.GetService<IMigrator>(), isolated.AdminConnectionString, migration, previous, Ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, blocked.SqlState);
        Assert.Contains("WhatsAppFlowSessionFiles cannot be reverted with an active file receipt", blocked.MessageText, StringComparison.Ordinal);
        Assert.Equal(applied, await db.Database.GetAppliedMigrationsAsync(Ct));
        await using var connection = new NpgsqlConnection(isolated.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var scope = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, false)", connection);
        scope.Parameters.AddWithValue("tenant", tenantId.ToString("D"));
        await scope.ExecuteScalarAsync(Ct);
        await using var check = new NpgsqlCommand(
            """SELECT "ExpectedFileCount" = 2 AND "State" = 'Receiving' AND to_regclass('tenant."IX_WhatsAppFlowSessions_OpenBinding"') IS NOT NULL FROM tenant."WhatsAppFlowSessions" WHERE "Id" = @session""", connection);
        check.Parameters.AddWithValue("session", sessionId);
        Assert.Equal(true, await check.ExecuteScalarAsync(Ct));
        await using var discovery = new NpgsqlCommand(
            """SELECT NOT EXISTS (SELECT 1 FROM tenant.list_whatsapp_organizations_with_expired_flow_offers(now() + interval '2 days', now() + interval '1 day') AS due WHERE due = @tenant)""",
            connection);
        discovery.Parameters.AddWithValue("tenant", tenantId);
        Assert.Equal(true, await discovery.ExecuteScalarAsync(Ct));
    }

    private static async Task AssertFlowFilesMigrationRoundTripAsync(ApiFactory isolated)
    {
        await using var db = OpenMigrationContext(isolated);
        var (migration, previous) = FlowFilesMigration(db);
        var migrator = db.GetService<IMigrator>();
        var applied = (await db.Database.GetAppliedMigrationsAsync(Ct)).ToArray();
        await TransactionalMigrationScripts.ApplyAsync(migrator, isolated.AdminConnectionString, migration, previous, Ct);
        Assert.Equal(applied.Where(value => value != migration), await db.Database.GetAppliedMigrationsAsync(Ct));
        // EF ejecuta el Up pendiente respetando su prefijo concurrente fuera de la transacción.
        await migrator.MigrateAsync(cancellationToken: Ct);
        Assert.Equal(applied, await db.Database.GetAppliedMigrationsAsync(Ct));
        Assert.False(db.Database.HasPendingModelChanges());
    }

    private static ApplicationDbContext OpenMigrationContext(ApiFactory isolated)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        return new ApplicationDbContext(options.Options, new NoTenant());
    }

    private static (string Migration, string Previous) FlowFilesMigration(ApplicationDbContext db)
    {
        var migrations = db.Database.GetMigrations().ToArray();
        var migration = Assert.Single(migrations, value => value.EndsWith("_WhatsAppFlowSessionFiles", StringComparison.Ordinal));
        return (migration, migrations[Array.IndexOf(migrations, migration) - 1]);
    }

    private sealed class FlowMediaFake : IWhatsAppMediaClient
    {
        public bool Unavailable { get; set; } = true;
        public List<string> RequestedIds { get; } = [];

        public async Task<WhatsAppMediaDownloadResult<T>> DownloadAsync<T>(string mediaId, string phoneNumberId, string token,
            Func<WhatsAppMediaDownload, CancellationToken, Task<T>> consume, CancellationToken ct)
        {
            RequestedIds.Add(mediaId);
            if (Unavailable) return new(WhatsAppMediaOutcome.Unavailable);
            var hash = mediaId == "11" ? ValidFileHash : new string('b', 64);
            await using var content = new MemoryStream([1]);
            var result = await consume(new WhatsAppMediaDownload(mediaId, "image/png", content.Length, hash, content), ct);
            return new(WhatsAppMediaOutcome.Success, result);
        }

        public Task<WhatsAppMediaUploadResult> UploadAsync(string phoneNumberId, string token, Stream content,
            string mediaType, string fileName, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FlowIntakeFake : IFileIntake
    {
        public List<VerifiedFile> Staged { get; } = [];
        public List<VerifiedFile> Discarded { get; } = [];

        public Task<FileIntakeResult> IntakeAsync(string use, Stream content, DeclaredFile declared, long limit, CancellationToken ct)
        {
            Assert.Equal(StructuredAnswerRules.RecordFileUse, use);
            Assert.Equal(5 * 1024 * 1024, limit);
            var staged = new VerifiedFile(use, Guid.NewGuid().ToString("N"), null, declared.Name, declared.MediaType!,
                content.Length, declared.Sha256!, null, null, null);
            Staged.Add(staged);
            return Task.FromResult(FileIntakeResult.Accepted(staged));
        }

        public Task ConfirmAsync(VerifiedFile file, CancellationToken ct) => throw new NotSupportedException();

        public Task DiscardAsync(VerifiedFile file, CancellationToken ct)
        {
            Discarded.Add(file);
            return Task.CompletedTask;
        }
    }
}
