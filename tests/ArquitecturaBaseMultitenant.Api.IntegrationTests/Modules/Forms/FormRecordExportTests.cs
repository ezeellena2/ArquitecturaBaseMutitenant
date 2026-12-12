using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// E15 · B8 («El Excel»): el .xlsx de las respuestas por HTTP. Los bytes se abren con ClosedXML, con las celdas tipadas, un texto
/// con <c>=</c> que no es fórmula, 16 cifras como texto y «; »; todas las columnas o solo las visibles, en es y en; el borde de
/// 10.000; la barrera de la persona en el carril de las respuestas (una vista previa de catálogo no la frena), la organización sin
/// lugar con <c>Retry-After</c> y el presupuesto; y 250 filas en orden, con una lectura de valores por lote y sin <c>OFFSET</c>.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormRecordExportTests(ApiFactory factory)
{
    private static readonly DateTime StartUtc = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly TimeZoneInfo BuenosAires = TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_file_opens_with_typed_cells_the_fixed_columns_and_only_the_visible_ones_in_english()
    {
        var world = await SeedAsync(factory, "Excel", filler: 0);

        using var response = await world.Client.PostAsJsonAsync(world.Export, new { }, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", response.Content.Headers.ContentType?.MediaType);
        var fileName = response.Content.Headers.ContentDisposition?.FileNameStar ?? response.Content.Headers.ContentDisposition?.FileName;
        Assert.Matches(@"^Visita-\d{4}-\d{2}-\d{2}\.xlsx$", fileName);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));

        using (var workbook = new XLWorkbook(await response.Content.ReadAsStreamAsync(Ct)))
        {
            var sheet = Assert.Single(workbook.Worksheets);
            Assert.Equal("Respuestas", sheet.Name);
            Assert.Equal(["N°", "Recibida", "Cargó", "Es cliente", "Canal", "Estado", "Empresas", "Nombre", "Litros", "Urgente", "Fallas", "Visita"],
                Headers(sheet));
            // Las más nuevas primero: R2 (un cliente) y R1.
            var (r2, r1) = (sheet.Row(2), sheet.Row(3));
            Assert.Equal(FormRecord.FormatDisplayNumber("VIS", 2), r2.Cell(1).GetString());
            Assert.Equal(XLDataType.DateTime, r1.Cell(2).DataType);
            Assert.Equal(TimeZoneInfo.ConvertTimeFromUtc(World.SubmittedAtUtc(1), BuenosAires), r1.Cell(2).GetDateTime());
            Assert.Equal("Cliente", r2.Cell(3).GetString());
            Assert.Equal("Sí", r2.Cell(4).GetString());
            Assert.Equal("—", r1.Cell(4).GetString());
            Assert.Equal("WhatsApp", r1.Cell(5).GetString());
            Assert.Equal("Recibida", r1.Cell(6).GetString());
            Assert.True(r1.Cell(7).IsEmpty());
            // Un texto con «=» queda literal, sin fórmula.
            Assert.False(r1.Cell(8).HasFormula);
            Assert.Equal("=SUMA(A1)", r1.Cell(8).GetString());
            Assert.Equal(XLDataType.Number, r1.Cell(9).DataType);
            Assert.Equal(12.5, r1.Cell(9).GetDouble());
            // 16 cifras no entran en un número de Excel: van como texto, sin perder ninguna.
            Assert.Equal(XLDataType.Text, r2.Cell(9).DataType);
            Assert.Equal("1234567890123456", r2.Cell(9).GetString());
            Assert.Equal(XLDataType.Boolean, r1.Cell(10).DataType);
            Assert.True(r1.Cell(10).GetBoolean());
            Assert.True(r2.Cell(10).IsEmpty());
            Assert.Equal("Frío; Ruido", r1.Cell(11).GetString());
            Assert.Equal(XLDataType.DateTime, r1.Cell(12).DataType);
            Assert.Equal(new DateTime(2026, 11, 30), r1.Cell(12).GetDateTime());
            Assert.Null(sheet.Row(4).FirstCellUsed());
        }

        // Solo las visibles, en inglés: el N° y «Es cliente» siempre van; el texto de la pregunta es el del formulario.
        using var english = new HttpRequestMessage(HttpMethod.Post, world.Export)
        {
            Content = JsonContent.Create(new { columns = "Visible", visibleKeys = new[] { "channel", $"field:{world.Liters:D}" } }),
        };
        english.Headers.AcceptLanguage.ParseAdd("en-US");
        using var visible = await world.Client.SendAsync(english, Ct);
        Assert.True(visible.StatusCode == HttpStatusCode.OK, await visible.Content.ReadAsStringAsync(Ct));
        using (var workbook = new XLWorkbook(await visible.Content.ReadAsStreamAsync(Ct)))
        {
            var sheet = Assert.Single(workbook.Worksheets);
            Assert.Equal("Responses", sheet.Name);
            Assert.Equal(["No.", "Customer", "Channel", "Status", "Litros"], Headers(sheet));
            Assert.Equal("Yes", sheet.Cell(2, 2).GetString());
            Assert.Equal("Received", sheet.Cell(2, 4).GetString());
        }

        // Visible sin claves es un pedido inválido.
        using var missing = await world.Client.PostAsJsonAsync(world.Export, new { columns = "Visible" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
    }

    [Fact]
    public async Task Ten_thousand_responses_export_and_one_more_is_too_many()
    {
        // R2 es de un cliente y las otras 10.000, del dueño: sin filtros son 10.001.
        var world = await SeedAsync(factory, "Borde", filler: FormLimits.MaxExportRecords - 1);

        using var tooMany = await world.Client.PostAsJsonAsync(world.Export, new { }, Ct);
        (await AssertProblemAsync(tooMany, HttpStatusCode.Conflict, FormRecordExportErrors.TooManyCode)).Dispose();

        using var exported = await world.Client.PostAsJsonAsync(world.Export,
            new { filters = new { respondents = new[] { new { kind = "Member", id = world.OwnerId } } }, sort = "number" }, Ct);
        Assert.True(exported.StatusCode == HttpStatusCode.OK, await exported.Content.ReadAsStringAsync(Ct));
        using var workbook = new XLWorkbook(await exported.Content.ReadAsStreamAsync(Ct));
        var sheet = Assert.Single(workbook.Worksheets);
        var last = FormLimits.MaxExportRecords + 1;
        Assert.Equal(last, sheet.LastRowUsed()!.RowNumber());
        Assert.Equal(FormRecord.FormatDisplayNumber("VIS", 1), sheet.Cell(2, 1).GetString());
        Assert.Equal(FormRecord.FormatDisplayNumber("VIS", 3), sheet.Cell(3, 1).GetString());
        Assert.Equal(FormRecord.FormatDisplayNumber("VIS", last), sheet.Cell(last, 1).GetString());
    }

    [Fact]
    public async Task Two_exports_of_one_person_are_busy_and_a_catalog_preview_does_not_stop_it_nor_is_stopped()
    {
        var world = await SeedAsync(factory, "Barrera", filler: 0);

        await using (Taken(await TakeAsync(world, world.OwnerId, FormWorkLeaseKind.RecordExport)))
        {
            using var busy = await world.Client.PostAsJsonAsync(world.Export, new { }, Ct);
            (await AssertProblemAsync(busy, HttpStatusCode.Conflict, FormRecordExportErrors.BusyCode)).Dispose();
            // Con su exportación en curso, la persona puede revisar un catálogo.
            await using var preview = Taken(await TakeAsync(world, world.OwnerId, FormWorkLeaseKind.Preview));
        }

        await using (Taken(await TakeAsync(world, world.OwnerId, FormWorkLeaseKind.Preview)))
        {
            using var exported = await world.Client.PostAsJsonAsync(world.Export, new { }, Ct);
            Assert.True(exported.StatusCode == HttpStatusCode.OK, await exported.Content.ReadAsStringAsync(Ct));
        }

        // La exportación que terminó soltó su barrera.
        await using var after = Taken(await TakeAsync(world, world.OwnerId, FormWorkLeaseKind.RecordExport));
    }

    [Fact]
    public async Task With_its_organization_full_it_answers_429_too_many_at_once_with_retry_after()
    {
        var world = await SeedAsync(factory, "Sin lugar", filler: 0);
        await using var first = Taken(await TakeAsync(world, Guid.NewGuid(), FormWorkLeaseKind.Preview));
        await using var second = Taken(await TakeAsync(world, Guid.NewGuid(), FormWorkLeaseKind.RecordExport));

        using var refused = await world.Client.PostAsJsonAsync(world.Export, new { }, Ct);
        using var problem = await AssertProblemAsync(refused, HttpStatusCode.TooManyRequests, FormRecordExportErrors.TooManyAtOnceCode);
        Assert.Equal(TimeSpan.FromSeconds(FormWorkLeaseStore.RetryAfterSeconds), refused.Headers.RetryAfter?.Delta);
        Assert.Equal(FormWorkLeaseStore.RetryAfterSeconds, problem.RootElement.GetProperty("retryAfter").GetInt32());
    }

    [Fact]
    public async Task Past_its_budget_it_answers_503_timed_out_and_frees_the_barrier()
    {
        using var host = factory.WithWebHostBuilder(builder => builder.UseSetting("Forms:RecordExports:Budget", "00:00:00.0000001"));
        var world = await SeedAsync(host, "Presupuesto", filler: 0);

        using var response = await world.Client.PostAsJsonAsync(world.Export, new { }, Ct);
        (await AssertProblemAsync(response, HttpStatusCode.ServiceUnavailable, FormRecordExportErrors.TimedOutCode)).Dispose();
        await using var after = Taken(await TakeAsync(world, world.OwnerId, FormWorkLeaseKind.RecordExport));
    }

    [Fact]
    public async Task A_budget_that_runs_out_while_the_file_is_saved_answers_503_timed_out_and_frees_the_barrier()
    {
        // Las filas se leen enteras dentro del plazo, pero guardar el archivo termina recién cuando ya venció.
        using var host = factory.WithWebHostBuilder(builder => builder
            .UseSetting("Forms:RecordExports:Budget", "00:00:03")
            .ConfigureTestServices(services =>
            {
                var original = Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IFormRecordSpreadsheet));
                services.Remove(original);
                services.AddSingleton<IFormRecordSpreadsheet>(provider => new LateSave(
                    (IFormRecordSpreadsheet)ActivatorUtilities.CreateInstance(provider, original.ImplementationType!)));
            }));
        var world = await SeedAsync(host, "Guardado tarde", filler: 0);

        using var response = await world.Client.PostAsJsonAsync(world.Export, new { }, Ct);
        (await AssertProblemAsync(response, HttpStatusCode.ServiceUnavailable, FormRecordExportErrors.TimedOutCode)).Dispose();
        await using var after = Taken(await TakeAsync(world, world.OwnerId, FormWorkLeaseKind.RecordExport));
    }

    [Fact]
    public async Task Two_thousand_five_hundred_rows_come_in_order_reading_each_batch_of_values_once_and_without_offset()
    {
        const int rows = 2_500;
        var log = new ConcurrentQueue<string>();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.ConfigureDbContext<ApplicationDbContext>(options => options.AddInterceptors(new CommandRecorder(log)))));
        var world = await SeedAsync(host, "Lotes", filler: rows - 2);
        log.Clear();

        using var response = await world.Client.PostAsJsonAsync(world.Export, new { sort = "number" }, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        using var workbook = new XLWorkbook(await response.Content.ReadAsStreamAsync(Ct));
        var sheet = Assert.Single(workbook.Worksheets);
        Assert.Equal(rows + 1, sheet.LastRowUsed()!.RowNumber());
        Assert.Equal(Enumerable.Range(1, rows).Select(number => FormRecord.FormatDisplayNumber("VIS", number)),
            Enumerable.Range(2, rows).Select(row => sheet.Cell(row, 1).GetString()));

        string[] commands = [.. log];
        Assert.Equal(3, commands.Count(command => command.Contains("FROM tenant.\"FormRecordValues\"", StringComparison.Ordinal)));
        Assert.DoesNotContain(commands, command => command.Contains("OFFSET", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task A_response_corrected_while_the_file_is_built_still_comes_as_it_was_when_it_started()
    {
        var world = await SeedAsync(factory, "Corregida", filler: 0);
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(world.TenantId);
        var reader = services.GetRequiredService<IFormRecordReader>();
        var query = new FormRecordQuery(world.FormId, new HashSet<Guid>([world.VersionId]), null, null, new HashSet<Guid>(), false,
            new HashSet<Guid>(), new HashSet<Guid>(), null, null, [], new FormRecordSort(FormRecordSortKey.Number, false));
        Guid[] ids = [.. (await reader.ListExportIdsAsync(query, 10, [], Ct)).Select(row => row.Id)];
        Assert.Equal(2, ids.Length);

        // Entre la lista y su lote, alguien corrige la primera: la corrección la reemplaza por otra respuesta.
        var db = services.GetRequiredService<ApplicationDbContext>();
        var corrected = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            (await db.Set<FormRecord>().SingleAsync(record => record.Id == ids[0], ct)).Supersede(StartUtc.AddHours(1));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(corrected.IsSuccess);

        var batch = await reader.ListExportBatchAsync(query, ids, withItems: false, Ct);
        Assert.Equal(ids.Order(), batch.Rows.Select(row => row.Id).Order());
        Assert.Contains(batch.Values, value => value.RecordId == ids[0]);
    }

    [Fact]
    public async Task Without_the_export_permission_it_is_403_and_a_foreign_form_is_404()
    {
        var world = await SeedAsync(factory, "Permisos", filler: 0);

        var reader = await FormsTestData.MemberAsync(factory, world.TenantId, Permissions.Forms.RecordsRead);
        using var forbidden = await reader.PostAsJsonAsync(world.Export, new { }, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        var (other, _, _) = await FormsTestData.BusinessAsync(factory, "Ajena");
        using var foreign = await other.PostAsJsonAsync(world.Export, new { }, Ct);
        (await AssertProblemAsync(foreign, HttpStatusCode.NotFound, FormDefinitionErrors.NotFoundCode)).Dispose();
    }

    private static string[] Headers(IXLWorksheet sheet) => [.. sheet.Row(1).CellsUsed().Select(cell => cell.GetString())];

    private static async Task<JsonDocument> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == status, $"Expected {(int)status}, got {(int)response.StatusCode}: {body}");
        var problem = JsonDocument.Parse(body);
        Assert.Equal(code, problem.RootElement.GetProperty("code").GetString());
        return problem;
    }

    private async Task<Result<IAsyncDisposable>> TakeAsync(World world, Guid userId, FormWorkLeaseKind kind)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(world.TenantId);
        return await scope.ServiceProvider.GetRequiredService<IFormWorkLease>().TryTakeAsync(userId, kind, Ct);
    }

    private static IAsyncDisposable Taken(Result<IAsyncDisposable> result)
    {
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        return result.Value;
    }

    // Un formulario «Visita» con una versión activa (nombre, litros, urgente, fallas y fecha de visita). R1 es del dueño y tiene todo;
    // R2, de un cliente, trae 16 cifras en litros; después, <paramref name="filler"/> respuestas del dueño con un litro cada una.
    private async Task<World> SeedAsync(WebApplicationFactory<Program> host, string name, int filler)
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, host, name);
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        IReadOnlyList<FormDraftQuestion> questions = [];
        FormVersion version = null!;

        var published = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var definition = FormDefinition.Create("Visita", "VIS", FormAudience.Both, "Enviar",
            [
                Input(FormQuestionType.ShortText, "Nombre", maxLength: 80),
                Input(FormQuestionType.Number, "Litros", decimals: 2),
                Input(FormQuestionType.YesNo, "Urgente"),
                Input(FormQuestionType.MultiChoice, "Fallas", minSelections: 0, maxSelections: 2,
                    options: [new(null, "Frío"), new(null, "Ruido")]),
                Input(FormQuestionType.Date, "Visita"),
            ], []).Value;
            var state = FormDefinitionState.Create(definition.Id);
            state.LockPrefix(StartUtc);
            db.Add(definition);
            db.Add(state);
            version = FormVersion.Seal(definition, 1, ownerId, StartUtc.AddHours(-1)).Value;
            var publication = FormPublication.Create(definition.Id, version.Id, ownerId, StartUtc.AddHours(-1));
            Assert.True(publication.BeginPreparing().IsSuccess);
            Assert.True(publication.PublishAndActivate(state, StartUtc.AddHours(-1)).IsSuccess);
            db.Add(version);
            db.Add(publication);
            questions = FormDraft.QuestionsFromJson(version.QuestionsJson);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(published.IsSuccess, published.IsFailure ? published.Error.Code : null);

        var world = new World(client, tenantId, ownerId, version.DefinitionId, version.Id, questions);
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            world.Add(db, 1, member: true, record =>
            [
                FormRecordValue.ForText(record, world.Name, FormQuestionType.ShortText, "=SUMA(A1)"),
                FormRecordValue.ForNumber(record, world.Liters, 12.5m),
                FormRecordValue.ForYesNo(record, world.Urgent, true),
                FormRecordValue.ForChoice(record, world.Faults, FormQuestionType.MultiChoice, 0, questions[3].Options[0].ChoiceId, "Frío"),
                FormRecordValue.ForChoice(record, world.Faults, FormQuestionType.MultiChoice, 1, questions[3].Options[1].ChoiceId, "Ruido"),
                FormRecordValue.ForDate(record, world.Visit, new DateOnly(2026, 11, 30)),
            ]);
            world.Add(db, 2, member: false, record => [FormRecordValue.ForNumber(record, world.Liters, 1234567890123456m)]);
            for (var number = 3; number < 3 + filler; number++)
                world.Add(db, number, member: true, record => [FormRecordValue.ForNumber(record, world.Liters, 1m)]);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        return world;
    }

    private static FormDraftQuestionInput Input(FormQuestionType type, string label, int? maxLength = null, int? decimals = null,
        int? minSelections = null, int? maxSelections = null, IReadOnlyList<FormDraftChoiceInput>? options = null) =>
        new(null, type, label, Help: null, Required: false, maxLength, decimals, minSelections, maxSelections, CatalogId: null,
            Presentation: null, options ?? []);

    private sealed record World(HttpClient Client, Guid TenantId, Guid OwnerId, Guid FormId, Guid VersionId,
        IReadOnlyList<FormDraftQuestion> Questions)
    {
        public string Export => $"{FormsTestData.Forms}/{FormId}/records/export";
        public Guid Name => Questions[0].FieldId;
        public Guid Liters => Questions[1].FieldId;
        public Guid Urgent => Questions[2].FieldId;
        public Guid Faults => Questions[3].FieldId;
        public Guid Visit => Questions[4].FieldId;

        public static DateTime SubmittedAtUtc(int number) => StartUtc.AddMinutes(number);

        public void Add(ApplicationDbContext db, int number, bool member, Func<Guid, FormRecordValue[]> values)
        {
            var submittedAtUtc = SubmittedAtUtc(number);
            var sourceKey = $"whatsapp:{Guid.CreateVersion7():D}";
            var record = member
                ? FormRecord.CreateMember(FormId, VersionId, number, sourceKey, "whatsapp", OwnerId, [], submittedAtUtc, submittedAtUtc)
                : FormRecord.CreateContact(FormId, VersionId, number, sourceKey, "whatsapp", Guid.NewGuid(), submittedAtUtc, submittedAtUtc);
            db.Add(record);
            db.AddRange(values(record.Id));
        }
    }

    // Escribe el archivo de verdad y lo entrega recién cuando vence el plazo, como un guardado que se demora y no se puede cortar.
    private sealed class LateSave(IFormRecordSpreadsheet inner) : IFormRecordSpreadsheet
    {
        public async Task<byte[]> WriteAsync(FormRecordSheetLayout layout, IAsyncEnumerable<IReadOnlyList<FormRecordCell>> rows,
            CancellationToken ct)
        {
            var content = await inner.WriteAsync(layout, rows, ct);
            try
            {
                await Task.Delay(TimeSpan.FromMinutes(1), ct);
            }
            catch (OperationCanceledException)
            {
                // Venció mientras «guardaba»: igual devuelve el archivo, y el servicio tiene que notar que llegó tarde.
            }

            return content;
        }
    }

    private sealed class CommandRecorder(ConcurrentQueue<string> log) : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            log.Enqueue(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
