using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Spreadsheets;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Files;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Spreadsheets;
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
        LateSave? lateSave = null;
        using var host = factory.WithWebHostBuilder(builder => builder
            .UseSetting("Forms:RecordExports:Budget", "00:00:03")
            .ConfigureTestServices(services =>
            {
                var original = Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IFormRecordSpreadsheet));
                services.Remove(original);
                services.AddSingleton<IFormRecordSpreadsheet>(provider =>
                {
                    lateSave = new LateSave(
                        (IFormRecordSpreadsheet)ActivatorUtilities.CreateInstance(provider, original.ImplementationType!));
                    return lateSave;
                });
            }));
        var world = await SeedAsync(host, "Guardado tarde", filler: 0);

        using var response = await world.Client.PostAsJsonAsync(world.Export, new { }, Ct);
        (await AssertProblemAsync(response, HttpStatusCode.ServiceUnavailable, FormRecordExportErrors.TimedOutCode)).Dispose();
        Assert.True(lateSave?.LastStreamDisposed, "El stream temporal debe cerrarse cuando vence el presupuesto.");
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
    public async Task Streaming_export_matches_ClosedXml_workbook_cell_by_cell_in_spanish_and_english()
    {
        CapturingWriter? capture = null;
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            var original = Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IFormRecordSpreadsheet));
            services.Remove(original);
            services.AddSingleton<IFormRecordSpreadsheet>(provider =>
            {
                capture = new CapturingWriter(
                    (IFormRecordSpreadsheet)ActivatorUtilities.CreateInstance(provider, original.ImplementationType!));
                return capture;
            });
        }));
        var world = await SeedRichFormAsync(host, "Paridad");

        using (var spanish = await world.Client.PostAsJsonAsync(world.Export, new { sort = "number" }, Ct))
        {
            Assert.True(spanish.StatusCode == HttpStatusCode.OK, await spanish.Content.ReadAsStringAsync(Ct));
            var expectedBytes = await capture!.WriteReferenceClosedXmlAsync(Ct);
            using var expectedBook = new XLWorkbook(new MemoryStream(expectedBytes, writable: false));
            using var actualBook = new XLWorkbook(await spanish.Content.ReadAsStreamAsync(Ct));
            TabularSpreadsheetTests.AssertWorkbooksEqualCellByCell(expectedBook, actualBook);
        }

        using var englishRequest = new HttpRequestMessage(HttpMethod.Post, world.Export)
        {
            Content = JsonContent.Create(new { sort = "-number" }),
        };
        englishRequest.Headers.AcceptLanguage.ParseAdd("en-US");
        using (var english = await world.Client.SendAsync(englishRequest, Ct))
        {
            Assert.True(english.StatusCode == HttpStatusCode.OK, await english.Content.ReadAsStringAsync(Ct));
            var expectedBytes = await capture!.WriteReferenceClosedXmlAsync(Ct);
            using var expectedBook = new XLWorkbook(new MemoryStream(expectedBytes, writable: false));
            using var actualBook = new XLWorkbook(await english.Content.ReadAsStreamAsync(Ct));
            TabularSpreadsheetTests.AssertWorkbooksEqualCellByCell(expectedBook, actualBook);
        }
    }

    [Fact]
    public async Task Ten_thousand_responses_with_twenty_questions_export_under_fifty_megabytes_in_stable_order()
    {
        const long maxPeakBytes = 50L * 1024 * 1024;
        var world = await SeedTwentyQuestionVolumeAsync(factory, "Volumen 20 preguntas", FormLimits.MaxExportRecords);

        // Calienta el pipeline de la organización antes de medir, para no mezclar cachés de arranque ni JIT con el Excel.
        using (var warmup = await world.Client.PostAsJsonAsync(world.Export,
            new { filters = new { received = new { toUtc = StartUtc.AddMinutes(3) } } }, Ct))
        {
            Assert.True(warmup.StatusCode == HttpStatusCode.OK, await warmup.Content.ReadAsStringAsync(Ct));
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var baseline = GC.GetTotalMemory(forceFullCollection: true);
        long peakRaw = 0;

        using var samplerStop = new CancellationTokenSource();
        var sampler = Task.Run(async () =>
        {
            while (!samplerStop.IsCancellationRequested)
            {
                var current = GC.GetTotalMemory(forceFullCollection: false) - baseline;
                if (current > peakRaw) peakRaw = current;
                try { await Task.Delay(5, samplerStop.Token); }
                catch (OperationCanceledException) { break; }
            }
        }, CancellationToken.None);

        await using var downloaded = PrivateFileBuffer.Create();
        long afterExportRetained;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, world.Export)
            {
                Content = JsonContent.Create(new { sort = "number" }),
            };
            using var response = await world.Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, Ct);
            Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
            await using var body = await response.Content.ReadAsStreamAsync(Ct);
            await body.CopyToAsync(downloaded, PrivateFileBuffer.BufferSize, Ct);
            afterExportRetained = GC.GetTotalMemory(forceFullCollection: true) - baseline;
        }
        finally
        {
            await samplerStop.CancelAsync();
            await sampler;
        }

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"HTTP 10.000 × 20: peakRaw={peakRaw / (1024d * 1024d):F2} MB, afterRetained={afterExportRetained / (1024d * 1024d):F2} MB, fileBytes={downloaded.Length}");
        Assert.True(peakRaw < maxPeakBytes,
            $"El pico de memoria administrada ({peakRaw / (1024d * 1024d):F2} MB) supera el tope de 50 MB.");
        Assert.True(afterExportRetained < maxPeakBytes,
            $"La memoria retenida tras exportar ({afterExportRetained / (1024d * 1024d):F2} MB) supera 50 MB.");

        downloaded.Position = 0;
        using var workbook = new XLWorkbook(downloaded);
        var sheet = Assert.Single(workbook.Worksheets);
        Assert.Equal("Respuestas", sheet.Name);
        Assert.Equal(FormLimits.MaxExportRecords + 1, sheet.LastRowUsed()!.RowNumber());
        Assert.Equal(26, sheet.LastColumnUsed()!.ColumnNumber());
        Assert.Equal(FormRecord.FormatDisplayNumber("VOL", 1), sheet.Cell(2, 1).GetString());
        Assert.Equal(FormRecord.FormatDisplayNumber("VOL", 5_000), sheet.Cell(5_001, 1).GetString());
        Assert.Equal(FormRecord.FormatDisplayNumber("VOL", FormLimits.MaxExportRecords), sheet.Cell(FormLimits.MaxExportRecords + 1, 1).GetString());
        Assert.Equal("=SUMA(A10)", sheet.Cell(11, 7).GetString());
        Assert.True(sheet.Cell(11, 7).Style.IncludeQuotePrefix);
        Assert.False(sheet.Cell(11, 7).HasFormula);
        // Columna 26 = pregunta 20 (Total ARS calculado).
        Assert.Equal("Total (ARS)", sheet.Cell(1, 26).GetString());
        Assert.Equal("#,##0.00", sheet.Cell(2, 26).Style.NumberFormat.Format);
        Assert.Equal(12.25m, sheet.Cell(2, 26).GetValue<decimal>());
        Assert.Equal(10_000 * 12.25m, sheet.Cell(FormLimits.MaxExportRecords + 1, 26).GetValue<decimal>());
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

    private async Task<World> SeedRichFormAsync(WebApplicationFactory<Program> host, string name)
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, host, name);
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var currency = CurrencyCode.Create("ARS").Value;
        IReadOnlyList<FormDraftQuestion> questions = [];
        FormVersion v1 = null!;
        FormVersion v2 = null!;

        var published = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var definition = FormDefinition.Create("Visita completa", "COM", FormAudience.Both, "Enviar",
                [Input(FormQuestionType.ShortText, "Nombre", maxLength: 80)], []).Value;
            var state = FormDefinitionState.Create(definition.Id);
            state.LockPrefix(StartUtc);
            db.Add(definition);
            db.Add(state);
            v1 = FormVersion.Seal(definition, 1, ownerId, StartUtc.AddHours(-2)).Value;
            var pub1 = FormPublication.Create(definition.Id, v1.Id, ownerId, StartUtc.AddHours(-2));
            Assert.True(pub1.BeginPreparing().IsSuccess);
            Assert.True(pub1.PublishAndActivate(state, StartUtc.AddHours(-2)).IsSuccess);
            db.AddRange(v1, pub1);

            var nameId = Assert.Single(definition.ReadDraft().Questions).FieldId;
            var blockAlias = Guid.NewGuid();
            var saved = definition.SaveDraft("Visita completa", "COM", FormAudience.Both, "Enviar",
            [
                Input(FormQuestionType.ShortText, "Nombre", maxLength: 80) with { FieldId = nameId },
                Input(FormQuestionType.Number, "Litros", decimals: 2),
                Input(FormQuestionType.YesNo, "Urgente"),
                Input(FormQuestionType.MultiChoice, "Fallas", minSelections: 0, maxSelections: 2,
                    options: [new(null, "Frío"), new(null, "Ruido")]),
                Input(FormQuestionType.Date, "Visita"),
                Input(FormQuestionType.Location, "Ubicación"),
                Input(FormQuestionType.Calculation, "Total") with
                {
                    Calculation = new([new(FormFormulaTokenKind.Number, 10m)], "ARS", 2),
                },
                Input(FormQuestionType.ShortText, "Oculta", maxLength: 80) with
                {
                    VisibleIf = [new(nameId, FormConditionOperators.Unanswered, [])],
                },
                Input(FormQuestionType.Rows, "Ítems") with { ClientFieldId = blockAlias, Rows = new(0, 10) },
                Input(FormQuestionType.Number, "Cantidad", decimals: 0) with { RowsOf = blockAlias },
            ], [], isPrefixLocked: true);
            Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
            v2 = FormVersion.Seal(definition, 2, ownerId, StartUtc.AddHours(-1)).Value;
            var pub2 = FormPublication.Create(definition.Id, v2.Id, ownerId, StartUtc.AddHours(-1));
            Assert.True(pub2.BeginPreparing().IsSuccess);
            Assert.True(pub2.PublishAndActivate(state, StartUtc.AddHours(-1)).IsSuccess);
            db.AddRange(v2, pub2);
            questions = FormDraft.QuestionsFromJson(v2.QuestionsJson);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(published.IsSuccess, published.IsFailure ? published.Error.Code : null);

        var world = new World(client, tenantId, ownerId, v2.DefinitionId, v2.Id, questions);
        var savedRecords = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var r1 = FormRecord.CreateMember(v1.DefinitionId, v1.Id, 1, $"whatsapp:{Guid.CreateVersion7():D}", "whatsapp", ownerId,
                [], StartUtc.AddMinutes(1), StartUtc.AddMinutes(1));
            db.Add(r1);
            db.Add(FormRecordValue.ForText(r1.Id, questions[0].FieldId, FormQuestionType.ShortText, "=SUMA(A1)"));

            var r2 = FormRecord.CreateContact(v2.DefinitionId, v2.Id, 2, $"whatsapp:{Guid.CreateVersion7():D}", "whatsapp",
                Guid.NewGuid(), StartUtc.AddMinutes(2), StartUtc.AddMinutes(2));
            r2.SetHiddenFields([questions[7].FieldId]);
            db.Add(r2);
            db.AddRange(
                FormRecordValue.ForText(r2.Id, questions[0].FieldId, FormQuestionType.ShortText, "  Cliente Norte\nPiso 2  "),
                FormRecordValue.ForNumber(r2.Id, questions[1].FieldId, 12.5m),
                FormRecordValue.ForYesNo(r2.Id, questions[2].FieldId, true),
                FormRecordValue.ForChoice(r2.Id, questions[3].FieldId, FormQuestionType.MultiChoice, 0, questions[3].Options[0].ChoiceId, "Frío"),
                FormRecordValue.ForChoice(r2.Id, questions[3].FieldId, FormQuestionType.MultiChoice, 1, questions[3].Options[1].ChoiceId, "Ruido"),
                FormRecordValue.ForDate(r2.Id, questions[4].FieldId, new DateOnly(2026, 11, 30)),
                FormRecordValue.ForLocation(r2.Id, questions[5].FieldId, 0, -34.603722m),
                FormRecordValue.ForLocation(r2.Id, questions[5].FieldId, 1, -58.381592m),
                FormRecordValue.ForLocation(r2.Id, questions[5].FieldId, 2, 12.5m),
                FormRecordValue.ForCalculation(r2.Id, questions[6].FieldId, 1250.75m, currency),
                FormRecordValue.ForRows(r2.Id, questions[8].FieldId, 2));
            db.AddRange(
                FormRecordRowValue.From(questions[8].FieldId, 0, FormRecordValue.ForNumber(r2.Id, questions[9].FieldId, 3m)),
                FormRecordRowValue.From(questions[8].FieldId, 1, FormRecordValue.ForNumber(r2.Id, questions[9].FieldId, 7m)));

            var r3 = FormRecord.CreateMember(v2.DefinitionId, v2.Id, 3, $"whatsapp:{Guid.CreateVersion7():D}", "whatsapp", ownerId,
                [], StartUtc.AddMinutes(3), StartUtc.AddMinutes(3));
            db.Add(r3);
            db.AddRange(
                FormRecordValue.ForNumber(r3.Id, questions[1].FieldId, 1234567890123456m),
                FormRecordValue.ForYesNo(r3.Id, questions[2].FieldId, false),
                FormRecordValue.ForCalculation(r3.Id, questions[6].FieldId, 0m, currency));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(savedRecords.IsSuccess, savedRecords.IsFailure ? savedRecords.Error.Code : null);
        return world;
    }

    private async Task<World> SeedTwentyQuestionVolumeAsync(WebApplicationFactory<Program> host, string name, int count)
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, host, name);
        var currency = CurrencyCode.Create("ARS").Value;
        IReadOnlyList<FormDraftQuestion> questions = [];
        FormVersion version = null!;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            var db = services.GetRequiredService<ApplicationDbContext>();
            var published = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                List<FormDraftQuestionInput> inputs =
                [
                    Input(FormQuestionType.ShortText, "Texto 1", maxLength: 80),
                    Input(FormQuestionType.Number, "Número 2", decimals: 2),
                    Input(FormQuestionType.Date, "Fecha 3"),
                    Input(FormQuestionType.YesNo, "Bandera 4"),
                    Input(FormQuestionType.Choice, "Estado 5", options: [new(null, "Alto"), new(null, "Medio"), new(null, "Bajo")]),
                ];
                for (var q = 6; q <= 19; q++)
                {
                    inputs.Add(q % 2 == 0
                        ? Input(FormQuestionType.ShortText, $"Campo {q}", maxLength: 80)
                        : Input(FormQuestionType.Number, $"Medida {q}", decimals: 2));
                }
                inputs.Add(Input(FormQuestionType.Calculation, "Total") with
                {
                    Calculation = new([new(FormFormulaTokenKind.Number, 12.25m)], "ARS", 2),
                });

                var definition = FormDefinition.Create("Volumen", "VOL", FormAudience.Employees, "Enviar", inputs, []).Value;
                var state = FormDefinitionState.Create(definition.Id);
                state.LockPrefix(StartUtc);
                db.AddRange(definition, state);
                version = FormVersion.Seal(definition, 1, ownerId, StartUtc.AddHours(-1)).Value;
                var publication = FormPublication.Create(definition.Id, version.Id, ownerId, StartUtc.AddHours(-1));
                Assert.True(publication.BeginPreparing().IsSuccess);
                Assert.True(publication.PublishAndActivate(state, StartUtc.AddHours(-1)).IsSuccess);
                db.AddRange(version, publication);
                questions = FormDraft.QuestionsFromJson(version.QuestionsJson);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(published.IsSuccess, published.IsFailure ? published.Error.Code : null);
        }

        const int seedBatch = 1_000;
        var baseDate = new DateOnly(2026, 11, 30);
        var choices = questions[4].Options;
        for (var start = 1; start <= count; start += seedBatch)
        {
            var end = Math.Min(count, start + seedBatch - 1);
            await using var scope = factory.Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            var db = services.GetRequiredService<ApplicationDbContext>();
            var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                for (var number = start; number <= end; number++)
                {
                    var when = StartUtc.AddMinutes(number);
                    var record = FormRecord.CreateMember(version.DefinitionId, version.Id, number,
                        $"whatsapp:{Guid.CreateVersion7():D}", "whatsapp", ownerId, [], when, when);
                    db.Add(record);
                    var choice = choices[number % choices.Count];
                    db.AddRange(
                        FormRecordValue.ForText(record.Id, questions[0].FieldId, FormQuestionType.ShortText,
                            number % 10 == 0 ? $"=SUMA(A{number})" : $"Respuesta {number}"),
                        FormRecordValue.ForNumber(record.Id, questions[1].FieldId, number * 1.25m),
                        FormRecordValue.ForDate(record.Id, questions[2].FieldId, baseDate.AddDays(number % 60)),
                        FormRecordValue.ForYesNo(record.Id, questions[3].FieldId, number % 2 == 0),
                        FormRecordValue.ForChoice(record.Id, questions[4].FieldId, FormQuestionType.Choice, 0, choice.ChoiceId, choice.Label));
                    for (var q = 5; q < 19; q++)
                    {
                        db.Add(q % 2 == 1
                            ? FormRecordValue.ForText(record.Id, questions[q].FieldId, FormQuestionType.ShortText, $"Detalle {number}-{q}")
                            : FormRecordValue.ForNumber(record.Id, questions[q].FieldId, (number % 100) + 0.5m));
                    }
                    db.Add(FormRecordValue.ForCalculation(record.Id, questions[19].FieldId, number * 12.25m, currency));
                }
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        }

        return new World(client, tenantId, ownerId, version.DefinitionId, version.Id, questions);
    }

    // Escribe el archivo de verdad y lo entrega recién cuando vence el plazo, como un guardado que se demora y no se puede cortar.
    private sealed class LateSave(IFormRecordSpreadsheet inner) : IFormRecordSpreadsheet
    {
        public bool LastStreamDisposed { get; private set; }

        public async Task<Stream> WriteAsync(FormRecordSheetLayout layout, IAsyncEnumerable<IReadOnlyList<FormRecordCell>> rows,
            CancellationToken ct)
        {
            var content = await inner.WriteAsync(layout, rows, ct);
            LastStreamDisposed = false;
            try
            {
                await Task.Delay(TimeSpan.FromMinutes(1), ct);
            }
            catch (OperationCanceledException)
            {
                // Venció mientras «guardaba»: igual devuelve el archivo, y el servicio tiene que notar que llegó tarde y cerrarlo.
            }

            return new TrackedStream(content, () => LastStreamDisposed = true);
        }
    }

    private sealed class CapturingWriter(IFormRecordSpreadsheet inner) : IFormRecordSpreadsheet
    {
        private FormRecordSheetLayout? _layout;
        private List<IReadOnlyList<FormRecordCell>> _rows = [];

        public Task<Stream> WriteAsync(FormRecordSheetLayout layout, IAsyncEnumerable<IReadOnlyList<FormRecordCell>> rows,
            CancellationToken ct)
        {
            _layout = layout;
            _rows = [];
            return inner.WriteAsync(layout, CaptureAsync(rows, ct), ct);
        }

        public Task<byte[]> WriteReferenceClosedXmlAsync(CancellationToken ct)
        {
            TabularHeader[] headers = [.. _layout!.Headers.Select(header => new TabularHeader(header))];
            IReadOnlyList<TabularCell>[] tabular =
            [
                .. _rows.Select(row => (IReadOnlyList<TabularCell>)[.. row.Select(cell =>
                    new TabularCell(cell.Text, cell.Number, cell.Date, cell.Format, cell.Timestamp, cell.Boolean))]),
            ];
            return TabularSpreadsheet.WriteWorkbookAsync(_layout.Name, headers, ToAsync(tabular), sizedRows: 200, ct);
        }

        private async IAsyncEnumerable<IReadOnlyList<FormRecordCell>> CaptureAsync(
            IAsyncEnumerable<IReadOnlyList<FormRecordCell>> source, [EnumeratorCancellation] CancellationToken ct)
        {
            await foreach (var row in source.WithCancellation(ct))
            {
                _rows.Add(row);
                yield return row;
            }
        }

        private static async IAsyncEnumerable<IReadOnlyList<TabularCell>> ToAsync(IEnumerable<IReadOnlyList<TabularCell>> rows)
        {
            await Task.CompletedTask;
            foreach (var row in rows) yield return row;
        }
    }

    private sealed class TrackedStream(Stream inner, Action onDisposed) : Stream
    {
        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => inner.CanWrite;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => inner.Position = value; }
        public override void Flush() => inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            inner.ReadAsync(buffer, cancellationToken);
        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
        public override void SetLength(long value) => inner.SetLength(value);
        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
                onDisposed();
            }
            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            await inner.DisposeAsync();
            onDisposed();
            await base.DisposeAsync();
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
