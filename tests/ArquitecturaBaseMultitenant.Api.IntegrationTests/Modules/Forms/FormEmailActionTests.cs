using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Messaging.Email;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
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

    [Fact]
    public async Task A_notice_left_without_its_pdf_is_retried_with_the_pdf_once_it_is_built()
    {
        await using var host = factory.WithWebHostBuilder(builder => builder.UseSetting("Forms:EnableDocumentNotices", "true"));
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, host, "Correo sin PDF");
        using var owner = client;
        var utc = new DateTime(2026, 12, 12, 17, 0, 0, DateTimeKind.Utc);
        var (formId, _, ids) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Visita", "PDF", 1, utc, "Datos");
        var recordId = Assert.Single(ids);
        var ruleSet = FormRuleSet.Seal(formId, 1, [new(FormRuleEvent.Received, [], [new(FormRuleActionKind.BuildPdf),
            new(FormRuleActionKind.SendEmail)
            {
                EmailRecipient = new FormRuleEmailRecipient(FormEmailRecipientKind.Address, null, null, "destino@example.test", null),
                Text = "Respuesta {number}",
                AttachPdf = true,
            }])], ownerId, utc);
        var rule = Assert.Single(ruleSet.ReadRules());
        var build = FormActionExecution.Create(formId, recordId, ruleSet.Id, rule, rule.Actions[0], 0, utc, null);
        var email = FormActionExecution.Create(formId, recordId, ruleSet.Id, rule, rule.Actions[1], 1, utc, null);
        var saved = await InTenantAsync(host, tenantId, services => services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            (await db.Set<FormRecord>().SingleAsync(row => row.Id == recordId, ct)).SealRules(ruleSet.Id);
            db.AddRange(ruleSet, build, email);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct));
        Assert.True(saved.IsSuccess);

        await InTenantAsync(host, tenantId, async services =>
        {
            await services.GetRequiredService<IFormActionService>().GiveUpAsync(new ExecuteFormAction(tenantId, build.Id), Ct);
            return true;
        });
        Assert.True((await RunAsync(email.Id)).IsSuccess);
        var path = $"{FormsTestData.Forms}/{formId:D}/records/{recordId:D}";
        var stalled = await RecipientAsync();
        Assert.Equal(("Failed", "NoPdf"), (stalled.GetProperty("state").GetString(), stalled.GetProperty("failureCode").GetString()));
        Assert.False(stalled.GetProperty("canRetry").GetBoolean());
        var recipientPath = $"{path}/executions/{email.Id:D}/recipients/{stalled.GetProperty("id").GetGuid():D}/retry";
        var version = stalled.GetProperty("version").GetUInt32();
        using (var tooSoon = await FormsTestData.PostIdempotentAsync(owner, recipientPath, new { version }))
            Assert.Equal(HttpStatusCode.Conflict, tooSoon.StatusCode);

        var failedBuild = await InTenantAsync(host, tenantId, services => services.GetRequiredService<ApplicationDbContext>()
            .Set<FormActionExecution>().AsNoTracking().SingleAsync(row => row.Id == build.Id, Ct));
        using (var rebuilt = await FormsTestData.PostIdempotentAsync(owner, $"{path}/executions/{build.Id:D}/retry",
            new { version = failedBuild.Version }))
            Assert.True(rebuilt.IsSuccessStatusCode, await rebuilt.Content.ReadAsStringAsync(Ct));
        Assert.True((await RunAsync(build.Id)).IsSuccess);

        var ready = await RecipientAsync();
        Assert.True(ready.GetProperty("canRetry").GetBoolean());
        using (var retried = await FormsTestData.PostIdempotentAsync(owner, recipientPath, new { version = ready.GetProperty("version").GetUInt32() }))
            Assert.True(retried.IsSuccessStatusCode, await retried.Content.ReadAsStringAsync(Ct));

        await InTenantAsync(host, tenantId, async services =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var row = await db.Set<FormActionRecipient>().SingleAsync(item => item.ExecutionId == email.Id, Ct);
            var message = await db.OutboxMessages.SingleAsync(item => item.Id == row.OutboxMessageId, Ct);
            var sent = JsonSerializer.Deserialize<EmailMessage>(services.GetRequiredService<IPayloadProtector>().Unprotect(message.EncryptedPayload))!;
            var pdfs = await db.Set<FormRecordDocument>().Where(document => document.ExecutionId == build.Id)
                .Select(document => document.FileId).ToArrayAsync(Ct);
            Assert.Contains(Assert.Single(sent.Attachments!).FileId, pdfs);
            return true;
        });

        Task<Result> RunAsync(Guid executionId) => InTenantAsync(host, tenantId, services =>
            services.GetRequiredService<IFormActionService>().ConsumeAsync(new ExecuteFormAction(tenantId, executionId), Ct));

        async Task<JsonElement> RecipientAsync()
        {
            var workflow = await owner.GetFromJsonAsync<JsonElement>($"{path}/workflow", Ct);
            var notice = Assert.Single(workflow.GetProperty("activity").EnumerateArray(), item =>
                item.TryGetProperty("executionId", out var id) && id.ValueKind == JsonValueKind.String && id.GetGuid() == email.Id);
            return Assert.Single(notice.GetProperty("recipients").EnumerateArray());
        }
    }

    [Fact]
    public async Task An_uncertain_pdf_holds_the_next_notice_and_retrying_it_builds_the_pdf_once()
    {
        var flow = await SeedPdfAndEmailAsync("PDF en duda", "DUD");
        var (host, owner, tenantId, build, email) = (flow.Host, flow.Owner, flow.TenantId, flow.Build, flow.Email);
        await using var hostLifetime = host;
        using var ownerLifetime = owner;
        await ChangeAsync(host, tenantId, async db =>
            (await db.Set<FormActionExecution>().SingleAsync(row => row.Id == build.Id, Ct)).Start());
        await InTenantAsync(host, tenantId, async services =>
        {
            await services.GetRequiredService<IFormActionService>().GiveUpAsync(new ReconcileFormAction(tenantId, build.Id), Ct);
            return true;
        });
        var uncertain = await ExecutionAsync(host, tenantId, build.Id);
        Assert.Equal(FormActionExecutionState.Uncertain, uncertain.State);

        // La siguiente espera a que se resuelva: no sale un correo sin PDF.
        Assert.True((await RunAsync(host, tenantId, email.Id)).IsSuccess);
        Assert.Equal(FormActionExecutionState.Pending, (await ExecutionAsync(host, tenantId, email.Id)).State);

        // «Reintentar» lo vuelve a armar en lugar de terminar en NoPdf.
        using (var retried = await FormsTestData.PostIdempotentAsync(owner,
            $"{FormsTestData.Forms}/{flow.FormId:D}/records/{flow.RecordId:D}/executions/{build.Id:D}/retry", new { version = uncertain.Version }))
            Assert.True(retried.IsSuccessStatusCode, await retried.Content.ReadAsStringAsync(Ct));
        Assert.True((await RunAsync(host, tenantId, build.Id)).IsSuccess);
        Assert.True((await RunAsync(host, tenantId, build.Id)).IsSuccess);
        Assert.Equal(FormActionExecutionState.Done, (await ExecutionAsync(host, tenantId, build.Id)).State);
        var copies = await InTenantAsync(host, tenantId, services => services.GetRequiredService<ApplicationDbContext>()
            .Set<FormRecordDocument>().CountAsync(document => document.ExecutionId == build.Id, Ct));
        Assert.True(copies > 0);

        Assert.True((await RunAsync(host, tenantId, email.Id)).IsSuccess);
        Assert.Equal(FormActionExecutionState.Done, (await ExecutionAsync(host, tenantId, email.Id)).State);
        Assert.Equal(copies, await InTenantAsync(host, tenantId, services => services.GetRequiredService<ApplicationDbContext>()
            .Set<FormRecordDocument>().CountAsync(document => document.ExecutionId == build.Id, Ct)));
    }

    [Fact]
    public async Task An_email_whose_pdf_could_not_be_opened_with_the_module_off_is_retried_once_it_is_back()
    {
        var flow = await SeedPdfAndEmailAsync("Correo con el módulo apagado", "APA");
        var (host, owner, tenantId, build, email) = (flow.Host, flow.Owner, flow.TenantId, flow.Build, flow.Email);
        await using var hostLifetime = host;
        using var ownerLifetime = owner;
        Assert.True((await RunAsync(host, tenantId, build.Id)).IsSuccess);
        Assert.True((await RunAsync(host, tenantId, email.Id)).IsSuccess);
        var queued = await InTenantAsync(host, tenantId, services => services.GetRequiredService<ApplicationDbContext>()
            .Set<FormActionRecipient>().AsNoTracking().SingleAsync(row => row.ExecutionId == email.Id, Ct));

        await FormPublicationExecutionTests.SetFormsEnabledAsync(host.Services, tenantId, enabled: false);
        var receipt = await DispatchEmailAsync(host, tenantId, queued.OutboxMessageId!.Value);
        Assert.Equal(FormActionEmailDelivery.AttachmentUnavailableCode, receipt.SafeCode);
        await FormPublicationExecutionTests.SetFormsEnabledAsync(host.Services, tenantId, enabled: true);

        var path = $"{FormsTestData.Forms}/{flow.FormId:D}/records/{flow.RecordId:D}";
        var workflow = await owner.GetFromJsonAsync<JsonElement>($"{path}/workflow", Ct);
        var notice = Assert.Single(workflow.GetProperty("activity").EnumerateArray(), item =>
            item.TryGetProperty("executionId", out var id) && id.ValueKind == JsonValueKind.String && id.GetGuid() == email.Id);
        var failed = Assert.Single(notice.GetProperty("recipients").EnumerateArray());
        Assert.Equal(("Failed", FormActionEmailDelivery.AttachmentUnavailableCode),
            (failed.GetProperty("state").GetString(), failed.GetProperty("failureCode").GetString()));
        Assert.True(failed.GetProperty("canRetry").GetBoolean());
        using (var retried = await FormsTestData.PostIdempotentAsync(owner,
            $"{path}/executions/{email.Id:D}/recipients/{failed.GetProperty("id").GetGuid():D}/retry",
            new { version = failed.GetProperty("version").GetUInt32() }))
            Assert.True(retried.IsSuccessStatusCode, await retried.Content.ReadAsStringAsync(Ct));
        var again = await InTenantAsync(host, tenantId, services => services.GetRequiredService<ApplicationDbContext>()
            .Set<FormActionRecipient>().AsNoTracking().SingleAsync(row => row.ExecutionId == email.Id, Ct));
        Assert.NotEqual(queued.OutboxMessageId, again.OutboxMessageId);
        Assert.True((await DispatchEmailAsync(host, tenantId, again.OutboxMessageId!.Value)).IsAccepted);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Reconciling_a_notice_of_a_voided_response_keeps_what_already_left_through_the_queue(bool giveUp)
    {
        var flow = await SeedPdfAndEmailAsync("Conciliar anulada", giveUp ? "CAG" : "CAN");
        var (host, owner, tenantId, build, email) = (flow.Host, flow.Owner, flow.TenantId, flow.Build, flow.Email);
        await using var hostLifetime = host;
        using var ownerLifetime = owner;
        Assert.True((await RunAsync(host, tenantId, build.Id)).IsSuccess);
        Assert.True((await RunAsync(host, tenantId, email.Id)).IsSuccess);
        await ChangeAsync(host, tenantId, async db =>
        {
            (await db.Set<FormActionExecution>().SingleAsync(row => row.Id == email.Id, Ct)).Start();
            (await db.Set<FormRecord>().SingleAsync(row => row.Id == flow.RecordId, Ct))
                .Void(flow.OwnerId, "Duplicada", new DateTime(2026, 12, 12, 18, 0, 0, DateTimeKind.Utc));
        });

        var message = new ReconcileFormAction(tenantId, email.Id);
        await InTenantAsync(host, tenantId, async services =>
        {
            var actions = services.GetRequiredService<IFormActionService>();
            if (giveUp) await actions.GiveUpAsync(message, Ct);
            else Assert.True((await actions.ConsumeAsync(message, Ct)).IsSuccess);
            return true;
        });
        Assert.Equal(FormActionExecutionState.Done, (await ExecutionAsync(host, tenantId, email.Id)).State);
    }

    private async Task<PdfAndEmail> SeedPdfAndEmailAsync(string name, string prefix)
    {
        var host = factory.WithWebHostBuilder(builder => builder.UseSetting("Forms:EnableDocumentNotices", "true"));
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, host, name);
        var utc = new DateTime(2026, 12, 12, 17, 0, 0, DateTimeKind.Utc);
        var (formId, _, ids) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Visita", prefix, 1, utc, "Datos");
        var recordId = Assert.Single(ids);
        var ruleSet = FormRuleSet.Seal(formId, 1, [new(FormRuleEvent.Received, [], [new(FormRuleActionKind.BuildPdf),
            new(FormRuleActionKind.SendEmail)
            {
                EmailRecipient = new FormRuleEmailRecipient(FormEmailRecipientKind.Address, null, null, "destino@example.test", null),
                Text = "Respuesta {number}",
                AttachPdf = true,
            }])], ownerId, utc);
        var rule = Assert.Single(ruleSet.ReadRules());
        var build = FormActionExecution.Create(formId, recordId, ruleSet.Id, rule, rule.Actions[0], 0, utc, null);
        var email = FormActionExecution.Create(formId, recordId, ruleSet.Id, rule, rule.Actions[1], 1, utc, null);
        await ChangeAsync(host, tenantId, async db =>
        {
            (await db.Set<FormRecord>().SingleAsync(row => row.Id == recordId, Ct)).SealRules(ruleSet.Id);
            db.AddRange(ruleSet, build, email);
        });
        return new(host, client, tenantId, ownerId, formId, recordId, build, email);
    }

    private static async Task ChangeAsync(WebApplicationFactory<Program> host, Guid tenantId, Func<ApplicationDbContext, Task> change)
    {
        var saved = await InTenantAsync(host, tenantId, services => services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async _ =>
        {
            await change(services.GetRequiredService<ApplicationDbContext>());
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct));
        Assert.True(saved.IsSuccess);
    }

    private static Task<FormActionExecution> ExecutionAsync(WebApplicationFactory<Program> host, Guid tenantId, Guid executionId) =>
        InTenantAsync(host, tenantId, services => services.GetRequiredService<ApplicationDbContext>()
            .Set<FormActionExecution>().AsNoTracking().SingleAsync(row => row.Id == executionId, Ct));

    private static Task<Result> RunAsync(WebApplicationFactory<Program> host, Guid tenantId, Guid executionId) =>
        InTenantAsync(host, tenantId, services =>
            services.GetRequiredService<IFormActionService>().ConsumeAsync(new ExecuteFormAction(tenantId, executionId), Ct));

    // Como el despachador: reserva la fila, la manda por el canal de correo con su organización y confirma el resultado.
    private static async Task<OutboxDeliveryReceipt> DispatchEmailAsync(WebApplicationFactory<Program> host, Guid tenantId, Guid messageId)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddMinutes(1);
        var lease = Guid.NewGuid();
        var claim = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var message = await services.GetRequiredService<ApplicationDbContext>().OutboxMessages.SingleAsync(row => row.Id == messageId, ct);
            Assert.Equal(OutboxClaimResult.Claimed, message.TryClaim(lease, now, TimeSpan.FromSeconds(30), maxAttempts: 3));
            return Result.Success(message);
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(claim.IsSuccess);
        var sender = new EmailChannelSender(new AcceptingTransport(), tenantRunner: services.GetRequiredService<TenantJobRunner>());
        var receipt = await sender.SendWithReceiptAsync(
            services.GetRequiredService<IPayloadProtector>().Unprotect(claim.Value.EncryptedPayload), tenantId, Ct);
        Assert.True((await services.GetRequiredService<IOutboxDispatchService>().CompleteAsync(messageId, lease, receipt, Ct)).IsSuccess);
        Assert.True((await InTenantAsync(host, tenantId, scoped => scoped.GetRequiredService<IOutboxDispatchService>()
            .RecordSettlementAsync(OutboxChannel.Email, messageId, Ct))).IsSuccess);
        return receipt;
    }

    private sealed record PdfAndEmail(WebApplicationFactory<Program> Host, HttpClient Owner, Guid TenantId, Guid OwnerId, Guid FormId,
        Guid RecordId, FormActionExecution Build, FormActionExecution Email);

    private sealed class AcceptingTransport : IEmailTransport
    {
        public Task<EmailSendOutcome> SendAsync(EmailMessage message, CancellationToken cancellationToken) =>
            Task.FromResult(EmailSendOutcome.Sent);
    }

    private Task<T> InTenantAsync<T>(Guid tenantId, Func<IServiceProvider, Task<T>> execute) => InTenantAsync(factory, tenantId, execute);

    private static async Task<T> InTenantAsync<T>(WebApplicationFactory<Program> host, Guid tenantId, Func<IServiceProvider, Task<T>> execute)
    {
        await using var scope = host.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await execute(scope.ServiceProvider);
    }
}
