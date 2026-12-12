using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormsAccountDeletionTests
{
    private async Task<LocationWorkflow> AddLocationWorkflowAsync(Guid tenantId, Guid formId, Guid recordId,
        Guid otherRecordId, Guid ownerId, Guid accountId, DateTime utc)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var rules = FormRuleSet.Seal(formId, 1,
            [new(FormRuleEvent.Received, [], [new(FormRuleActionKind.BuildPdf)])], ownerId, utc);
        var rule = Assert.Single(rules.ReadRules());
        var action = Assert.Single(rule.Actions);
        var execution = FormActionExecution.Create(formId, recordId, rules.Id, rule, action, 0, utc, null);
        var otherExecution = FormActionExecution.Create(formId, otherRecordId, rules.Id, rule, action, 0, utc, null);
        var design = FormPdfDesignRevision.Seal(formId, 1, "{}", ownerId, utc);
        var affected = new[] { MakeFile(), MakeFile(), MakeFile() };
        var unaffected = MakeFile();
        var addressed = FormActionRecipient.Create(execution.Id, FormActionRecipientKind.Member,
            FormActionRecipientChannel.Email, accountId, null, "dirección cifrada", "texto cifrado");
        var containsLocation = FormActionRecipient.Create(execution.Id, FormActionRecipientKind.Member,
            FormActionRecipientChannel.Email, ownerId, null, "dirección ajena cifrada", "mapa cifrado");
        containsLocation.SetLocationAccount(accountId);
        var neutral = FormActionRecipient.Create(otherExecution.Id, FormActionRecipientKind.Member,
            FormActionRecipientChannel.Email, ownerId, null, "dirección conservada", "texto conservado");

        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var outbox = services.GetRequiredService<IOutbox>();
            var options = new OutboxEnqueueOptions(DiscardAfterUtc: utc.AddDays(1));
            foreach (var recipient in new[] { addressed, containsLocation, neutral })
                recipient.SetOutboxMessage(outbox.Enqueue(OutboxChannel.Email, "contenido de prueba", recipient.UserId, options));

            var db = services.GetRequiredService<ApplicationDbContext>();
            var current = await db.Set<FormRecord>().SingleAsync(row => row.Id == recordId, ct);
            var historical = FormRecord.CreateContact(formId, current.VersionId, current.Number, $"whatsapp:{Guid.NewGuid():D}",
                current.Channel, current.RespondentContactId!.Value, utc, utc);
            historical.SetLocationAccount(accountId);
            historical.Supersede(utc);
            current.RecordCorrection(historical.Id, "Versión anterior", ownerId, utc);
            var historicalExecution = FormActionExecution.Create(formId, historical.Id, rules.Id, rule, action, 0, utc, null);
            db.AddRange(historical, historicalExecution);
            db.AddRange(rules, execution, otherExecution, design, unaffected, addressed, containsLocation, neutral);
            db.AddRange(affected);
            db.AddRange(
                FormRecordDocument.Create(recordId, execution.Id, design.Id, affected[0].Id,
                    "es-AR", "America/Argentina/Buenos_Aires", accountId, utc),
                FormRecordDocument.Create(recordId, execution.Id, design.Id, affected[1].Id,
                    "en-US", "UTC", accountId, utc),
                FormRecordDocument.Create(historical.Id, historicalExecution.Id, design.Id, affected[2].Id,
                    "es-AR", "UTC", accountId, utc),
                FormRecordDocument.Create(otherRecordId, otherExecution.Id, design.Id, unaffected.Id,
                    "es-AR", "UTC", null, utc));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
        Assert.True(await services.GetRequiredService<IStructuredNoticeDeliveryGuard>()
            .CanDeliverLocationAsync(recordId, accountId, Ct));
        return new(execution.Id, [.. affected.Select(file => file.Id)], unaffected.Id, addressed.Id, containsLocation.Id, neutral.Id);

        StoredFile MakeFile() => StoredFile.Create(new StoredFileData("forms:pdf", Guid.NewGuid().ToString("N"),
            null, "respuesta.pdf", "application/pdf", 16, new string('A', 64), null, null), utc);
    }

    private static async Task AssertWorkflowPurgedAsync(IServiceProvider services, LocationWorkflow workflow,
        Guid recordId, Guid accountId)
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
        Assert.True(await db.Set<FormActionExecution>().AnyAsync(row => row.Id == workflow.ExecutionId, Ct));
        foreach (var fileId in workflow.AffectedFiles)
        {
            Assert.False(await db.Set<FormRecordDocument>().AnyAsync(row => row.FileId == fileId, Ct));
            var stored = await db.Set<StoredFile>().SingleOrDefaultAsync(row => row.Id == fileId, Ct);
            Assert.True(stored is null || stored.ReleasedAtUtc is not null);
            var download = await services.GetRequiredService<IStructuredFormDocumentSource>().OpenAsync(fileId, Ct);
            Assert.True(download.IsFailure);
        }

        Assert.True(await db.Set<FormRecordDocument>().AnyAsync(row => row.FileId == workflow.UnaffectedFile, Ct));
        Assert.Null((await db.Set<StoredFile>().SingleAsync(row => row.Id == workflow.UnaffectedFile, Ct)).ReleasedAtUtc);
        var addressed = await db.Set<FormActionRecipient>().SingleAsync(row => row.Id == workflow.Addressed, Ct);
        Assert.Null(addressed.UserId);
        Assert.Null(addressed.Address);
        Assert.Null(addressed.RenderedText);
        var withLocation = await db.Set<FormActionRecipient>().SingleAsync(row => row.Id == workflow.ContainsLocation, Ct);
        Assert.Null(withLocation.LocationAccountId);
        Assert.Null(withLocation.RenderedText);
        Assert.Equal("dirección ajena cifrada", withLocation.Address);
        foreach (var recipient in new[] { addressed, withLocation })
        {
            var message = await db.OutboxMessages.SingleAsync(row => row.Id == recipient.OutboxMessageId, Ct);
            Assert.Equal(OutboxStatus.Cancelled, message.Status);
            Assert.Empty(message.EncryptedPayload);
        }

        var neutral = await db.Set<FormActionRecipient>().SingleAsync(row => row.Id == workflow.Neutral, Ct);
        Assert.Equal("texto conservado", neutral.RenderedText);
        Assert.Equal(OutboxStatus.Pending,
            (await db.OutboxMessages.SingleAsync(row => row.Id == neutral.OutboxMessageId, Ct)).Status);
        Assert.False(await services.GetRequiredService<IStructuredNoticeDeliveryGuard>()
            .CanDeliverLocationAsync(recordId, accountId, Ct));
    }

    private sealed record LocationWorkflow(Guid ExecutionId, Guid[] AffectedFiles, Guid UnaffectedFile,
        Guid Addressed, Guid ContainsLocation, Guid Neutral);
}
