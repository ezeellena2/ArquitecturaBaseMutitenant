using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

[Collection(ApiTestGroup.Name)]
public sealed class FormEmailActionTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Two_deliveries_write_one_notice_and_missing_pdf_never_queues_plain_mail(bool attach)
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Correo del formulario");
        using var owner = client;
        var utc = new DateTime(2026, 12, 11, 17, 0, 0, DateTimeKind.Utc);
        var (formId, field, ids) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Visita", "MAIL", 1, utc, "Datos de la visita");
        var recordId = Assert.Single(ids);
        var ruleSet = FormRuleSet.Seal(formId, 1, [new(FormRuleEvent.Received, [], [new(FormRuleActionKind.SendEmail)
        {
            EmailRecipient = new FormRuleEmailRecipient(FormEmailRecipientKind.Address, null, null, "destino@example.test", null),
            Text = "Respuesta {number} · {" + field.ToString("D") + "}",
            AttachPdf = attach,
        }])], ownerId, utc);
        var rule = Assert.Single(ruleSet.ReadRules());
        var execution = FormActionExecution.Create(formId, recordId, ruleSet.Id, rule, Assert.Single(rule.Actions), 0, utc, null);
        var saved = await InTenantAsync(tenantId, services => services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var record = await db.Set<FormRecord>().SingleAsync(row => row.Id == recordId, ct);
            record.SealRules(ruleSet.Id);
            db.AddRange(ruleSet, execution);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct));
        Assert.True(saved.IsSuccess);

        var results = await Task.WhenAll(RunAsync(), RunAsync());
        Assert.All(results, result => Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null));

        await InTenantAsync(tenantId, async services =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var row = await db.Set<FormActionRecipient>().SingleAsync(item => item.ExecutionId == execution.Id, Ct);
            Assert.NotEqual("destino@example.test", row.Address);
            if (attach)
            {
                Assert.Null(row.OutboxMessageId);
                Assert.Equal((FormActionRecipientState.Failed, "NoPdf"), (row.State, row.FailureCode));
                return true;
            }

            var message = await db.OutboxMessages.SingleAsync(item => item.Id == row.OutboxMessageId, Ct);
            Assert.Equal((OutboxChannel.Email, tenantId, OutboxPriority.Notice), (message.Channel, message.TenantId, message.Priority));
            var payload = services.GetRequiredService<IPayloadProtector>().Unprotect(message.EncryptedPayload);
            var email = JsonSerializer.Deserialize<EmailMessage>(payload)!;
            Assert.Equal("destino@example.test", email.To);
            Assert.Equal("Visita · MAIL-000001", email.Subject);
            Assert.Contains("Datos de la visita", email.TextBody);
            Assert.Null(email.Attachments);

            var reader = services.GetRequiredService<IFormActionRecipientRepository>();
            Assert.Equal(FormActionRecipientState.Pending, (await reader.ReadEmailDeliveryAsync(row, Ct)).State);
            var uow = services.GetRequiredService<IUnitOfWork>();
            var delivered = await uow.ExecuteInTransactionAsync(_ =>
            {
                message.MarkSent(utc.AddMinutes(1));
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(delivered.IsSuccess);
            Assert.Equal(FormActionRecipientState.Pending, row.State);
            var deliveries = await reader.ReadEmailDeliveriesAsync([message.Id, Guid.NewGuid()], Ct);
            Assert.Equal(FormActionRecipientState.Sent, Assert.Single(deliveries).Value.State);

            var copied = await uow.ExecuteInTransactionAsync(async ct =>
            {
                var participant = services.GetServices<IOutboxRetentionParticipant>()
                    .Single(item => item.GetType().Name == "FormEmailRetentionParticipant");
                await participant.ConsolidateOrganizationAsync(tenantId,
                    [new OutboxRetentionItem(message.Id, OutboxChannel.Email, OutboxStatus.Sent, null, tenantId, utc.AddMinutes(1))], ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(copied.IsSuccess);
            Assert.Equal(FormActionRecipientState.Sent, (await reader.ReadEmailDeliveryAsync(row, Ct)).State);
            Assert.Equal(FormActionRecipientState.Sent, row.State);
            return true;
        });

        var path = $"{FormsTestData.Forms}/{formId:D}/records/{recordId:D}/workflow";
        var workflow = await owner.GetFromJsonAsync<JsonElement>(path, Ct);
        var notice = Assert.Single(workflow.GetProperty("activity").EnumerateArray());
        var delivery = Assert.Single(notice.GetProperty("recipients").EnumerateArray());
        Assert.Equal("Email", delivery.GetProperty("channel").GetString());
        Assert.Equal("destino@example.test", delivery.GetProperty("address").GetString());
        Assert.Equal(attach ? "Failed" : "Sent", delivery.GetProperty("state").GetString());
        Assert.False(delivery.GetProperty("canRetry").GetBoolean());

        Task<Result> RunAsync() => InTenantAsync(tenantId, services =>
            services.GetRequiredService<IFormActionService>().ConsumeAsync(new ExecuteFormAction(tenantId, execution.Id), Ct));
    }

    private async Task<T> InTenantAsync<T>(Guid tenantId, Func<IServiceProvider, Task<T>> execute)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await execute(scope.ServiceProvider);
    }
}
