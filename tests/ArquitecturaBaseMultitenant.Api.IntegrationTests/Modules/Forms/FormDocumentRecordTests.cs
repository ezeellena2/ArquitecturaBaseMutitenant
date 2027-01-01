using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

[Collection(ApiTestGroup.Name)]
public sealed partial class FormDocumentRecordTests(ApiFactory factory)
{
    private const string DocumentCollection = FormsTestData.Forms + "/documents";
    private const string DocumentRecord = DocumentCollection + "/{id}/record";
    private const string ReadingStats = FormsTestData.Forms + "/{id}/reading/stats";
    private const string ReadingExamples = FormsTestData.Forms + "/{id}/reading/examples";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private ApiFactory Factory => factory;

    [Fact]
    public async Task Reading_stats_count_clean_confirmations_and_only_authorized_people_see_examples()
    {
        var contract = new ContractExampleRecorder("forms-document-reading.json");
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.RemoveAll<IStructuredInboxAccess>().AddSingleton<IStructuredInboxAccess>(new InboxAccess())));
        var (browser, tenantId, reviewerId) = await FormsTestData.BusinessAsync(factory, host, "Precisión de documentos");
        using var client = browser;
        using var profile = await client.GetFromJsonAsync<JsonDocument>("/api/me", Ct);
        using var named = await client.PutAsJsonAsync("/api/me", new
        {
            firstName = "Lucía",
            lastName = "Revisora",
            culture = "es-AR",
            timeZoneId = "America/Argentina/Buenos_Aires",
            version = profile!.RootElement.GetProperty("version").GetUInt32(),
        }, Ct);
        Assert.Equal(HttpStatusCode.OK, named.StatusCode);
        var form = await SeedFormAsync(tenantId, reviewerId);
        var corrected = await SeedDocumentAsync(tenantId, reviewerId, form, '1', "Leído", "Corregido");
        using var correction = await FormsTestData.PostIdempotentAsync(client, Route(corrected), new { corrected.Version });
        await ReadRecordedAsync(correction);
        await contract.RecordAsync("Confirmación humana de un documento corregido", "POST", DocumentRecord, correction, Ct);
        foreach (var digit in new[] { '2', '3' })
        {
            var clean = await SeedDocumentAsync(tenantId, reviewerId, form, digit, $"Leído {digit}", null);
            using var confirmation = await FormsTestData.PostIdempotentAsync(client, Route(clean), new { clean.Version });
            await ReadRecordedAsync(confirmation);
        }

        var prefix = $"{FormsTestData.Forms}/{form.DefinitionId:D}/reading";
        using var reader = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.Read);
        using var statsResponse = await reader.GetAsync($"{prefix}/stats", Ct);
        Assert.Equal(HttpStatusCode.OK, statsResponse.StatusCode);
        await contract.RecordAsync("Precisión por pregunta con lecturas y correcciones", "GET", ReadingStats, statsResponse, Ct);
        var stats = Assert.IsType<FormReadingStatsResponse>(await statsResponse.Content.ReadFromJsonAsync<FormReadingStatsResponse>(Ct));
        Assert.Equal(2, stats.ConfirmedRun);
        var precision = Assert.Single(stats.Precision, row => row.FieldId == form.FieldId);
        Assert.Equal((3, 2, 1), (precision.Read, precision.Confirmed, precision.Corrected));
        using var restricted = await reader.GetAsync($"{prefix}/examples", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, restricted.StatusCode);
        await contract.RecordAsync("Sin permiso para ver las correcciones", "GET", ReadingExamples, restricted, Ct);

        using var examples = await client.GetAsync($"{prefix}/examples?page=1&pageSize=10", Ct);
        Assert.Equal(HttpStatusCode.OK, examples.StatusCode);
        await contract.RecordAsync("Corrección con valor leído, confirmado y persona revisora", "GET", ReadingExamples, examples, Ct);
        Assert.True(examples.Headers.CacheControl?.NoStore);
        var page = Assert.IsType<PagedResult<FormReadingExampleResponse>>(
            await examples.Content.ReadFromJsonAsync<PagedResult<FormReadingExampleResponse>>(Ct));
        var row = Assert.Single(page.Items);
        Assert.Equal((corrected.Id, form.FieldId), (row.DocumentId, row.FieldId));
        Assert.Equal("Leído", Assert.IsType<FormRecordTextValueResponse>(row.Proposed).Text);
        Assert.Equal("Corregido", Assert.IsType<FormRecordTextValueResponse>(row.Confirmed).Text);
        Assert.Equal("Lucía Revisora", row.CorrectedBy);

        using var invalidPage = await client.GetAsync($"{prefix}/examples?pageSize=11", Ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalidPage.StatusCode);
        await contract.RecordAsync("Página de correcciones por encima del máximo", "GET", ReadingExamples, invalidPage, Ct);
        var other = await FormsTestData.BusinessAsync(factory, "Otra organización de documentos");
        using var stranger = other.Client;
        using var foreignStats = await stranger.GetAsync($"{prefix}/stats", Ct);
        using var foreignExamples = await stranger.GetAsync($"{prefix}/examples", Ct);
        Assert.Equal(HttpStatusCode.NotFound, foreignStats.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, foreignExamples.StatusCode);
        await contract.RecordAsync("Precisión de una organización ajena", "GET", ReadingStats, foreignStats, Ct);
        await contract.RecordAsync("Correcciones de una organización ajena", "GET", ReadingExamples, foreignExamples, Ct);
        contract.Publish();
    }

    [Fact]
    public async Task Documents_browse_returns_the_reviewable_proposal_and_its_filters()
    {
        var contract = new ContractExampleRecorder("forms-document-browse.json");
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.RemoveAll<IStructuredInboxAccess>().AddSingleton<IStructuredInboxAccess>(new InboxAccess())));
        var (browser, tenantId, reviewerId) = await FormsTestData.BusinessAsync(factory, host, "Bandeja de documentos");
        using var client = browser;
        var form = await SeedFormAsync(tenantId, reviewerId);
        var document = await SeedDocumentAsync(tenantId, reviewerId, form, '1', "Leído", "Corregido");
        foreach (var (route, label) in new (string, string)[]
        {
            ("/search", "Documentos recibidos en revisión"),
            ("/facets", "Conteos de la bandeja"),
            ("/options/senders", "Remitentes visibles de la bandeja"),
        })
        {
            var path = DocumentCollection + route;
            using var response = await client.PostAsJsonAsync(path, new { page = 1, pageSize = 10 }, Ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            await contract.RecordAsync(label, "POST", path, response, Ct);
        }

        using var detail = await client.GetAsync($"{DocumentCollection}/{document.Id:D}", Ct);
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        await contract.RecordAsync("Documento propuesto con datos para revisar", "GET", DocumentCollection + "/{id}", detail, Ct);
        contract.Publish();
    }

    [Fact]
    public async Task Review_is_recorded_with_original_provenance_and_replay_rechecks_inbox_access()
    {
        var access = new InboxAccess();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.RemoveAll<IStructuredInboxAccess>().AddSingleton<IStructuredInboxAccess>(access)));
        var (browser, tenantId, reviewerId) = await FormsTestData.BusinessAsync(factory, host, "Pase de documentos");
        using var client = browser;
        using var sender = FormsTestData.Client(factory);
        var senderId = (await AccountJourney.RegisterAsync(factory, sender, Ct)).UserId;
        var membership = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, senderId, Ct);
        await FormsTestData.GrantAsync(factory, tenantId, membership, Permissions.Forms.RecordsCreate);

        var form = await SeedFormAsync(tenantId, reviewerId);
        var document = await SeedDocumentAsync(tenantId, senderId, form, 'A', "Leído", "Revisado", email: "persona@example.org");
        var path = Route(document);
        var key = Guid.NewGuid();
        using var response = await FormsTestData.PostIdempotentAsync(client, path, new { document.Version }, key);
        var recorded = await ReadRecordedAsync(response);
        await AssertRecordAsync(tenantId, reviewerId, senderId, form, document, recorded.RecordId, "Revisado");
        using (var scope = factory.Services.CreateScope())
        {
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            var email = await services.GetRequiredService<ApplicationDbContext>().Set<FormRecordValue>().AsNoTracking()
                .SingleAsync(row => row.RecordId == recorded.RecordId && row.FieldId == form.EmailFieldId, Ct);
            Assert.Equal("persona@example.org", email.TextValue);
        }

        using var detail = await client.GetFromJsonAsync<JsonDocument>($"{FormsTestData.Forms}/{form.DefinitionId:D}/records/{recorded.RecordId:D}", Ct);
        var source = detail!.RootElement.GetProperty("sourceDocument");
        Assert.Equal(document.Id, source.GetProperty("id").GetGuid());
        Assert.False(source.TryGetProperty("autoLoadedAtUtc", out _));

        using var replay = await FormsTestData.PostIdempotentAsync(client, path, new { document.Version }, key);
        Assert.Equal(recorded, await ReadRecordedAsync(replay));
        access.Allowed = false;
        using var forbidden = await FormsTestData.PostIdempotentAsync(client, path, new { document.Version }, key);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task Multipart_pass_revalidates_duplicates_and_retains_the_original_after_confirmation()
    {
        var contract = new ContractExampleRecorder("forms-document-duplicates.json");
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.RemoveAll<IStructuredInboxAccess>().AddSingleton<IStructuredInboxAccess>(new InboxAccess())));
        var (browser, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, host, "Pase con repetición");
        using var client = browser;
        var form = await SeedFormAsync(tenantId, ownerId);
        var prior = await SeedDocumentAsync(tenantId, ownerId, form, 'B', "Mismo valor", null);
        using var first = await FormsTestData.PostIdempotentAsync(client, Route(prior), new { prior.Version });
        var firstRecorded = await ReadRecordedAsync(first);

        var another = await SeedDocumentAsync(tenantId, ownerId, form, 'C', "Leído", null);
        using var duplicate = await PostMultipartAsync(client, another, form.FieldId, confirmRepeated: false);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        var conflict = await duplicate.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("Forms.Document.Duplicate", conflict.GetProperty("code").GetString());
        Assert.Equal(firstRecorded.RecordId, conflict.GetProperty("record").GetProperty("id").GetGuid());
        await contract.RecordAsync("Documento repetido con referencia a la respuesta anterior", "POST", DocumentRecord, duplicate, Ct);

        using var confirmed = await PostMultipartAsync(client, another, form.FieldId, confirmRepeated: true);
        var saved = await ReadRecordedAsync(confirmed);
        Assert.NotEqual(firstRecorded.RecordId, saved.RecordId);
        await AssertRecordAsync(tenantId, ownerId, ownerId, form, another, saved.RecordId, "Mismo valor");
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        Assert.Equal(prior.Id, (await services.GetRequiredService<ApplicationDbContext>().Set<FormDocument>()
            .AsNoTracking().SingleAsync(row => row.Id == another.Id, Ct)).DuplicateOfId);
        await contract.RecordAsync("Confirmar un documento repetido", "POST", DocumentRecord, confirmed, Ct);
        contract.Publish();
    }

    [Fact]
    public async Task Flow_retains_the_original_without_an_upload_and_rejects_a_repeated_signature()
    {
        var (browser, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Flujo de documentos repetidos");
        using var client = browser;
        var form = await SeedFormAsync(tenantId, ownerId);
        var prior = await SeedDocumentAsync(tenantId, ownerId, form, 'D', "Ya registrado", null);
        var pending = await SeedDocumentAsync(tenantId, ownerId, form, 'E', "Ya registrado", null);

        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);

        StructuredRecordCapture Capture(FormDocument document) => new(StructuredRecordCapture.DocumentSourceKey(document.Id), form.DefinitionId,
            form.VersionId, StructuredRecipient.Member(ownerId), document.ReceivedAtUtc, [new(form.FieldId, "Ya registrado")])
        {
            SourceDocumentId = document.Id,
            SourceConversationId = document.ConversationId,
            SourceAttachmentFieldId = form.AttachmentId,
        };
        var records = services.GetRequiredService<IFormRecordService>();
        var first = await records.CaptureAsync(Capture(prior), Ct);
        Assert.True(first.IsSuccess, first.Error.Code);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var retained = await db.Set<FormRecordFile>().AsNoTracking().SingleAsync(row => row.RecordId == first.Value.RecordId, Ct);
        Assert.Equal(prior.FileId, retained.FileId);
        Assert.Equal(form.AttachmentId, retained.FieldId);

        var duplicate = await records.CaptureAsync(Capture(pending), Ct);
        Assert.True(duplicate.IsFailure);
        Assert.Equal(FormRecordErrors.ReplayConflict.Code, duplicate.Error.Code);
        Assert.False(await db.Set<FormRecord>().AnyAsync(row => row.SourceDocumentId == pending.Id, Ct));
    }

    private async Task<(Guid DefinitionId, Guid VersionId, Guid FieldId, Guid AttachmentId, Guid EmailFieldId)> SeedFormAsync(Guid tenantId, Guid publisher,
        bool includeLocation = false, string prefix = "ACT")
    {
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        List<FormDraftQuestionInput> questions =
        [
            new(null, FormQuestionType.ShortText, "Resumen", null, true, 80, null, null, null, null, null, []),
            new(null, FormQuestionType.Document, "Original", null, true, null, null, null, null, null, null, Options: [], MinFiles: 1, MaxFiles: 1),
            new(null, FormQuestionType.Email, "Correo", null, false, null, null, null, null, null, null, Options: []),
        ];
        if (includeLocation)
            questions.Add(new(null, FormQuestionType.Location, "Ubicación", null, false, null, null, null, null, null, null, Options: []));
        var draft = FormDefinition.Create("Acta de visita", "ACT", FormAudience.Both, "Registrar", questions, []).Value.ReadDraft();
        var fieldId = draft.Questions[0].FieldId;
        var fileId = draft.Questions[1].FieldId;
        var emailId = draft.Questions[2].FieldId;
        var reading = new FormReading("Acta de visita", false, [new(fieldId, "Resumen de la visita", [], null),
            new(emailId, "Correo de contacto", [], null)], [fieldId], fileId);
        var definition = FormDefinition.CreateCopy(prefix == "ACT" ? "Acta de visita" : $"Acta {prefix}", prefix, draft with { Reading = reading }).Value;
        var version = FormVersion.Seal(definition, 1, publisher, nowUtc).Value;
        var state = FormDefinitionState.Create(definition.Id);
        state.LockPrefix(nowUtc);
        var publication = FormPublication.Create(definition.Id, version.Id, publisher, nowUtc);
        Assert.True(publication.BeginPreparing().IsSuccess);
        Assert.True(publication.PublishAndActivate(state, nowUtc).IsSuccess);

        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ApplicationDbContext>().AddRange(definition, version, state, publication);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.Error.Code);
        return (definition.Id, version.Id, fieldId, fileId, emailId);
    }

    private async Task<FormDocument> SeedDocumentAsync(Guid tenantId, Guid sender,
        (Guid DefinitionId, Guid VersionId, Guid FieldId, Guid AttachmentId, Guid EmailFieldId) form, char hashDigit,
        string proposed, string? reviewed, string? email = null, bool reusableReading = false, DateTime? receivedUtc = null,
        Guid? companyId = null)
    {
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var nowUtc = receivedUtc ?? services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var sha = new string(hashDigit, 64);
        var file = StoredFile.Create(new StoredFileData(FormDocument.FileUse, Guid.NewGuid().ToString("N"),
            null, "visita.pdf", "application/pdf", 16, sha, null, null), nowUtc);
        var document = FormDocument.Receive(file.Id, Guid.NewGuid(), Guid.NewGuid(), FormDocumentInbox.Internal, sender, null, nowUtc,
            companyId: companyId);
        Assert.True(document.BeginRead("[]", nowUtc));
        var classification = reusableReading
            ? JsonSerializer.Serialize(new StructuredDocumentClassification([form.DefinitionId], proposed, null), Json)
            : "{}";
        Assert.True(document.FinishClassified(sha, classification, [form.DefinitionId], null, nowUtc));
        var read = document.ChooseReadCandidate(form.DefinitionId, form.VersionId, nowUtc);
        Assert.NotNull(read);
        Assert.True(document.FinishExtracted(read.Value, ReadingJson(form.FieldId, proposed, form.EmailFieldId, email), nowUtc));
        if (reviewed is not null)
            Assert.True(document.UpdateReviewedValues(ReadingJson(form.FieldId, reviewed, form.EmailFieldId, email), nowUtc).IsSuccess);
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ApplicationDbContext>().AddRange(file, document, StoredFileLink.Create(file.Id, FormDocument.FileUse, document.Id));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.Error.Code);
        return document;
    }

    private async Task AssertRecordAsync(Guid tenantId, Guid reviewerId, Guid senderId,
        (Guid DefinitionId, Guid VersionId, Guid FieldId, Guid AttachmentId, Guid EmailFieldId) form,
        FormDocument document, Guid recordId, string value)
    {
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var record = await db.Set<FormRecord>().AsNoTracking().SingleAsync(row => row.Id == recordId, Ct);
        Assert.Equal(senderId, record.RespondentUserId);
        Assert.Equal(document.Id, record.SourceDocumentId);
        Assert.Equal(StructuredRecordCapture.DocumentSourceKey(document.Id), record.SourceKey);
        Assert.Equal(value, (await db.Set<FormRecordValue>().AsNoTracking()
            .SingleAsync(row => row.RecordId == recordId && row.FieldId == form.FieldId, Ct)).TextValue);
        var linked = await db.Set<FormRecordFile>().AsNoTracking().SingleAsync(row => row.RecordId == recordId, Ct);
        Assert.Equal(document.FileId, linked.FileId);
        Assert.Equal(form.AttachmentId, linked.FieldId);
        var source = await db.Set<FormDocument>().AsNoTracking().SingleAsync(row => row.Id == document.Id, Ct);
        Assert.Equal(reviewerId, source.ReviewedByUserId);
        Assert.Equal(recordId, source.RecordId);
        var correction = await db.Set<FormDocumentCorrection>().AsNoTracking().SingleAsync(row => row.DocumentId == document.Id, Ct);
        Assert.Equal(reviewerId, correction.CorrectedByUserId);
        Assert.Equal(form.FieldId, correction.FieldId);
        Assert.Contains(value, correction.Confirmed, StringComparison.Ordinal);
        Assert.DoesNotContain(value, correction.Proposed, StringComparison.Ordinal);
    }

    private static async Task<HttpResponseMessage> PostMultipartAsync(HttpClient client, FormDocument document, Guid fieldId, bool confirmRepeated)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Route(document));
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        request.Content = new MultipartFormDataContent
        {
            { new StringContent(document.Version.ToString(CultureInfo.InvariantCulture)), "version" },
            { new StringContent(confirmRepeated ? "true" : "false"), "confirmRepeated" },
            { new StringContent(JsonSerializer.Serialize(new[] { new { fieldId, value = "Mismo valor" } }, Json)), "answers" },
        };
        return await client.SendAsync(request, Ct);
    }

    private static string ReadingJson(Guid fieldId, string value, Guid emailId, string? email)
    {
        var values = new List<FormDocumentCheckedValue> { new(fieldId, FormFixedValidationStatus.Valid, new(fieldId, value)) };
        if (email is not null) values.Add(new(emailId, FormFixedValidationStatus.Valid, new(emailId, email)));
        return JsonSerializer.Serialize(values, Json);
    }

    private static string Route(FormDocument document) => $"{FormsTestData.Forms}/documents/{document.Id:D}/record";

    private static async Task<FormDocumentRecordedResponse> ReadRecordedAsync(HttpResponseMessage response)
    {
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return Assert.IsType<FormDocumentRecordedResponse>(await response.Content.ReadFromJsonAsync<FormDocumentRecordedResponse>(Ct));
    }

    private sealed class InboxAccess : IStructuredInboxAccess
    {
        internal bool Allowed { get; set; } = true;
        public Task<bool> CanAttendAsync(StructuredConversationInbox inbox, CancellationToken ct) => Task.FromResult(Allowed);
    }
}
