using System.Globalization;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ClosedXML.Excel;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

[Collection(ApiTestGroup.Name)]
public sealed class FormDocumentAutoLoadTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task Document_invalidation_is_visible_only_in_the_active_organization_with_live_record_read_permission()
    {
        var (business, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Avisos de documentos");
        using var browser = business;
        using var memberBrowser = FormsTestData.Client(factory);
        var member = await AccountJourney.RegisterAsync(factory, memberBrowser, Ct);
        await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, member.UserId, Ct);

        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
        var guard = services.GetServices<ILiveNoticeTopicGuard>().Single(topic => topic.Handles(LiveNoticeKind.FormDocumentChanged));
        var address = LiveNoticeAddress.Tenant(tenantId);
        var signal = new LiveNoticeDelivery(address, new LiveNotice(LiveNoticeKind.FormDocumentChanged, tenantId));
        Assert.True(await guard.IsVisibleAsync(ownerId, Access.Business, tenantId, signal, Ct));
        Assert.False(await guard.IsVisibleAsync(member.UserId, Access.Business, tenantId, signal, Ct));
        Assert.False(await guard.IsVisibleAsync(ownerId, Access.Business, Guid.NewGuid(), signal, Ct));
        Assert.False(await guard.IsVisibleAsync(ownerId, Access.Consumer, tenantId, signal, Ct));
        Assert.False(await guard.IsVisibleAsync(ownerId, Access.Business, tenantId,
            signal with { Notice = signal.Notice with { Id = Guid.NewGuid() } }, Ct));
    }

    [Fact]
    public async Task Auto_load_uses_only_the_latest_twenty_human_confirmations_and_commits_with_one_notice()
    {
        var channel = new ReplyChannel();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services
            .RemoveAll<IStructuredRecordActionChannel>().AddSingleton<IStructuredRecordActionChannel>(channel)
            .RemoveAll<IStructuredDocumentOriginGuard>().AddSingleton<IStructuredDocumentOriginGuard>(channel)
            .RemoveAll<IStructuredInboxAccess>().AddSingleton<IStructuredInboxAccess>(channel)
            .RemoveAll<IPlatformTenantFeatureAvailability>().AddSingleton<IPlatformTenantFeatureAvailability>(channel)));
        var (business, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, host, "Carga segura");
        using var browser = business;
        var batch = await SeedAsync(tenantId, ownerId);

        // Hay 20 revisiones, pero la más antigua todavía está en la muestra y fue corregida.
        Assert.True((await ConsumeAsync(host.Services, batch.Job)).IsSuccess);
        Assert.Equal(FormDocumentState.Proposed, (await ReadAsync(tenantId, batch.Job.DocumentId)).State);
        Assert.Empty(channel.Notices);

        await AddAnotherConfirmationAsync(tenantId, ownerId, batch);
        channel.ReplyAvailable = false;
        var failed = await ConsumeAsync(host.Services, batch.Job);
        Assert.Equal(StructuredActionErrors.WindowClosedCode, failed.Error.Code);
        Assert.Equal(FormDocumentState.Proposed, (await ReadAsync(tenantId, batch.Job.DocumentId)).State);

        channel.ReplyAvailable = true;
        Assert.True((await ConsumeAsync(host.Services, batch.Job)).IsSuccess);
        Assert.True((await ConsumeAsync(host.Services, batch.Job)).IsSuccess);
        var stored = await ReadAsync(tenantId, batch.Job.DocumentId);
        var record = Assert.IsType<FormRecord>(stored.Record);
        Assert.Equal(FormDocumentState.AutoLoaded, stored.State);
        Assert.Equal(22, record.Number);
        Assert.Equal(ownerId, record.RespondentUserId);
        Assert.Equal(batch.Job.DocumentId, record.SourceDocumentId);
        Assert.Equal(FormRecord.WhatsAppChannel, record.Channel);
        Assert.Equal(StructuredRecordCapture.DocumentSourceKey(batch.Job.DocumentId), record.SourceKey);
        var notice = Assert.Single(channel.Notices);
        Assert.Equal(record.Id, notice.Key);
        Assert.Equal(batch.Origin, notice.DocumentOrigin);
        Assert.Contains("ACT-000022", notice.Text, StringComparison.Ordinal);

        var path = $"{FormsTestData.Forms}/{batch.DefinitionId:D}/records/{record.Id:D}";
        using var detail = await browser.GetFromJsonAsync<JsonDocument>(path, Ct);
        var source = detail!.RootElement.GetProperty("sourceDocument");
        Assert.Equal(batch.Job.DocumentId, source.GetProperty("id").GetGuid());
        Assert.Equal("visita.pdf", source.GetProperty("fileName").GetString());
        Assert.Equal(record.CreatedAtUtc, source.GetProperty("autoLoadedAtUtc").GetDateTime());
        Assert.False(source.TryGetProperty("reviewedBy", out _));

        channel.AllowInbox = false;
        using var restricted = await browser.GetFromJsonAsync<JsonDocument>(path, Ct);
        Assert.NotNull(restricted);
        Assert.False(restricted.RootElement.TryGetProperty("sourceDocument", out _));
    }

    [Fact]
    public async Task Spreadsheet_auto_load_persists_two_payments_totalling_300_across_redeliveries()
    {
        var (business, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Planillas cobros");
        using var browser = business;

        var channel = new ReplyChannel();
        var conversation = new CapturedDocumentConversation();
        var queue = new CapturedAutoLoadQueue();
        var reader = new SheetImporteReader();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services
            .RemoveAll<IStructuredRecordActionChannel>().AddSingleton<IStructuredRecordActionChannel>(channel)
            .RemoveAll<IStructuredDocumentOriginGuard>().AddSingleton<IStructuredDocumentOriginGuard>(channel)
            .RemoveAll<IStructuredInboxAccess>().AddSingleton<IStructuredInboxAccess>(channel)
            .RemoveAll<IPlatformTenantFeatureAvailability>().AddSingleton<IPlatformTenantFeatureAvailability>(channel)
            .RemoveAll<IStructuredDocumentConversation>().AddSingleton<IStructuredDocumentConversation>(conversation)
            .RemoveAll<IStructuredDocumentReader>().AddSingleton<IStructuredDocumentReader>(reader)
            .RemoveAll<IMessageQueue>().AddSingleton<IMessageQueue>(queue)));

        var setup = await SeedPublishedSpreadsheetFormAsync(host.Services, tenantId, ownerId);
        var notaReadJob = await StageSpreadsheetDocumentAsync(host.Services, tenantId, ownerId,
            BuildWorkbookBytes(includeTableTotal: true, includeSideNote: true), "nota.xlsx");
        channel.CaptureChannelId = notaReadJob.ChannelId;

        // Lectura real y reentrega en un ámbito nuevo: la base y el estado del documento impiden repetir mapeos, avisos o encolados.
        Assert.True((await ConsumeReadAsync(host.Services, notaReadJob)).IsSuccess);
        Assert.True((await ConsumeReadAsync(host.Services, notaReadJob)).IsSuccess);
        Assert.Equal(1, reader.MapCalls);
        var receivedMessage = Assert.Single(conversation.Messages);
        Assert.Equal(StructuredDocumentMessageKind.SpreadsheetReceived, receivedMessage.Kind);
        Assert.Equal(2, receivedMessage.Count);
        var autoLoadJob = Assert.Single(queue.AutoLoadJobs);

        // Autocarga real y reentrega en ámbitos nuevos: FormAutoLoadRowService + FormAutoLoadGuard + PostgreSQL persisten solo dos cobros.
        Assert.True((await ConsumeAsync(host.Services, autoLoadJob)).IsSuccess);
        Assert.True((await ConsumeAsync(host.Services, autoLoadJob)).IsSuccess);

        var notaOutcome = await ReadSpreadsheetOutcomeAsync(host.Services, tenantId, setup.DefinitionId, notaReadJob.DocumentId);
        Assert.Equal(new[] { 2, 3 }, notaOutcome.SourceRows);
        Assert.All(notaOutcome.States, state => Assert.Equal(FormDocumentState.AutoLoaded, state));
        Assert.Equal(new[] { 21, 22 }, notaOutcome.RecordNumbers);
        Assert.Equal(new[] { 100m, 200m }, notaOutcome.Amounts);
        Assert.Equal(300m, notaOutcome.Amounts.Sum());
        Assert.Equal(2, channel.Notices.Count);
        Assert.Equal(notaOutcome.RecordIds, channel.Notices.Select(item => item.Key).ToArray());
        Assert.Empty(channel.Offers);

        // Barrera real en PostgreSQL/servicio contra reintentos directos con la misma clave de origen del documento.
        var replay = await TryReplayFirstRecordAsync(host.Services, tenantId, ownerId, setup.DefinitionId, setup.VersionId,
            setup.FieldId, notaOutcome.ChildIds[0]);
        Assert.NotNull(replay);
        Assert.Equal(notaOutcome.RecordIds[0], replay.RecordId);
        Assert.Equal(2, (await ReadSpreadsheetOutcomeAsync(host.Services, tenantId, setup.DefinitionId, notaReadJob.DocumentId)).RecordIds.Length);
    }

    [Fact]
    public async Task Manual_spreadsheet_sum_without_table_metadata_auto_loads_only_valid_rows_totalling_300_and_offers_the_aggregate_for_review()
    {
        var (business, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Planilla suma manual");
        using var browser = business;

        var channel = new ReplyChannel();
        var conversation = new CapturedDocumentConversation();
        var queue = new CapturedAutoLoadQueue();
        var reader = new SheetImporteReader();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services
            .RemoveAll<IStructuredRecordActionChannel>().AddSingleton<IStructuredRecordActionChannel>(channel)
            .RemoveAll<IStructuredDocumentOriginGuard>().AddSingleton<IStructuredDocumentOriginGuard>(channel)
            .RemoveAll<IStructuredInboxAccess>().AddSingleton<IStructuredInboxAccess>(channel)
            .RemoveAll<IPlatformTenantFeatureAvailability>().AddSingleton<IPlatformTenantFeatureAvailability>(channel)
            .RemoveAll<IStructuredDocumentConversation>().AddSingleton<IStructuredDocumentConversation>(conversation)
            .RemoveAll<IStructuredDocumentReader>().AddSingleton<IStructuredDocumentReader>(reader)
            .RemoveAll<IMessageQueue>().AddSingleton<IMessageQueue>(queue)));

        var setup = await SeedPublishedSpreadsheetFormAsync(host.Services, tenantId, ownerId);
        var manualReadJob = await StageSpreadsheetDocumentAsync(host.Services, tenantId, ownerId,
            BuildWorkbookBytes(includeTableTotal: false, includeSideNote: false), "manual.xlsx");
        channel.CaptureChannelId = manualReadJob.ChannelId;

        Assert.True((await ConsumeReadAsync(host.Services, manualReadJob)).IsSuccess);
        var manualAutoLoadJob = Assert.Single(queue.AutoLoadJobs);
        Assert.True((await ConsumeAsync(host.Services, manualAutoLoadJob)).IsSuccess);
        Assert.True((await ConsumeAsync(host.Services, manualAutoLoadJob)).IsSuccess);

        var manualOutcome = await ReadSpreadsheetOutcomeAsync(host.Services, tenantId, setup.DefinitionId, manualReadJob.DocumentId);
        Assert.Equal(new[] { 2, 3, 4 }, manualOutcome.SourceRows);
        Assert.Equal(new[] { FormDocumentState.AutoLoaded, FormDocumentState.AutoLoaded, FormDocumentState.Proposed }, manualOutcome.States);
        Assert.Equal(new[] { 21, 22 }, manualOutcome.RecordNumbers);
        Assert.Equal(new[] { 100m, 200m }, manualOutcome.Amounts);
        Assert.Equal(300m, manualOutcome.Amounts.Sum());
        Assert.Equal(2, channel.Notices.Count);
        var offeredReview = Assert.Single(channel.Offers);
        Assert.Equal(manualOutcome.ChildIds[2], offeredReview.Source.DocumentId);
    }

    private static async Task<(Guid DefinitionId, Guid VersionId, Guid FieldId)> SeedPublishedSpreadsheetFormAsync(
        IServiceProvider root, Guid tenantId, Guid ownerId)
    {
        using var scope = root.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var draft = FormDefinition.Create("Cobranzas", "COB", FormAudience.Both, "Registrar",
            [new(null, FormQuestionType.Number, "Importe", null, true, null, 2, null, null, null, null, [])], []).Value.ReadDraft();
        var fieldId = draft.Questions[0].FieldId;
        var reading = new FormReading("Cobros", false,
            [new(fieldId, "Importe del cobro", [FormFixedValidation.Amount], null)], [fieldId], null);
        var definition = FormDefinition.CreateCopy("Cobranzas", "COB", draft with { Reading = reading }).Value;
        Assert.True(definition.SetAutoLoad(true));
        var version = FormVersion.Seal(definition, 1, ownerId, now.AddDays(-2)).Value;
        var state = FormDefinitionState.Create(definition.Id);
        state.LockPrefix(now.AddDays(-2));
        var publication = FormPublication.Create(definition.Id, version.Id, ownerId, now.AddDays(-2));
        Assert.True(publication.BeginPreparing().IsSuccess);
        Assert.True(publication.PublishAndActivate(state, now.AddDays(-2)).IsSuccess);
        var settings = FormOrganizationSettings.Create();
        Assert.True(settings.UpdateDocumentLimits(FormDocumentLimits.Defaults with { LoadsPerSpreadsheet = 3 },
            FormDocumentLimits.Maximums).IsSuccess);

        var db = services.GetRequiredService<ApplicationDbContext>();
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            db.AddRange(definition, version, state, publication, settings);
            for (var index = 0; index < 20; index++)
            {
                var at = now.AddHours(-24).AddMinutes(index);
                var amount = 10m + index;
                var hash = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
                var file = StoredFile.Create(new StoredFileData(FormDocument.FileUse, Guid.NewGuid().ToString("N"),
                    null, "previo.pdf", FileMediaTypes.Pdf, 16, hash, null, null), at);
                var document = FormDocument.Receive(file.Id, Guid.NewGuid(), Guid.NewGuid(), FormDocumentInbox.Internal, ownerId, null, at);
                Assert.True(document.BeginRead("[]", at));
                Assert.True(document.FinishClassified(hash, "{}", [definition.Id], null, at));
                var operation = Assert.IsType<Guid>(document.ChooseReadCandidate(definition.Id, version.Id, at));
                var checkedField = new FormDocumentCheckedValue(fieldId, FormFixedValidationStatus.Valid, new(fieldId, Number: amount));
                Assert.True(document.FinishExtracted(operation, JsonSerializer.Serialize(new[] { checkedField }, Json), at));
                var record = FormRecord.CreateMember(definition.Id, version.Id, state.IssueNextNumber(),
                    StructuredRecordCapture.DocumentSourceKey(document.Id), FormRecord.WhatsAppChannel, ownerId, [], at, at);
                record.SealDocumentSource(document.Id);
                Assert.True(document.MarkConfirmed(record.Id, ownerId, at).IsSuccess);
                db.AddRange(file, document, record, FormRecordValue.ForNumber(record.Id, fieldId, amount));
            }
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
        return (definition.Id, version.Id, fieldId);
    }

    private static async Task<ReadFormDocument> StageSpreadsheetDocumentAsync(IServiceProvider root, Guid tenantId, Guid ownerId,
        byte[] bytes, string fileName)
    {
        using var scope = root.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
        await using var upload = new MemoryStream(bytes);
        var stored = await services.GetRequiredService<IFileStore>()
            .PutAsync(new FileObject(Guid.NewGuid(), FileMediaTypes.ExcelOpenXml, bytes.Length, "whatsapp", tenantId), upload, Ct);
        var files = services.GetRequiredService<StoredFileWriter>();
        var db = services.GetRequiredService<ApplicationDbContext>();
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        Guid fileId = Guid.Empty;
        var savedFile = await unitOfWork.ExecuteInTransactionAsync(_ =>
        {
            var file = files.Add(new VerifiedFile("whatsapp:chat", stored.StorageKey, null, fileName,
                FileMediaTypes.ExcelOpenXml, bytes.Length, sha256, null, null, tenantId));
            fileId = file.Id;
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(savedFile.IsSuccess);

        Guid documentId = Guid.Empty;
        var saved = await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var document = FormDocument.Receive(fileId, Guid.NewGuid(), Guid.NewGuid(), FormDocumentInbox.Internal, ownerId, null, now);
            db.Add(document);
            Assert.True(await files.TryRetainAsync(fileId, FormDocument.FileUse, document.Id, token));
            documentId = document.Id;
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
        return new ReadFormDocument(tenantId, documentId, Guid.NewGuid());
    }

    private static async Task<Result> ConsumeReadAsync(IServiceProvider root, ReadFormDocument job)
    {
        using var scope = root.CreateScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(job.TenantId!.Value, TenantKind.Business);
        return await services.GetRequiredService<IFormDocumentService>().ConsumeAsync(job, Ct);
    }

    private static async Task<StructuredRecordReceipt?> TryReplayFirstRecordAsync(IServiceProvider root, Guid tenantId, Guid ownerId,
        Guid definitionId, Guid versionId, Guid fieldId, Guid childDocumentId)
    {
        using var scope = root.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var capture = new StructuredRecordCapture(StructuredRecordCapture.DocumentSourceKey(childDocumentId), definitionId, versionId,
            StructuredRecipient.Member(ownerId), now, [new(fieldId, Number: 100m)])
        {
            SourceDocumentId = childDocumentId,
        };
        var result = await services.GetRequiredService<IFormRecordService>().TryReplayAsync(capture, [], Ct);
        Assert.True(result.IsSuccess);
        return result.Value;
    }

    private static async Task<SpreadsheetPersistenceOutcome> ReadSpreadsheetOutcomeAsync(IServiceProvider root, Guid tenantId,
        Guid definitionId, Guid parentDocumentId)
    {
        using var scope = root.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var parent = await db.Set<FormDocument>().AsNoTracking().SingleAsync(row => row.Id == parentDocumentId, Ct);
        var children = await db.Set<FormDocument>().AsNoTracking()
            .Where(row => row.SourceMessageId == parent.SourceMessageId && row.SourceRow != null)
            .OrderBy(row => row.SourceRow)
            .ToListAsync(Ct);
        var childIds = children.Select(row => row.Id).ToArray();
        var records = await db.Set<FormRecord>().AsNoTracking()
            .Where(row => row.DefinitionId == definitionId && row.SourceDocumentId != null && childIds.Contains(row.SourceDocumentId.Value))
            .OrderBy(row => row.Number)
            .ToListAsync(Ct);
        var recordIds = records.Select(row => row.Id).ToArray();
        var values = await db.Set<FormRecordValue>().AsNoTracking()
            .Where(row => recordIds.Contains(row.RecordId))
            .ToListAsync(Ct);
        var amounts = records.Select(record => values.Single(item => item.RecordId == record.Id).NumberValue!.Value).ToArray();
        return new(childIds, [.. children.Select(row => row.SourceRow ?? 0)], [.. children.Select(row => row.State)],
            recordIds, [.. records.Select(row => row.Number)], amounts);
    }

    private static byte[] BuildWorkbookBytes(bool includeTableTotal, bool includeSideNote)
    {
        using var book = new XLWorkbook();
        var sheet = book.AddWorksheet("Cobros");
        sheet.Cell(1, 1).Value = "Concepto";
        sheet.Cell(1, 2).Value = "Importe";
        sheet.Cell(2, 1).Value = "Cobro A";
        sheet.Cell(2, 2).Value = 100m;
        sheet.Cell(3, 1).Value = "Cobro B";
        sheet.Cell(3, 2).Value = 200m;

        if (includeTableTotal)
        {
            var table = sheet.Range(1, 1, 3, 2).CreateTable("Pagos");
            table.ShowTotalsRow = true;
            table.Field("Concepto").TotalsRowLabel = "Total";
            table.Field("Importe").TotalsRowFunction = XLTotalsRowFunction.Sum;
        }
        else
        {
            sheet.Cell(4, 1).Value = "Total";
            sheet.Cell(4, 2).Value = 300m;
        }

        if (includeSideNote)
        {
            sheet.Cell(1, 3).Value = "Observaciones";
            sheet.Cell(4, 3).Value = "Revisado";
        }

        using var buffer = new MemoryStream();
        book.SaveAs(buffer);
        buffer.Position = 0;
        using (var package = SpreadsheetDocument.Open(buffer, true))
        {
            var worksheet = package.WorkbookPart!.WorksheetParts.Single().Worksheet;
            var cell = worksheet.Descendants<Cell>().Single(item => item.CellReference?.Value == "B4");
            cell.CellFormula = new CellFormula("SUM(B2:B3)");
            cell.DataType = CellValues.Number;
            cell.CellValue = new CellValue(300m.ToString(CultureInfo.InvariantCulture));
            worksheet.Save();
        }
        return buffer.ToArray();
    }

    private async Task<SeededBatch> SeedAsync(Guid tenantId, Guid ownerId)
    {
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var draft = FormDefinition.Create("Acta de visita", "ACT", FormAudience.Both, "Registrar",
            [new(null, FormQuestionType.ShortText, "Resumen", null, true, 80, null, null, null, null, null, [])], []).Value.ReadDraft();
        var fieldId = draft.Questions[0].FieldId;
        var reading = new FormReading("Acta de visita", false, [new(fieldId, "Resumen de la visita", [], null)], [fieldId], null);
        var definition = FormDefinition.CreateCopy("Acta de visita", "ACT", draft with { Reading = reading }).Value;
        Assert.True(definition.SetAutoLoad(true));
        var version = FormVersion.Seal(definition, 1, ownerId, now.AddDays(-2)).Value;
        var state = FormDefinitionState.Create(definition.Id);
        state.LockPrefix(now.AddDays(-2));
        var publication = FormPublication.Create(definition.Id, version.Id, ownerId, now.AddDays(-2));
        Assert.True(publication.BeginPreparing().IsSuccess);
        Assert.True(publication.PublishAndActivate(state, now.AddDays(-2)).IsSuccess);

        var source = CreateProposed(definition.Id, version.Id, fieldId, ownerId, "Nueva visita", now);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            db.AddRange(definition, version, state, publication, source.File, source.Document);
            for (var index = 0; index < 20; index++)
            {
                var confirmed = AddConfirmed(db, state, version.Id, fieldId, ownerId, now.AddHours(-24).AddMinutes(index));
                if (index == 0)
                    db.Add(FormDocumentCorrection.Seal(confirmed, definition.Id, fieldId, "Antes", "Después", ownerId, now.AddHours(-24)));
            }
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess);
        var job = new AutoLoadFormDocument(tenantId, source.Document.Id, Guid.NewGuid(), now);
        var origin = new StructuredDocumentOrigin(job.ChannelId, source.Document.ConversationId, source.Document.SourceMessageId, source.File.Id,
            null, StructuredRecipient.Member(ownerId));
        return new(job, origin, definition.Id, version.Id, fieldId, now);
    }

    private async Task AddAnotherConfirmationAsync(Guid tenantId, Guid ownerId, SeededBatch batch)
    {
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var state = await db.Set<FormDefinitionState>().SingleAsync(row => row.DefinitionId == batch.DefinitionId, ct);
            AddConfirmed(db, state, batch.VersionId, batch.FieldId, ownerId, batch.Now.AddHours(-1));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess);
    }

    private static Guid AddConfirmed(ApplicationDbContext db, FormDefinitionState state, Guid versionId, Guid fieldId, Guid ownerId, DateTime at)
    {
        var (file, document) = CreateProposed(state.DefinitionId, versionId, fieldId, ownerId, "Visita anterior", at);
        var record = FormRecord.CreateMember(state.DefinitionId, versionId, state.IssueNextNumber(),
            StructuredRecordCapture.DocumentSourceKey(document.Id), FormRecord.WhatsAppChannel, ownerId, [], at, at);
        record.SealDocumentSource(document.Id);
        Assert.True(document.MarkConfirmed(record.Id, ownerId, at).IsSuccess);
        db.AddRange(file, document, record);
        return document.Id;
    }

    private static (StoredFile File, FormDocument Document) CreateProposed(Guid definitionId, Guid versionId, Guid fieldId, Guid ownerId,
        string text, DateTime at)
    {
        var hash = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
        var file = StoredFile.Create(new StoredFileData(FormDocument.FileUse, Guid.NewGuid().ToString("N"),
            null, "visita.pdf", "application/pdf", 16, hash, null, null), at);
        var document = FormDocument.Receive(file.Id, Guid.NewGuid(), Guid.NewGuid(), FormDocumentInbox.Internal, ownerId, null, at);
        Assert.True(document.BeginRead("[]", at));
        Assert.True(document.FinishClassified(hash, "{}", [definitionId], null, at));
        var operation = Assert.IsType<Guid>(document.ChooseReadCandidate(definitionId, versionId, at));
        var field = new FormDocumentCheckedValue(fieldId, FormFixedValidationStatus.Valid, new(fieldId, text));
        Assert.True(document.FinishExtracted(operation, JsonSerializer.Serialize(new[] { field }, Json), at));
        return (file, document);
    }

    private static async Task<Result> ConsumeAsync(IServiceProvider root, AutoLoadFormDocument job)
    {
        using var scope = root.CreateScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(job.TenantId!.Value, TenantKind.Business);
        return await services.GetRequiredService<IFormAutoLoadService>().ConsumeAsync(job, Ct);
    }

    private async Task<(FormDocumentState State, FormRecord? Record)> ReadAsync(Guid tenantId, Guid id)
    {
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var document = await db.Set<FormDocument>().AsNoTracking().SingleAsync(row => row.Id == id, Ct);
        var record = await db.Set<FormRecord>().AsNoTracking().SingleOrDefaultAsync(row => row.SourceDocumentId == id, Ct);
        return (document.State, record);
    }

    private sealed record SeededBatch(AutoLoadFormDocument Job, StructuredDocumentOrigin Origin, Guid DefinitionId,
        Guid VersionId, Guid FieldId, DateTime Now);

    private sealed record SpreadsheetPersistenceOutcome(Guid[] ChildIds, int[] SourceRows, FormDocumentState[] States,
        Guid[] RecordIds, int[] RecordNumbers, decimal[] Amounts);

    private sealed class CapturedDocumentConversation : IStructuredDocumentConversation, IStructuredDocumentReply
    {
        internal List<StructuredDocumentMessage> Messages { get; } = [];

        public Task<IStructuredDocumentReply?> LockReplyAsync(StructuredDocumentOrigin origin, CancellationToken ct) =>
            Task.FromResult<IStructuredDocumentReply?>(this);

        public Task SendAsync(StructuredDocumentMessage message, CancellationToken ct)
        {
            Messages.Add(message);
            return Task.CompletedTask;
        }
    }

    private sealed class CapturedAutoLoadQueue : IMessageQueue
    {
        internal List<AutoLoadFormDocument> AutoLoadJobs { get; } = [];

        public Task SendAsync<TMessage>(TMessage message, CancellationToken cancellationToken) where TMessage : class, IQueuedMessage
        {
            if (message is AutoLoadFormDocument job) AutoLoadJobs.Add(job);
            return Task.CompletedTask;
        }

        public Task SendAsync<TMessage>(TMessage message, TimeSpan delay, CancellationToken cancellationToken) where TMessage : class, IQueuedMessage =>
            SendAsync(message, cancellationToken);
    }

    private sealed class SheetImporteReader : IStructuredDocumentReader
    {
        internal int MapCalls { get; private set; }

        public Task<Result<StructuredDocumentClassification>> ClassifyAsync(StructuredDocumentInput input, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<Result<StructuredDocumentExtraction>> ExtractAsync(StructuredDocumentInput input, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<Result<StructuredDocumentSheetMap>> MapSheetAsync(StructuredDocumentInput input, CancellationToken ct)
        {
            MapCalls++;
            var table = Assert.IsType<StructuredDocumentTable>(input.Content);
            var columnIndex = -1;
            for (var index = 0; index < table.Headers.Count; index++)
            {
                if (string.Equals(table.Headers[index], "Importe", StringComparison.OrdinalIgnoreCase))
                {
                    columnIndex = index;
                    break;
                }
            }
            Assert.True(columnIndex >= 0);
            var candidate = Assert.Single(input.Candidates);
            var question = Assert.Single(candidate.Questions);
            return Task.FromResult(Result.Success(new StructuredDocumentSheetMap(candidate.DefinitionId,
                [new StructuredDocumentColumn(question.FieldId, columnIndex)])));
        }
    }

    private sealed class ReplyChannel : IStructuredRecordActionChannel, IStructuredDocumentOriginGuard, IPlatformTenantFeatureAvailability, IStructuredInboxAccess
    {
        internal bool ReplyAvailable { get; set; } = true;
        internal bool AllowInbox { get; set; } = true;
        internal Guid? CaptureChannelId { get; set; }
        public Task<bool> CanAttendAsync(StructuredConversationInbox inbox, CancellationToken ct) => Task.FromResult(AllowInbox);
        internal List<StructuredActionMessage> Notices { get; } = [];
        internal List<StructuredDocumentOffer> Offers { get; } = [];
        public Task<bool> IsBusinessModuleEnabledAsync(Guid tenantId, string key, CancellationToken cancellationToken) => Task.FromResult(true);
        public Task<bool> IsCurrentAsync(StructuredDocumentOrigin origin, CancellationToken ct) => Task.FromResult(true);
        public Task<Guid?> FindCaptureChannelAsync(Guid conversationId, Guid? companyId, StructuredRecipient sender, CancellationToken ct) =>
            Task.FromResult(CaptureChannelId);
        public Task<StructuredActionReach> LockDocumentOriginAsync(StructuredDocumentOrigin origin, CancellationToken ct) =>
            Task.FromResult(new StructuredActionReach(true, new DateTime(2099, 1, 1, 0, 0, 0, DateTimeKind.Utc)));
        public Task<bool> LockDocumentOfferAsync(StructuredDocumentOrigin origin, CancellationToken ct) => Task.FromResult(ReplyAvailable);
        public Task<bool> HasDocumentOfferAsync(Guid conversationId, Guid documentId, CancellationToken ct) =>
            Task.FromResult(Offers.Any(offer => offer.Source.DocumentId == documentId));
        public Task<Result> OfferDocumentAsync(StructuredDocumentOffer offer, CancellationToken ct)
        {
            Offers.Add(offer);
            return Task.FromResult(Result.Success());
        }
        public Task<Result<StructuredActionReceipt>> SendAsync(StructuredActionMessage message, CancellationToken ct)
        {
            if (!ReplyAvailable) return Task.FromResult(Result.Failure<StructuredActionReceipt>(StructuredActionErrors.WindowClosed));
            Notices.Add(message);
            return Task.FromResult(Result.Success(new StructuredActionReceipt(message.Key)));
        }
        public Task<PagedResult<StructuredActionTemplate>> ListTemplatesAsync(PagedRequest page, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<StructuredActionTemplate>> ListTemplatesByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) => throw new NotSupportedException();
        public Task<StructuredActionReach> GetReachAsync(StructuredRecipient recipient, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<StructuredActionState>> ReadStatesAsync(IReadOnlyCollection<Guid> keys, CancellationToken ct) => throw new NotSupportedException();
    }
}
