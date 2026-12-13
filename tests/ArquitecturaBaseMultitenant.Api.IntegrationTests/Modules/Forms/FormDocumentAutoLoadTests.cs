using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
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

    private async Task<SeededBatch> SeedAsync(Guid tenantId, Guid ownerId)
    {
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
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
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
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
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var document = await db.Set<FormDocument>().AsNoTracking().SingleAsync(row => row.Id == id, Ct);
        var record = await db.Set<FormRecord>().AsNoTracking().SingleOrDefaultAsync(row => row.SourceDocumentId == id, Ct);
        return (document.State, record);
    }

    private sealed record SeededBatch(AutoLoadFormDocument Job, StructuredDocumentOrigin Origin, Guid DefinitionId,
        Guid VersionId, Guid FieldId, DateTime Now);

    private sealed class ReplyChannel : IStructuredRecordActionChannel, IStructuredDocumentOriginGuard, IPlatformTenantFeatureAvailability, IStructuredInboxAccess
    {
        internal bool ReplyAvailable { get; set; } = true;
        internal bool AllowInbox { get; set; } = true;
        public Task<bool> CanAttendAsync(StructuredConversationInbox inbox, CancellationToken ct) => Task.FromResult(AllowInbox);
        internal List<StructuredActionMessage> Notices { get; } = [];
        public Task<bool> IsBusinessModuleEnabledAsync(Guid tenantId, string key, CancellationToken cancellationToken) => Task.FromResult(true);
        public Task<bool> IsCurrentAsync(StructuredDocumentOrigin origin, CancellationToken ct) => Task.FromResult(true);
        public Task<StructuredActionReach> LockDocumentOriginAsync(StructuredDocumentOrigin origin, CancellationToken ct) =>
            Task.FromResult(new StructuredActionReach(true, new DateTime(2099, 1, 1, 0, 0, 0, DateTimeKind.Utc)));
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
