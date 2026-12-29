using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

public sealed partial class WhatsAppConversationLinkTests
{
    [Theory]
    [InlineData(false, "active")]
    [InlineData(true, "active")]
    [InlineData(false, "unlink")]
    [InlineData(false, Permissions.Forms.Manage)]
    [InlineData(true, Permissions.Forms.CatalogsManage)]
    [InlineData(false, Permissions.Assistant.Use)]
    [InlineData(false, "forms-disabled")]
    [InlineData(true, "whatsapp-disabled")]
    [InlineData(false, "assistant-disabled")]
    [InlineData(false, "recycled-phone")]
    [InlineData(false, "reverified-phone")]
    [InlineData(true, "inactive-member")]
    [InlineData(false, "changed-recipient")]
    [InlineData(true, "wrong-number")]
    [InlineData(false, "reply-expired")]
    [InlineData(true, "delivery-expired")]
    [InlineData(false, "ambiguous")]
    public async Task A_queued_summary_requires_live_access_at_the_provider_boundary(bool catalog, string change)
    {
        var title = "Inspección " + Guid.NewGuid().ToString("N")[..8];
        var delivery = new DeliveryProbe(title);
        var model = new WhatsAppAssistantTurnTests.FakeAgent();
        await using var graph = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), settings: new Dictionary<string, string>
        {
            ["WhatsApp:PhoneNumberId"] = WhatsAppAttentionJourney.NewNumberId(),
            ["WhatsApp:AccessToken"] = "fixture-token",
            ["WhatsApp:DailyAccountCodeLimit"] = "10",
        });
        await using var host = graph.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddHttpClient<WhatsAppCloudClient>()
                .ConfigurePrimaryHttpMessageHandler(() => delivery);
            services.AddSingleton<IConversationAgent>(model);
            services.AddSingleton<IConversationAgentReader>(model);
            services.AddScoped<IConversationAuthoringAgent>(provider =>
                new SimulatedAuthor(provider.GetRequiredService<ILinkedChannelCapabilityReadOnlyScope>(), catalog, title, change == "ambiguous"));
        }));
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (admin, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        await WhatsAppAssistantTurnTests.EnableAssistantAsync(host.Services, tenantId);
        await FormsTestData.EnableAsync(host, tenantId);
        var number = await ConnectAsync(owner);
        using var person = WhatsAppAttentionJourney.Client(host);
        var member = await AccountJourney.RegisterAsync(host, person, Ct);
        string[] granted = (catalog, change) switch
        {
            (false, "active") => [Permissions.Forms.Read, Permissions.Forms.Manage, Permissions.Assistant.Use],
            (true, "active") => [Permissions.Forms.CatalogsRead, Permissions.Forms.CatalogsManage, Permissions.Assistant.Use],
            _ => [Permissions.Forms.Read, Permissions.Forms.Manage, Permissions.Forms.CatalogsRead,
                Permissions.Forms.CatalogsManage, Permissions.Assistant.Use],
        };
        await WhatsAppFormSendTests.AddMemberWithPermissionsAsync(factory, tenantId, member.UserId, granted);
        var phone = WhatsAppAttentionJourney.NewPhone();
        await VerifyPhoneAsync(member.UserId, phone);
        using var inbound = WhatsAppAttentionJourney.Client(host);
        await using var org = host.Services.CreateAsyncScope();
        var services = org.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var attention = services.GetRequiredService<IWhatsAppAttentionService>();
        var current = (await attention.GetAsync(Ct)).Value;
        Assert.True((await attention.SaveAsync(current with
        {
            Internal = new(WhatsAppAttentionMode.Assistant, WhatsAppAttentionReturnRule.Never, null, current.Internal.Version),
        }, Ct)).IsSuccess);
        await WhatsAppAttentionJourney.ReceiveAsync(host, inbound, number, phone, "Hola", Ct);
        var chat = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(x => x.WaId == phone, Ct);
        Assert.Equal(WhatsAppInbox.Internal, chat.Inbox);
        Assert.Equal(WhatsAppAttentionMode.Assistant, chat.AttentionMode);
        var linkId = (await ChatInAsync(person, tenantId)).GetProperty("linkId").GetGuid();
        using (var response = await PostAsync(person, linkId, "code", new { }))
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var code = await WhatsAppIdentityTests.CodeAsync(host.Services, phone);
        using (var response = await PostAsync(person, linkId, "link", new { code }))
            Assert.Equal("Linked", (await JsonAsync(response)).GetProperty("link").GetString());

        // El webhook viene en segundos. Una marca adelantada un segundo queda recortada al reloj del servidor.
        var request = catalog ? "Armá un catálogo de equipos." : "Armá un formulario para revisar equipos.";
        await WhatsAppAttentionJourney.ReceiveAsync(host, inbound, number, phone, request, Ct, TimeProvider.System.GetUtcNow().AddSeconds(1));
        var live = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(x => x.Id == chat.Id, Ct);
        var burst = new RunWhatsAppAssistantTurn(tenantId, chat.Id, Assert.IsType<Guid>(live.AssistantBurstMessageId), Assert.IsType<DateTime>(live.TurnDueAtUtc));
        await using (var fresh = host.Services.CreateAsyncScope())
        {
            using var scope = fresh.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
            var worker = fresh.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<RunWhatsAppAssistantTurn>>();
            Assert.True((await worker.ConsumeAsync(burst, Ct)).IsSuccess);
        }
        var action = await db.Set<WhatsAppAssistantAction>().AsNoTracking().SingleAsync(a => a.TurnId == burst.MessageId, Ct);
        if (change == "ambiguous")
        {
            Assert.Equal("AuthoringClarification", action.Kind);
            await WhatsAppFormSendTests.DrainOutboxAsync(host.Services);
            var clock = services.GetRequiredService<TimeProvider>();
            await WhatsAppAttentionJourney.ReceiveAsync(host, inbound, number, phone, "No sé, algo para mi negocio.", Ct, clock.GetUtcNow().AddSeconds(1));
            var followUp = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.Id == chat.Id, Ct);
            var retry = new RunWhatsAppAssistantTurn(tenantId, chat.Id, Assert.IsType<Guid>(followUp.AssistantBurstMessageId),
                Assert.IsType<DateTime>(followUp.TurnDueAtUtc));
            await using var next = host.Services.CreateAsyncScope();
            using var selected = next.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
            var consumer = next.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<RunWhatsAppAssistantTurn>>();
            Assert.True((await consumer.ConsumeAsync(retry, Ct)).IsSuccess);
            Assert.True((await consumer.ConsumeAsync(retry, Ct)).IsSuccess);
            var finished = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.Id == chat.Id, Ct);
            Assert.Equal(WhatsAppAttentionMode.Assistant, finished.AttentionMode);
            Assert.Null(finished.NeedsPersonAtUtc);
            Assert.Null(finished.AssistantBurstMessageId);
            var answer = await db.Set<WhatsAppAssistantAction>().AsNoTracking().SingleAsync(row => row.TurnId == retry.MessageId, Ct);
            Assert.Null(answer.ProposalId);
            Assert.NotNull(answer.OutboxMessageId);
            Assert.Contains("No pude entender qué querés crear", (await OutboxAsync(host, phone))[^1].Body);
            Assert.False(await db.Set<FormAuthoringOutcome>().AsNoTracking().AnyAsync(Ct));
            Assert.Equal(0, model.Proposals);
            return;
        }
        Assert.NotNull(action.ProposalId);
        Assert.Null(action.ProviderAttemptAtUtc);
        var outbound = (await OutboxAsync(host, phone))[^1];
        Assert.Contains(title, outbound.Body);
        Assert.True(outbound.AssistantManaged);
        Assert.Equal(0, delivery.Calls);

        if (change is "reply-expired" or "delivery-expired")
        {
            // Simula la llegada al último control luego de agotar uno de los plazos esperando el bloqueo.
            var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var expired = change == "reply-expired" ? outbound with { ReplyExpiresAtUtc = nowUtc }
                : outbound with { DeliveryExpiresAtUtc = nowUtc };
            var result = await services.GetRequiredService<IWhatsAppAssistantDeliveryService>().BeginAsync(
                Assert.IsType<Guid>(action.OutboxMessageId), expired, chat.ChannelId, Ct);
            Assert.True(result.IsSuccess);
            Assert.False(result.Value);
        }
        else if (change is "changed-recipient" or "wrong-number")
        {
            var altered = change == "changed-recipient" ? outbound with { To = WhatsAppAttentionJourney.NewPhone() }
                : outbound with { PhoneNumberId = WhatsAppAttentionJourney.NewNumberId() };
            var rejected = await services.GetRequiredService<WhatsAppCloudClient>().SendAsync(altered, tenantId, action.OutboxMessageId, Ct);
            Assert.Equal(OutboxAttemptOutcome.Rejected, rejected.Outcome);
            Assert.Equal(0, delivery.Calls);
        }
        else if (change == "recycled-phone")
            await MovePhoneAsync(member.UserId, admin.UserId, phone);
        else if (change == "inactive-member")
            await WhatsAppFormSendTests.DeactivateMemberAsync(host.Services, tenantId, member.UserId);
        else if (change == "reverified-phone")
            await MovePhoneAsync(member.UserId, member.UserId, phone);
        else if (change == "forms-disabled")
            await FormPublicationExecutionTests.SetFormsEnabledAsync(host.Services, tenantId, enabled: false);
        else if (change == "assistant-disabled")
            await WhatsAppAttentionJourney.DisableAsync(host, tenantId, "assistant", Ct);
        else if (change == "whatsapp-disabled")
            await WhatsAppAttentionJourney.DisableAsync(host, tenantId, Ct);
        else if (change == "unlink")
        {
            using var response = await person.DeleteAsync($"/api/me/whatsapp/conversations/{linkId}/link", Ct);
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            Assert.Equal("Unlinked", (await ChatInAsync(person, tenantId)).GetProperty("link").GetString());
        }
        else if (change != "active")
        {
            var roleId = await db.RoleAssignments.AsNoTracking().Where(r => db.Members.Any(m => m.UserId == member.UserId && m.Id == r.MemberId))
                .Select(r => r.RoleId).SingleAsync(Ct);
            var path = $"/api/roles/{roleId}";
            var role = await owner.GetFromJsonAsync<JsonElement>(path, Ct);
            Assert.Contains(change, granted);
            using var saved = await owner.PutAsJsonAsync(path, new
            {
                name = "Rol actualizado",
                scope = "Organization",
                permissions = granted.Where(p => p != change).ToArray(),
                version = role.GetProperty("version").GetUInt32(),
            }, Ct);
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
            await using var check = host.Services.CreateAsyncScope();
            using var scope = check.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
            var permissions = check.ServiceProvider.GetRequiredService<IPermissionService>();
            foreach (var p in granted)
                Assert.Equal(p != change, await permissions.HasPermissionAsync(member.UserId, p, Ct));
        }
        await WhatsAppFormSendTests.DrainOutboxAsync(host.Services);
        var sent = await db.OutboxMessages.AsNoTracking().SingleAsync(x => x.Id == action.OutboxMessageId, Ct);
        var dispatched = await db.Set<WhatsAppAssistantAction>().AsNoTracking().SingleAsync(x => x.Id == action.Id, Ct);
        var allowed = change == "active";
        Assert.Equal(1, sent.Attempts);
        Assert.Equal(allowed ? 1 : 0, delivery.Calls);
        Assert.Equal(allowed ? OutboxStatus.Sent : OutboxStatus.Failed, sent.Status);
        Assert.Equal(allowed, dispatched.ProviderAttemptAtUtc.HasValue);
        Assert.Equal(!allowed, dispatched.ConsolidatedAtUtc.HasValue);
        Assert.False(await db.Set<FormAuthoringOutcome>().AsNoTracking().AnyAsync(Ct));
    }

    private sealed class DeliveryProbe(string title) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            if (body.RootElement.TryGetProperty("interactive", out var interactive)
                && interactive.GetProperty("body").GetProperty("text").GetString()!.Contains(title, StringComparison.Ordinal)) Calls++;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"messages\":[{\"id\":\"wamid.fake." + Guid.NewGuid().ToString("N") + "\"}]}"),
            };
        }
    }

    private sealed class SimulatedAuthor(ILinkedChannelCapabilityReadOnlyScope readOnly, bool catalog, string title, bool ambiguous)
        : IConversationAuthoringAgent
    {
        public async Task<Result<ConversationAuthoringDecision>> ProposeAsync(ConversationTurn turn, Guid linkedAccountId,
            StructuredAuthoringSpreadsheetInput? spreadsheet, ConversationAuthoringContinuation? continuation, bool alreadyClarified,
            Func<CancellationToken, Task<bool>> revalidateLink, CancellationToken ct)
        {
            Assert.True(await revalidateLink(ct));
            if (ambiguous)
                return alreadyClarified
                    ? new ConversationAuthoringDecision(Handoff: true)
                    : new ConversationAuthoringDecision(Clarification: "¿Querés crear un formulario o un catálogo?");
            var kind = catalog ? StructuredAuthoringKind.Catalog : StructuredAuthoringKind.Form;
            var arguments = catalog
                ? JsonSerializer.SerializeToElement(new
                {
                    name = title,
                    source = "Manual",
                    valueType = "Text",
                    items = new[] { new { localId = "equipo", code = "EQ", text = "Equipo", isActive = true } },
                })
                : JsonSerializer.SerializeToElement(new
                {
                    name = title,
                    prefix = "INI",
                    audience = "Employees",
                    submitLabel = "Enviar",
                    questions = new[] { new { type = "ShortText", label = "Equipo", required = true } },
                });
            var proposal = await readOnly.RunForLinkedAccountAsync<IStructuredAuthoring, StructuredAuthoringDraft>(linkedAccountId,
                (forms, token) => forms.ProposeAsync(new(kind, arguments), token), ct);
            Assert.True(proposal.IsSuccess, proposal.IsFailure ? proposal.Error.Code : null);
            return new ConversationAuthoringDecision(proposal.Value);
        }
    }
}
