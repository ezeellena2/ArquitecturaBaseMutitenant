using System.Net;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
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
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>Quien pide por WhatsApp un formulario «Solo en la app» recibe su enlace, y no queda como formulario que falta (decisión 302).</summary>
[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppAppOnlyFormReplyTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("available", false, true, true)]
    [InlineData("available", true, true, true)]
    [InlineData("without-permission", false, false, false)]
    [InlineData("two-forms", false, false, false)]
    [InlineData("permission-revoked", false, true, false)]
    [InlineData("permission-revoked", true, true, false)]
    [InlineData("module-disabled", false, true, false)]
    public async Task An_app_only_form_is_answered_with_its_link_only_to_who_can_fill_it_in(string scenario, bool handsOff, bool answered, bool delivered)
    {
        var model = new WhatsAppAssistantTurnTests.FakeAgent
        {
            MissingForm = new(Guid.NewGuid(), Guid.NewGuid(), "Cargar el parte diário", "Quiere registrar el trabajo del día"),
            HandsOff = handsOff,
        };
        await using var graphHost = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        await using var cloudHost = graphHost.WithFakeCloud();
        await using var host = cloudHost.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IConversationAgent>(model);
            services.AddSingleton<IConversationAgentReader>(model);
        }));
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (account, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        await WhatsAppAssistantTurnTests.EnableAssistantAsync(host.Services, tenantId);
        await FormsTestData.EnableAsync(host, tenantId);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct)) Assert.Equal(HttpStatusCode.Created, connected.StatusCode);

        var formId = await SeedAppOnlyAsync(tenantId, account.UserId, "Parte diario", "PDA");
        if (scenario == "two-forms") await SeedAppOnlyAsync(tenantId, account.UserId, "Diario del parte", "PDO");
        var phone = WhatsAppAttentionJourney.NewPhone();
        var employee = await WhatsAppFormSendTests.CreateVerifiedPhoneUserAsync(factory.Services, "Ana", "es-AR", phone);
        await WhatsAppFormSendTests.AddMemberWithPermissionsAsync(factory, tenantId, employee, scenario == "without-permission" ? [] : [Permissions.Forms.RecordsCreate]);

        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var attention = services.GetRequiredService<IWhatsAppAttentionService>();
        var current = (await attention.GetAsync(Ct)).Value;
        Assert.True((await attention.SaveAsync(current with
        {
            Internal = new(WhatsAppAttentionMode.Assistant, WhatsAppAttentionReturnRule.Never, null, current.Internal.Version),
        }, Ct)).IsSuccess);
        using var inbound = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.ReceiveAsync(host, inbound, number, phone, "Quiero cargar el parte diario", Ct);
        var chat = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.WaId == phone, Ct);
        Assert.Equal((WhatsAppInbox.Internal, (Guid?)employee), (chat.Inbox, chat.MemberUserId));

        var worker = services.GetRequiredService<IQueuedMessageConsumer<RunWhatsAppAssistantTurn>>();
        Assert.True((await worker.ConsumeAsync(new(tenantId, chat.Id, Assert.IsType<Guid>(chat.AssistantBurstMessageId),
            Assert.IsType<DateTime>(chat.TurnDueAtUtc)), Ct)).IsSuccess);

        var action = await db.Set<WhatsAppAssistantAction>().AsNoTracking().SingleAsync(row => row.ChatId == chat.Id, Ct);
        var text = WhatsAppAssistantActionDetails.Read(action.Details)?.Text;
        var missing = await db.Set<FormMissingTopic>().AsNoTracking().CountAsync(Ct);
        if (!answered)
        {
            Assert.Equal("Respuesta configurada", text);
            Assert.Equal(1, missing);
            return;
        }

        Assert.StartsWith("El formulario «Parte diario» ya existe y se completa desde la app", text, StringComparison.Ordinal);
        Assert.EndsWith(StructuredAuthoringReviewLink.ForLoading(formId, tenantId), text, StringComparison.Ordinal);
        Assert.Equal(0, missing);
        if (handsOff)
        {
            Assert.Equal(nameof(ConversationActionKind.Handoff), action.Kind);
            Assert.Equal(Assert.Single((await model.GetAsync(null, Ct)).Value.Cases).Id, action.CaseId);
        }
        Assert.Equal(handsOff, (await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.Id == chat.Id, Ct)).NeedsPersonAtUtc is not null);

        // El enlace espera en la cola: lo que cambie hasta que sale también cuenta.
        if (scenario == "permission-revoked") await RevokeAsync(tenantId, employee);
        if (scenario == "module-disabled") await WhatsAppAttentionJourney.DisableAsync(host, tenantId, "forms", Ct);
        var outboxId = Assert.IsType<Guid>(action.OutboxMessageId);
        var payload = await db.Set<OutboxMessage>().AsNoTracking().Where(row => row.Id == outboxId).Select(row => row.EncryptedPayload).SingleAsync(Ct);
        var outbound = Assert.IsType<WhatsAppOutboundMessage>(
            JsonSerializer.Deserialize<WhatsAppOutboundMessage>(services.GetRequiredService<IPayloadProtector>().Unprotect(payload)));
        Assert.True(outbound.AssistantManaged);
        await using var delivery = host.Services.CreateAsyncScope();
        using var sending = delivery.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
        var ready = await delivery.ServiceProvider.GetRequiredService<IWhatsAppAssistantDeliveryService>().BeginAsync(outboxId, outbound, chat.ChannelId, Ct);
        Assert.True(ready.IsSuccess);
        Assert.Equal(delivered, ready.Value);
    }

    private async Task RevokeAsync(Guid tenantId, Guid userId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            db.RemoveRange(await db.Set<RoleAssignment>().Where(row => db.Set<Member>().Any(member => member.Id == row.MemberId && member.UserId == userId)).ToArrayAsync(ct));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
    }

    private async Task<Guid> SeedAppOnlyAsync(Guid tenantId, Guid authorId, string name, string prefix)
    {
        var nowUtc = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var (formId, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, authorId, name, prefix, 0, nowUtc);
        await using var admin = new NpgsqlConnection(factory.AdminConnectionString);
        await admin.OpenAsync(Ct);
        await using var enter = new NpgsqlCommand("SELECT set_config('app.tenant_id', $1, false)", admin);
        enter.Parameters.AddWithValue(tenantId.ToString());
        await enter.ExecuteNonQueryAsync(Ct);
        await using var mark = new NpgsqlCommand("""UPDATE tenant."FormVersions" SET "AppOnly" = true WHERE "DefinitionId" = $1""", admin);
        mark.Parameters.AddWithValue(formId);
        Assert.Equal(1, await mark.ExecuteNonQueryAsync(Ct));
        return formId;
    }
}
