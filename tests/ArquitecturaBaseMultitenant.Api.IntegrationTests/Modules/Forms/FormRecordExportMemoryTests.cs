using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Files;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// KAN-839: el pico de memoria viva al exportar 10.000 respuestas con 20 preguntas por HTTP, con la base real. Carga 200.000 valores,
/// así que se corre a pedido (<c>--explicit on</c>); en cada corrida queda la que escribe 10.000 filas sin base, en
/// <c>TabularSpreadsheetTests</c>.
/// </summary>
[Collection(IsolatedMemoryTestGroup.Name)]
public sealed class FormRecordExportMemoryTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly DateTime StartUtc = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact(Explicit = true)]
    public async Task Ten_thousand_responses_with_twenty_questions_export_under_ten_megabytes_in_stable_order()
    {
        SamplingWriter? writer = null;
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            var original = Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IFormRecordSpreadsheet));
            services.Remove(original);
            services.AddSingleton<IFormRecordSpreadsheet>(provider => writer = new SamplingWriter(
                (IFormRecordSpreadsheet)ActivatorUtilities.CreateInstance(provider, original.ImplementationType!)));
        }));
        var (httpClient, exportUrl) = await SeedTwentyQuestionVolumeAsync(host, FormLimits.MaxExportRecords);
        using var client = httpClient;

        // Calienta el pipeline de la organización antes de medir, para no mezclar cachés de arranque ni JIT con el Excel.
        using (var warmup = await client.PostAsJsonAsync(exportUrl,
            new { filters = new { received = new { toUtc = StartUtc.AddMinutes(3) } } }, Ct))
        {
            Assert.True(warmup.StatusCode == HttpStatusCode.OK, await warmup.Content.ReadAsStringAsync(Ct));
        }

        var peak = LiveMemoryPeak.Start();
        writer!.Peak = peak;

        await using var downloaded = PrivateFileBuffer.Create();
        using (var request = new HttpRequestMessage(HttpMethod.Post, exportUrl) { Content = JsonContent.Create(new { sort = "number" }) })
        using (var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, Ct))
        {
            Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
            await using var body = await response.Content.ReadAsStreamAsync(Ct);
            await body.CopyToAsync(downloaded, PrivateFileBuffer.BufferSize, Ct);
            peak.Sample();
        }

        Assert.True(writer.Samples >= FormLimits.MaxExportRecords / SamplingWriter.Every);
        // Por partes quedan vivos menos de 4 MB; con el libro entero de ClosedXML, 24.
        peak.AssertUnder(10, $"HTTP 10.000 × 20 en {downloaded.Length} bytes");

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

    private async Task<(HttpClient Client, string ExportUrl)> SeedTwentyQuestionVolumeAsync(WebApplicationFactory<Program> host, int count)
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, host, "Volumen 20 preguntas");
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

        return (client, $"{FormsTestData.Forms}/{version.DefinitionId}/records/export");
    }

    private static FormDraftQuestionInput Input(FormQuestionType type, string label, int? maxLength = null, int? decimals = null,
        IReadOnlyList<FormDraftChoiceInput>? options = null) =>
        new(null, type, label, Help: null, Required: false, maxLength, decimals, MinSelections: null, MaxSelections: null,
            CatalogId: null, Presentation: null, options ?? []);

    // Mide mientras el Excel pide filas, que es cuando conviven el lote leído y el archivo a medio escribir.
    private sealed class SamplingWriter(IFormRecordSpreadsheet inner) : IFormRecordSpreadsheet
    {
        public const int Every = 500;

        public LiveMemoryPeak? Peak { get; set; }
        public int Samples { get; private set; }

        public Task<Stream> WriteAsync(FormRecordSheetLayout layout, IAsyncEnumerable<IReadOnlyList<FormRecordCell>> rows,
            CancellationToken ct) => inner.WriteAsync(layout, SampleAsync(rows, ct), ct);

        private async IAsyncEnumerable<IReadOnlyList<FormRecordCell>> SampleAsync(IAsyncEnumerable<IReadOnlyList<FormRecordCell>> rows,
            [EnumeratorCancellation] CancellationToken ct)
        {
            var count = 0;
            await foreach (var row in rows.WithCancellation(ct))
            {
                if (++count % Every == 0 && Peak is { } peak)
                {
                    peak.Sample();
                    Samples++;
                }

                yield return row;
            }
        }
    }
}
