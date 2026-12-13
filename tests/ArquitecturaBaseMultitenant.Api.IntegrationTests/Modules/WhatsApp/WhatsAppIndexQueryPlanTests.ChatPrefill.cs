using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

public sealed partial class WhatsAppIndexQueryPlanTests
{
    private const string ChatPrefillIndex = "IX_WhatsAppFlowSessions_ChatPrefill";

    [Fact]
    public async Task Latest_chat_prefill_uses_the_partial_index_in_reverse_order_without_reading_closed_sessions()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        var capture = new SqlCaptureInterceptor();
        using var host = isolated.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(capture))));
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(isolated, owner, "Ofertas recientes por chat", Ct);
        var nowUtc = new DateTime(2044, 6, 15, 14, 0, 0, DateTimeKind.Utc);
        var (chat, sibling, binding) = await SeedChatPrefillFixtureAsync(host.Services, tenantId, nowUtc);
        await SeedChatPrefillVolumeAsync(isolated, tenantId, chat, sibling, binding, nowUtc);

        using (var scope = host.Services.CreateScope())
        {
            var services = scope.ServiceProvider;
            using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            capture.Watch(services.GetRequiredService<ApplicationDbContext>());
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var sessions = services.GetRequiredService<IWhatsAppFlowSessionRepository>();
                var selected = await sessions.FindLatestOfferedForUpdateAsync(chat.Id, nowUtc, ct);
                Assert.NotNull(selected);
                Assert.Equal(new Guid("8d000000-0000-0000-0000-000000000003"), selected.Id);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }

        var query = Assert.Single(capture.TakeSelects("WhatsAppFlowSessions"), read => read.Sql.Contains("FOR UPDATE", StringComparison.Ordinal));
        await using var runtime = await RuntimeRoleConnection.OpenAsync(isolated.RuntimeConnectionString, tenantId, Ct);
        await AssertPlanUsesIndexAsync(runtime, query, "WhatsAppFlowSessions", ChatPrefillIndex, "sessions.chat_prefill", inspectPlan: AssertChatPrefillPlan);
    }

    private static void AssertChatPrefillPlan(JsonElement root)
    {
        var limit = StripProjection(root, "Subquery Scan");
        Assert.Equal("Limit", limit.GetProperty("Node Type").GetString());
        var locked = Assert.Single(limit.GetProperty("Plans").EnumerateArray());
        Assert.Equal("LockRows", locked.GetProperty("Node Type").GetString());
        var read = StripProjection(Assert.Single(locked.GetProperty("Plans").EnumerateArray()), "Result");
        Assert.Equal("Index Scan", read.GetProperty("Node Type").GetString());
        Assert.Equal("Backward", read.GetProperty("Scan Direction").GetString());
        var condition = read.GetProperty("Index Cond").GetString();
        Assert.Contains("\"TenantId\"", condition, StringComparison.Ordinal);
        Assert.Contains("\"ConversationId\"", condition, StringComparison.Ordinal);
        Assert.Equal(1m, read.GetProperty("Actual Rows").GetDecimal());
        Assert.Equal(1m, read.GetProperty("Rows Removed by Filter").GetDecimal());
    }

    private static JsonElement StripProjection(JsonElement node, string type) =>
        node.GetProperty("Node Type").GetString() == type ? Assert.Single(node.GetProperty("Plans").EnumerateArray()) : node;

    private static async Task<(WhatsAppChat Chat, WhatsAppChat Sibling, WhatsAppFlowBinding Binding)> SeedChatPrefillFixtureAsync(
        IServiceProvider host, Guid tenantId, DateTime nowUtc)
    {
        using var scope = host.CreateScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var uow = services.GetRequiredService<IUnitOfWork>();
        var number = WhatsAppAttentionJourney.NewNumberId();
        var phone = PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value;
        var otherPhone = PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value;
        var channel = WhatsAppChannel.Connect(tenantId, null, number, "waba-" + number, phone, "Prueba de ofertas",
            false, true, WhatsAppChannelSource.Signup, "America/Argentina/Buenos_Aires", nowUtc);
        channel.ProtectSecrets([1, 2, 3], null);
        await uow.ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ISecurityEventRepository>().Add(
                SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty, tenantId, "WhatsApp index fixture", nowUtc));
            db.Add(channel);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);

        var customer = WhatsAppCustomer.Create(phone, nowUtc);
        var otherCustomer = WhatsAppCustomer.Create(otherPhone, nowUtc);
        var chat = WhatsAppChat.ForCustomer(channel.Id, phone, customer.Id, nowUtc);
        var sibling = WhatsAppChat.ForCustomer(channel.Id, otherPhone, otherCustomer.Id, nowUtc);
        var binding = WhatsAppFlowBinding.Create(Guid.NewGuid(), Guid.NewGuid(), channel.WabaId, "Prueba · v1",
            WhatsAppFlowLimits.Profile, new string('a', 64), "[]", nowUtc);
        using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        await uow.ExecuteInTransactionAsync(_ =>
        {
            db.AddRange(customer, otherCustomer, chat, sibling, binding);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        return (chat, sibling, binding);
    }

    private static async Task SeedChatPrefillVolumeAsync(ApiFactory isolated, Guid tenantId, WhatsAppChat chat,
        WhatsAppChat sibling, WhatsAppFlowBinding binding, DateTime nowUtc)
    {
        await using var runtime = await RuntimeRoleConnection.OpenAsync(isolated.RuntimeConnectionString, tenantId, Ct);
        await using var seed = new NpgsqlCommand("""
            WITH history AS (
                SELECT series, CASE WHEN series <= 20000 THEN @chat ELSE @sibling END AS chat,
                    CASE WHEN series <= 20000 THEN @contact ELSE @other_contact END AS contact,
                    CASE WHEN series <= 20000 THEN 'Completed' ELSE 'Pending' END AS state,
                    @now - make_interval(secs => CASE WHEN series BETWEEN 121 AND 20000 THEN series * 60 ELSE 120 + series % 600 END) AS sent
                FROM generate_series(1, 22000) AS series
            )
            INSERT INTO tenant."WhatsAppFlowSessions"
                ("TenantId", "Id", "ConversationId", "Inbox", "RecipientContactId", "VersionId", "VersionNumber", "BindingId",
                 "FormName", "Culture", "TokenHash", "SentAtUtc", "ExpiresAtUtc", "State")
            SELECT @tenant, md5(chat::text || series::text)::uuid, chat, 'Customers', contact, @version, 1, @binding,
                'Prueba', 'es-AR', repeat(md5(chat::text || series::text), 2), sent, sent + interval '1 hour', state
            FROM history;

            WITH cases(suffix, ago_minutes, expires_in_minutes, location, responded, replaced) AS (VALUES
                ( 9, 30, 60, NULL,        false, false),
                ( 2, 20, 60, NULL,        false, false),
                ( 3, 20, 60, NULL,        false, false),
                ( 4, 10,  0, NULL,        false, false),
                ( 5,  8, 60, 'Requested', false, false),
                ( 6,  6, 60, NULL,        true,  false),
                ( 7,  4, 60, NULL,        false, true)
            )
            INSERT INTO tenant."WhatsAppFlowSessions"
                ("TenantId", "Id", "ConversationId", "Inbox", "RecipientContactId", "VersionId", "VersionNumber", "BindingId",
                 "FormName", "Culture", "TokenHash", "SentAtUtc", "ExpiresAtUtc", "State", "SentByAssistant",
                 "LocationState", "ResponseMessageId", "ReplacedBySessionId")
            SELECT @tenant, ('8d000000-0000-0000-0000-' || lpad(suffix::text, 12, '0'))::uuid,
                @chat, 'Customers', @contact, @version, 1, @binding, 'Prueba', 'es-AR', repeat(md5('offer-' || suffix::text), 2),
                @now - make_interval(mins => ago_minutes), @now + make_interval(mins => expires_in_minutes), 'Pending', true,
                location, CASE WHEN responded THEN gen_random_uuid() END, CASE WHEN replaced THEN gen_random_uuid() END
            FROM cases;
            """, runtime);
        seed.Parameters.AddWithValue("tenant", tenantId);
        seed.Parameters.AddWithValue("chat", chat.Id);
        seed.Parameters.AddWithValue("sibling", sibling.Id);
        seed.Parameters.AddWithValue("contact", chat.CustomerId!.Value);
        seed.Parameters.AddWithValue("other_contact", sibling.CustomerId!.Value);
        seed.Parameters.AddWithValue("binding", binding.Id);
        seed.Parameters.AddWithValue("version", binding.VersionId);
        seed.Parameters.AddWithValue("now", nowUtc);
        await seed.ExecuteNonQueryAsync(Ct);

        await using var admin = new NpgsqlConnection(isolated.AdminConnectionString);
        await admin.OpenAsync(Ct);
        await using var analyze = new NpgsqlCommand("""ANALYZE tenant."WhatsAppFlowSessions";""", admin);
        await analyze.ExecuteNonQueryAsync(Ct);
    }
}
