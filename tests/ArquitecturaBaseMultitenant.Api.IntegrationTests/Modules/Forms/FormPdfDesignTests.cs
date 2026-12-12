using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PdfSharp.Pdf.IO;
using SkiaSharp;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

[Collection(ApiTestGroup.Name)]
public sealed class FormPdfDesignTests(ApiFactory factory)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter<FormPdfStyle>(allowIntegerValues: false) },
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Preview_uses_the_design_without_saving_and_the_editor_keeps_immutable_revisions()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Diseño del PDF");
        using var owner = client;
        var (id, question, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "La visita",
            "PDF", 0, new DateTime(2026, 11, 17, 15, 30, 0, DateTimeKind.Utc));
        using var editor = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.RulesManage);
        var path = $"{FormsTestData.Forms}/{id}/pdf-design";
        var first = await editor.GetFromJsonAsync<FormPdfDesignResponse>(path, Json, Ct);
        Assert.NotNull(first);
        Assert.Equal(0, first.Revision);
        Assert.Equal(question, Assert.Single(Assert.Single(first.Design.Sections).FieldIds));
        Assert.Null(first.Organization.LogoDataUri);
        var design = first.Design with
        {
            Name = "Informe de visita",
            Sections = [new FormPdfSection("Información", [question])],
        };
        using var preview = await editor.PostAsJsonAsync(path + "/preview", new { design }, Json, Ct);
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        Assert.Equal("application/pdf", preview.Content.Headers.ContentType?.MediaType);
        Assert.True(preview.Headers.CacheControl?.NoStore);
        await using var bytes = new MemoryStream(await preview.Content.ReadAsByteArrayAsync(Ct));
        using var pdf = PdfReader.Open(bytes, PdfDocumentOpenMode.Import);
        Assert.Equal(1, pdf.PageCount);
        Assert.Equal("Informe de visita", pdf.Info.Title);
        Assert.Equal(0, (await editor.GetFromJsonAsync<FormPdfDesignResponse>(path, Json, Ct))?.Revision);

        using var saved = await editor.PutAsJsonAsync(path, new { design, revision = 0 }, Json, Ct);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var current = await editor.GetFromJsonAsync<FormPdfDesignResponse>(path, Json, Ct);
        Assert.NotNull(current);
        Assert.Equal(1, current.Revision);
        Assert.Equal(design.Name, current.Design.Name);
        using var stale = await editor.PutAsJsonAsync(path, new { design, revision = 0 }, Json, Ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var invalid = await editor.PostAsJsonAsync(path + "/preview", new
        {
            design = design with { Sections = [new FormPdfSection(null, [Guid.NewGuid()])] },
        }, Json, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var reader = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.Read);
        using var forbidden = await reader.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task Pdf_execution_writes_each_language_once_and_downloads_keep_their_original_bytes_and_access()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Comprobantes PDF");
        using var owner = client;
        var submittedAtUtc = new DateTime(2026, 11, 17, 15, 30, 0, DateTimeKind.Utc);
        var (formId, _, records) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Visita fija", "PDF", 1,
            submittedAtUtc, "Ésta es la respuesta");
        var recordId = Assert.Single(records);
        var execution = await PlanAsync(tenantId, ownerId, formId, recordId, submittedAtUtc);
        var signal = new ExecuteFormAction(tenantId, execution.Id);
        var confirmations = await Task.WhenAll(ExecuteAsync(), ExecuteAsync());
        Assert.All(confirmations, result => Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null));

        var copies = await InTenantAsync(tenantId, async services =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var saved = await db.Set<FormActionExecution>().AsNoTracking().SingleAsync(row => row.Id == execution.Id, Ct);
            Assert.Equal(FormActionExecutionState.Done, saved.State);
            return await db.Set<FormRecordDocument>().AsNoTracking().Where(row => row.ExecutionId == execution.Id).ToArrayAsync(Ct);
        });
        Assert.Equal(2, copies.Length);
        Assert.Equal(2, copies.Select(row => row.FileId).Distinct().Count());
        var spanish = Assert.Single(copies, row => row.Culture == "es-AR");
        Assert.Single(copies, row => row.Culture == "en-US");

        var recordPath = $"{FormsTestData.Forms}/{formId:D}/records/{recordId:D}/pdf";
        var ownPath = $"{FormsTestData.Forms}/{formId:D}/own-records/{recordId:D}/pdf";
        using var original = await owner.GetAsync(recordPath + $"?documentId={spanish.Id:D}", Ct);
        Assert.True(original.IsSuccessStatusCode, original.IsSuccessStatusCode ? null : await original.Content.ReadAsStringAsync(Ct));
        Assert.True(original.Headers.CacheControl?.NoStore);
        var bytes = await original.Content.ReadAsByteArrayAsync(Ct);
        using (var pdf = PdfReader.Open(new MemoryStream(bytes), PdfDocumentOpenMode.Import)) Assert.Equal("Visita fija", pdf.Info.Title);

        var designPath = $"{FormsTestData.Forms}/{formId:D}/pdf-design";
        var editor = await owner.GetFromJsonAsync<FormPdfDesignResponse>(designPath, Json, Ct);
        Assert.NotNull(editor);
        Assert.Equal(0, editor.Revision);
        using var changed = await owner.PutAsJsonAsync(designPath,
            new { design = editor.Design with { Name = "Diseño posterior" }, revision = 0 }, Json, Ct);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.True((await ExecuteAsync()).IsSuccess);
        Assert.Equal(bytes, await owner.GetByteArrayAsync(ownPath, Ct));

        using var otherMember = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.RecordsCreate);
        using var ownOther = await otherMember.GetAsync(ownPath, Ct);
        Assert.Equal(HttpStatusCode.NotFound, ownOther.StatusCode);
        using var readOther = await otherMember.GetAsync(recordPath, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, readOther.StatusCode);
        using var reportReader = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.RecordsRead);
        Assert.Equal(bytes, await reportReader.GetByteArrayAsync(recordPath, Ct));
        var (foreign, _, _) = await FormsTestData.BusinessAsync(factory, "Sin acceso al comprobante");
        using (foreign)
        using (var denied = await foreign.GetAsync(recordPath, Ct)) Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);

        Task<Result> ExecuteAsync() => InTenantAsync(tenantId,
            services => services.GetRequiredService<IFormActionService>().ConsumeAsync(signal, Ct));
    }

    [Fact]
    public async Task A_culture_without_its_sealed_copy_downloads_the_copy_of_its_fallback_chain()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Comprobante sin su idioma");
        using var owner = client;
        var submittedAtUtc = new DateTime(2026, 12, 12, 15, 30, 0, DateTimeKind.Utc);
        var (formId, _, records) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Visita sin copia", "PDF", 1,
            submittedAtUtc, "Respuesta");
        var recordId = Assert.Single(records);
        var execution = await PlanAsync(tenantId, ownerId, formId, recordId, submittedAtUtc);
        var signal = new ExecuteFormAction(tenantId, execution.Id);
        Assert.True((await ExecuteAsync()).IsSuccess);

        // Como una cultura habilitada después de sellar el PDF: la cuenta pide en-US y esa copia no existe.
        var spanish = await InTenantAsync(tenantId, async services =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            await db.Set<FormRecordDocument>().Where(row => row.ExecutionId == execution.Id && row.Culture == "en-US").ExecuteDeleteAsync(Ct);
            await db.Users.Where(user => user.Id == ownerId).ExecuteUpdateAsync(user => user.SetProperty(row => row.Culture, "en-US"), Ct);
            return await db.Set<FormRecordDocument>().AsNoTracking().SingleAsync(row => row.ExecutionId == execution.Id, Ct);
        });
        Assert.Equal("es-AR", spanish.Culture);

        using var download = await owner.GetAsync($"{FormsTestData.Forms}/{formId:D}/records/{recordId:D}/pdf", Ct);
        Assert.True(download.IsSuccessStatusCode, download.IsSuccessStatusCode ? null : await download.Content.ReadAsStringAsync(Ct));
        Assert.True((await ExecuteAsync()).IsSuccess);
        var saved = await InTenantAsync(tenantId, services => services.GetRequiredService<ApplicationDbContext>()
            .Set<FormActionExecution>().AsNoTracking().SingleAsync(row => row.Id == execution.Id, Ct));
        Assert.Equal(FormActionExecutionState.Done, saved.State);

        Task<Result> ExecuteAsync() => InTenantAsync(tenantId,
            services => services.GetRequiredService<IFormActionService>().ConsumeAsync(signal, Ct));
    }

    [Fact]
    public async Task Pdf_content_keeps_catalog_data_and_rows_but_omits_hidden_fields_and_a_fenced_location()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var builder = services.GetRequiredService<FormPdfContentBuilder>();
        var catalogId = Guid.NewGuid();
        var hidden = Question(FormQuestionType.ShortText, "Campo oculto");
        var location = Question(FormQuestionType.Location, "Ubicación");
        var block = Question(FormQuestionType.Rows, "Ítems");
        var item = Question(FormQuestionType.Choice, "Material", block.FieldId, catalogId);
        var material = Question(FormQuestionType.Choice, "Insumo", catalog: catalogId);
        var photo = Question(FormQuestionType.Photo, "Imagen");
        FormDraftQuestion[] questions = [hidden, location, material, block, item, photo];
        var choice = new FormRecordChoiceResponse(Guid.NewGuid(), "Arena", null, null, "1.5", null,
        [
            new("quota", "Cupo", FormCatalogFieldType.DecimalNumber, JsonSerializer.SerializeToElement("3.5")),
            new("filter", "Filtro interno", FormCatalogFieldType.Text, JsonSerializer.SerializeToElement("no mostrar"),
                Role: FormCatalogFieldRole.Filter),
        ]);
        var choices = new FormRecordChoicesValueResponse([choice]);
        var design = FormPdfDesignPolicy.Default("Visita", questions) with { IncludePhotos = true };
        using var bitmap = new SKBitmap(32, 20);
        bitmap.Erase(SKColors.SeaGreen);
        using var image = SKImage.FromBitmap(bitmap);
        using var webp = image.Encode(SKEncodedImageFormat.Webp, 80);
        var bytes = webp.ToArray();
        var record = new FormPdfRecord(design, new FormPdfOrganization("Empresa", bytes, FileMediaTypes.Webp, null), "VIS-000007",
            new DateTime(2026, 11, 17, 17, 30, 0, DateTimeKind.Utc), "Europe/Madrid", questions,
            new Dictionary<Guid, FormRecordValueResponse?>
            {
                [hidden.FieldId] = new FormRecordHiddenValueResponse(),
                [location.FieldId] = new FormRecordLocationValueResponse(-34.6m, -58.38m, 11m),
                [material.FieldId] = choices,
                [block.FieldId] = new FormRecordRowsValueResponse(1,
                    [new(0, new Dictionary<Guid, FormRecordValueResponse?> { [item.FieldId] = choices })]),
                [photo.FieldId] = new FormRecordFilesValueResponse([]),
            },
            new Dictionary<Guid, FormRecordCatalogSummaryRow>
            {
                [catalogId] = new(catalogId, "Materiales", FormCatalogSource.Manual, FormCatalogValueType.DecimalNumber, []),
            }, "Ana");
        var photos = new Dictionary<Guid, IReadOnlyList<byte[]>> { [photo.FieldId] = [bytes] };

        var content = await builder.BuildAsync(record, "es-AR", photos, includeLocation: true, Ct);
        Assert.Equal("VIS-000007 · 17/11/2026, 18:30 (Madrid)", content.Subtitle);
        var fields = Assert.Single(content.Sections).Fields;
        Assert.DoesNotContain(fields, field => field.Label == hidden.Label || field.Label.Contains("Filtro", StringComparison.Ordinal));
        Assert.Equal("3,5", Assert.Single(Assert.Single(fields, field => field.Label == "Insumo · Cupo").Values));
        var table = Assert.IsType<FormPdfTable>(Assert.Single(fields, field => field.Label == block.Label).Table);
        Assert.Equal(["Ítem", "Material", "Material · Cupo"], table.Headings);
        Assert.Equal(["1", "Arena · 1,5", "3,5"], Assert.Single(table.Rows));
        var map = Assert.IsType<FormPdfLink>(Assert.Single(fields, field => field.Label == location.Label).Link);
        Assert.Equal("www.google.com", map.Address.Host);
        Assert.Equal("Ver en el mapa", map.Label);
        Assert.Single(Assert.Single(fields, field => field.Label == photo.Label).Images!);

        var filtered = await builder.BuildAsync(record, "en-US", photos, includeLocation: false, Ct);
        Assert.DoesNotContain(Assert.Single(filtered.Sections).Fields, field => field.Label == location.Label);
        await using var rendered = services.GetRequiredService<IFormPdfRenderer>().Render(content, Ct);
        using var pdf = PdfReader.Open(rendered, PdfDocumentOpenMode.Import);
        Assert.True(pdf.PageCount >= 1);
        var resources = pdf.Pages[0].Elements.GetDictionary("/Resources");
        Assert.NotNull(resources?.Elements.GetDictionary("/XObject"));

        static FormDraftQuestion Question(FormQuestionType type, string label, Guid? rows = null, Guid? catalog = null) =>
            new(Guid.NewGuid(), type, label, null, false, null, null, null, null, catalog, null, [], RowsOf: rows);
    }

    private async Task<FormActionExecution> PlanAsync(Guid tenantId, Guid ownerId, Guid formId, Guid recordId, DateTime utc)
    {
        var revision = FormRuleSet.Seal(formId, 1, [new(FormRuleEvent.Received, [], [new(FormRuleActionKind.BuildPdf)])], ownerId, utc);
        var rule = Assert.Single(revision.ReadRules());
        var run = FormActionExecution.Create(formId, recordId, revision.Id, rule, Assert.Single(rule.Actions), 0, utc, null);
        var saved = await InTenantAsync(tenantId, services => services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var record = await db.Set<FormRecord>().SingleAsync(row => row.Id == recordId, ct);
            record.SealRules(revision.Id);
            db.AddRange(revision, run);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct));
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        return run;
    }

    private async Task<T> InTenantAsync<T>(Guid tenantId, Func<IServiceProvider, Task<T>> run)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await run(scope.ServiceProvider);
    }
}
