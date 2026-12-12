using System.Net;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Messaging.Email;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

[Collection(ApiTestGroup.Name)]
public sealed class FormRoleNoticeDeliveryTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public async Task Revoking_a_notice_role_stops_only_its_recipient_before_admission_or_delivery(bool whatsapp, bool beforeAdmission)
    {
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph()).WithFakeCloud();
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, host, "Aviso por rol");
        using var owner = client;
        var first = await AddMemberAsync(host, tenantId);
        var second = await AddMemberAsync(host, tenantId);
        if (whatsapp) await OpenChatsAsync(host, owner, tenantId, [first, second]);

        var role = Role.Create("Personas avisadas", null, RoleScope.Organization, null, []).Value;
        var now = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var (definitionId, _, ids) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Visita", "ROL", 1, now);
        var action = whatsapp ? new FormRuleAction(FormRuleActionKind.NotifyRole) { RoleId = role.Id, Text = "Respuesta {number}" }
            : new FormRuleAction(FormRuleActionKind.SendEmail)
            {
                EmailRecipient = new FormRuleEmailRecipient(FormEmailRecipientKind.Role, role.Id, null, null, null),
                Text = "Respuesta {number}",
            };
        var (record, execution) = await SeedAsync(host.Services, tenantId, ownerId, role, definitionId,
            Assert.Single(ids), now, action, [first.MemberId, second.MemberId]);
        var ready = await InTenantAsync(host.Services, tenantId, async services =>
        {
            var effect = services.GetServices<IFormActionEffect>().Single(value => value.Kind == action.Kind);
            var prepared = await effect.PrepareAsync(new FormActionContext(execution, record, action), Ct);
            if (beforeAdmission) await RevokeAsync(host.Services, tenantId, role.Id, first.MemberId);
            return await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
            {
                await prepared.LockAsync(token);
                return Result.Success(await prepared.ApplyAsync(record, execution, token));
            }, CommitPolicy.OnSuccess, Ct);
        });
        Assert.True(ready.IsSuccess);
        if (!beforeAdmission) await RevokeAsync(host.Services, tenantId, role.Id, first.MemberId);

        var recipients = await InTenantAsync(host.Services, tenantId, services => services.GetRequiredService<ApplicationDbContext>()
            .Set<FormActionRecipient>().AsNoTracking().Where(row => row.ExecutionId == execution.Id).ToListAsync(Ct));
        Assert.Equal(2, recipients.Count);
        var removed = Assert.Single(recipients, row => row.UserId == first.UserId);
        var retained = Assert.Single(recipients, row => row.UserId == second.UserId);
        var emailTransport = new EmailProbe();
        if (beforeAdmission)
        {
            Assert.Null(removed.OutboxMessageId);
            Assert.Equal(FormActionRecipientState.NotApplicable, removed.State);
        }
        else
        {
            var skipped = await DeliverAsync(host.Services, tenantId, removed.OutboxMessageId!.Value, emailTransport);
            Assert.Equal(OutboxAttemptOutcome.Rejected, skipped.Outcome);
        }
        var sent = await DeliverAsync(host.Services, tenantId, retained.OutboxMessageId!.Value, emailTransport);
        Assert.Equal(OutboxAttemptOutcome.Accepted, sent.Outcome);
        if (!whatsapp) Assert.Equal([second.Email], emailTransport.Destinations);

        var delivery = await InTenantAsync(host.Services, tenantId, services =>
        {
            var channel = services.GetServices<IFormActionRecipientRetryChannel>().Single(value => value.Channel == removed.Channel);
            return channel.ReadDeliveryAsync(removed, Ct);
        });
        Assert.Equal(FormActionRecipientState.NotApplicable, delivery.State);
        Assert.Equal("NoLongerInRole", delivery.FailureCode);
        Assert.False(await InTenantAsync(host.Services, tenantId, services =>
            FormActionRecipientQueryFilters.Unresolved(services.GetRequiredService<ApplicationDbContext>(), tenantId)
                .AnyAsync(row => row.ExecutionId == execution.Id, Ct)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_queued_notice_of_a_voided_response_does_not_leave_and_is_not_applicable(bool whatsapp)
    {
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph()).WithFakeCloud();
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, host, "Aviso de una anulada");
        using var owner = client;
        var member = await AddMemberAsync(host, tenantId);
        if (whatsapp) await OpenChatsAsync(host, owner, tenantId, [member]);

        var role = Role.Create("Aprueban visitas", null, RoleScope.Organization, null, []).Value;
        var now = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var (definitionId, _, ids) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Visita", "ANU", 1, now);
        // Un aviso de solo texto, sin PDF ni mapa: el canal igual comprueba que la respuesta siga vigente.
        var action = whatsapp ? new FormRuleAction(FormRuleActionKind.NotifyRole) { RoleId = role.Id, Text = "Hay que aprobar {number}" }
            : new FormRuleAction(FormRuleActionKind.SendEmail)
            {
                EmailRecipient = new FormRuleEmailRecipient(FormEmailRecipientKind.Address, null, null, "destino@example.test", null),
                Text = "Hay que aprobar {number}",
            };
        var (record, execution) = await SeedAsync(host.Services, tenantId, ownerId, role, definitionId,
            Assert.Single(ids), now, action, [member.MemberId]);
        var queued = await InTenantAsync(host.Services, tenantId, async services =>
        {
            var effect = services.GetServices<IFormActionEffect>().Single(value => value.Kind == action.Kind);
            var prepared = await effect.PrepareAsync(new FormActionContext(execution, record, action), Ct);
            return await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
            {
                await prepared.LockAsync(token);
                return Result.Success(await prepared.ApplyAsync(record, execution, token));
            }, CommitPolicy.OnSuccess, Ct);
        });
        Assert.True(queued.IsSuccess);
        var voided = await InTenantAsync(host.Services, tenantId, services => services.GetRequiredService<IUnitOfWork>()
            .ExecuteInTransactionAsync(async ct =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                (await db.Set<FormRecord>().SingleAsync(row => row.Id == record.Id, ct)).Void(ownerId, "Duplicada", now);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct));
        Assert.True(voided.IsSuccess);

        var recipient = await InTenantAsync(host.Services, tenantId, services => services.GetRequiredService<ApplicationDbContext>()
            .Set<FormActionRecipient>().AsNoTracking().SingleAsync(row => row.ExecutionId == execution.Id, Ct));
        var emailTransport = new EmailProbe();
        var skipped = await DeliverAsync(host.Services, tenantId, recipient.OutboxMessageId!.Value, emailTransport);
        Assert.Equal((OutboxAttemptOutcome.Rejected, StructuredActionErrors.RecordNotCurrentCode), (skipped.Outcome, skipped.SafeCode));
        Assert.Empty(emailTransport.Destinations);
        var delivery = await InTenantAsync(host.Services, tenantId, services =>
            services.GetServices<IFormActionRecipientRetryChannel>().Single(value => value.Channel == recipient.Channel)
                .ReadDeliveryAsync(recipient, Ct));
        Assert.Equal((FormActionRecipientState.NotApplicable, (string?)null), (delivery.State, delivery.FailureCode));
    }

    private async Task<NoticeMember> AddMemberAsync(WebApplicationFactory<Program> host, Guid tenantId)
    {
        using var client = WhatsAppAttentionJourney.Client(host);
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        return new(account.UserId, await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, account.UserId, Ct), account.Email.Value);
    }

    private async Task OpenChatsAsync(WebApplicationFactory<Program> host, HttpClient owner, Guid tenantId, NoticeMember[] members)
    {
        await WhatsAppAttentionJourney.EnableAsync(factory, tenantId, Ct);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        foreach (var member in members)
        {
            var phone = WhatsAppAttentionJourney.NewPhone();
            await using (var scope = host.Services.CreateAsyncScope())
            {
                var services = scope.ServiceProvider;
                var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
                {
                    var method = LoginMethod.CreatePhone(member.UserId, PhoneNumber.Create(phone).Value);
                    method.Verify(services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
                    services.GetRequiredService<ILoginMethodRepository>().Add(method);
                    return Task.FromResult(Result.Success());
                }, CommitPolicy.OnSuccess, Ct);
                Assert.True(saved.IsSuccess);
            }
            await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, number, phone, "Abro el chat interno", Ct);
        }
    }

    private static async Task<(FormRecord Record, FormActionExecution Execution)> SeedAsync(IServiceProvider root, Guid tenantId,
        Guid ownerId, Role role, Guid definitionId, Guid recordId, DateTime now, FormRuleAction action, Guid[] memberIds)
    {
        var ruleSet = FormRuleSet.Seal(definitionId, 1, [new(FormRuleEvent.Received, [], [action])], ownerId, now);
        var rule = Assert.Single(ruleSet.ReadRules());
        var execution = FormActionExecution.Create(definitionId, recordId, ruleSet.Id, rule, Assert.Single(rule.Actions), 0, now, null);
        var saved = await InTenantAsync(root, tenantId, services => services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var record = await db.Set<FormRecord>().SingleAsync(item => item.Id == recordId, ct);
            record.SealRules(ruleSet.Id);
            db.AddRange(role, ruleSet, execution);
            db.AddRange(memberIds.Select(id => RoleAssignment.Assign(id, role.Id, RoleScope.Organization, null, null).Value));
            return Result.Success(record);
        }, CommitPolicy.OnSuccess, Ct));
        Assert.True(saved.IsSuccess);
        return (saved.Value, execution);
    }

    private static async Task RevokeAsync(IServiceProvider root, Guid tenantId, Guid roleId, Guid memberId)
    {
        var result = await InTenantAsync(root, tenantId, services => services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            db.RoleAssignments.Remove(await db.RoleAssignments.SingleAsync(row => row.RoleId == roleId && row.MemberId == memberId, ct));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct));
        Assert.True(result.IsSuccess);
    }

    private static async Task<OutboxDeliveryReceipt> DeliverAsync(IServiceProvider root, Guid tenantId, Guid messageId, EmailProbe probe)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var lease = Guid.NewGuid();
        var claim = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var message = await services.GetRequiredService<ApplicationDbContext>().OutboxMessages.SingleAsync(row => row.Id == messageId, ct);
            Assert.Equal(OutboxClaimResult.Claimed, message.TryClaim(lease, now, TimeSpan.FromSeconds(30), maxAttempts: 3));
            return Result.Success(message);
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(claim.IsSuccess);
        var row = claim.Value;
        var sender = row.Channel == OutboxChannel.Email
            ? new EmailChannelSender(probe, tenantRunner: services.GetRequiredService<TenantJobRunner>())
            : Assert.IsAssignableFrom<IChannelReceiptSender>(services.GetServices<IChannelSender>().Single(item => item.Key == row.Channel));
        var payload = services.GetRequiredService<IPayloadProtector>().Unprotect(row.EncryptedPayload);
        var receipt = await sender.SendWithReceiptAsync(payload, tenantId, Ct);
        var dispatch = services.GetRequiredService<IOutboxDispatchService>();
        var completed = await dispatch.CompleteAsync(messageId, lease, receipt, Ct);
        Assert.True(completed.IsSuccess);
        var observed = await InTenantAsync(root, tenantId,
            scoped => scoped.GetRequiredService<IOutboxDispatchService>().RecordSettlementAsync(row.Channel, messageId, Ct));
        Assert.True(observed.IsSuccess);
        return receipt;
    }

    private static async Task<T> InTenantAsync<T>(IServiceProvider root, Guid organization, Func<IServiceProvider, Task<T>> run)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(organization);
        return await run(services);
    }

    private sealed record NoticeMember(Guid UserId, Guid MemberId, string Email);

    private sealed class EmailProbe : IEmailTransport
    {
        internal List<string> Destinations { get; } = [];

        public Task<EmailSendOutcome> SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            Destinations.Add(message.To);
            return Task.FromResult(EmailSendOutcome.Sent);
        }
    }
}
