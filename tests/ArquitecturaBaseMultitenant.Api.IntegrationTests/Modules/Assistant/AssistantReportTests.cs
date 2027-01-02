using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ClosedXML.Excel;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// ADR 0074, pilar 2 (B5): el modelo pide un reporte con <c>report</c>, recibe filas agregadas (como mucho 50) y el turno termina en
/// <c>done</c> con <c>message.report</c>. La tarjeta y la descarga vuelven a correr la consulta guardada con los permisos de ahora:
/// el de otra persona es 404; sin el permiso del dataset, <c>permission</c>; con una persona dada de baja, <c>subject</c>; la
/// planilla sale en xlsx y csv en la cultura de la cuenta, y pasar el tope de la descarga es <c>TooManyRows</c>.
/// </summary>
public sealed partial class AssistantReportTests
{
    private const string LockedDataset = "test_locked";
    private const string ManyDataset = "test_many";
    private const string LateSubjectDataset = "test_late_subject";
    private const string ReadOnlyDataset = "test_read_without_export";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_model_gets_aggregated_rows_and_the_saved_report_runs_again_with_the_permissions_of_now()
    {
        await using var session = await AssistantTurnTestSession.CreateAsync("business", configure: builder =>
            builder.ConfigureTestServices(TestDatasets));
        session.Provider.ToolKey = "report";
        session.Provider.ToolArguments = new()
        {
            ["dataset"] = "members@1",
            ["query"] = new { groupBy = new[] { new { dimension = "status" } }, metrics = new[] { new { key = "count" } } },
        };
        var conversation = await session.ConversationAsync();
        session.Provider.Release();
        using var send = AssistantTurnTestSession.Request(HttpMethod.Post,
            session.Path + $"/conversations/{conversation.Id:D}/messages", AssistantTurnTestSession.Body(conversation, "Armá un reporte de auditoría"), Guid.NewGuid());
        using var response = await session.OpenStreamAsync(send, Ct);
        using var stream = await AssistantSseTestReader.OpenAsync(response, Ct);
        Assert.Equal("start", (await stream.NextAsync(Ct)).Event);
        var done = await stream.TerminalAsync(Ct);
        Assert.True(done.Event == "done", done.Data.ToString());

        // Al modelo: el resultado agregado, sin nombres, con el id del reporte.
        using var sent = JsonDocument.Parse(Assert.Single(session.Provider.ToolResults));
        var tool = sent.RootElement;
        Assert.Equal("accepted", tool.GetProperty("outcome").GetString());
        Assert.InRange(tool.GetProperty("rows").GetArrayLength(), 1, AssistantTechnicalLimits.ReportRows);
        Assert.Equal(1, tool.GetProperty("totalRows").GetInt32());
        var reportId = tool.GetProperty("reportId").GetGuid();
        Assert.Contains(reportId.ToString("D"), done.Data.ToString(), StringComparison.OrdinalIgnoreCase);
        // El mensaje dice el nombre del reporte, para que la tarjeta lo muestre mientras carga o si falla la lectura.
        Assert.Equal("Miembros por estado", done.Data.GetProperty("message").GetProperty("report").GetProperty("title").GetString());

        var history = (await session.HistoryAsync(conversation.Id, Ct))!;
        var answer = Assert.Single(history.Messages.Items, message => message.Report is not null);
        Assert.Equal(new AssistantMessageReportResponse(reportId, "members", 1, "Miembros por estado"), answer.Report);

        // La tarjeta: la consulta corre de nuevo, con los nombres de las columnas en la cultura de la cuenta.
        var card = (await session.Client.GetFromJsonAsync<AssistantReportResponse>(session.Path + $"/reports/{reportId:D}",
            AssistantTurnTestSession.Json, Ct))!;
        Assert.Null(card.Unavailable);
        Assert.Equal(["status", "count"], card.Columns.Select(column => column.Key));
        Assert.Equal("Estado", card.Columns[0].Label);
        // El nombre del reporte: el del dataset y por qué agrupa.
        Assert.Equal("Miembros por estado", card.Title);
        Assert.Equal(1, card.TotalRows);
        // El enum va tal cual a la tarjeta (el front lo traduce); en la planilla, con su texto.
        Assert.Equal("Active", Assert.Single(card.Rows)[0].GetString());

        // Un uuid agrupado se ve con el nombre de lo que identifica, nunca el id: el rol de sistema, en el idioma de quien mira.
        var byRole = await SeedAsync(session, conversation.Id, "members", [], groupBy: "role");
        var roles = (await session.Client.GetFromJsonAsync<AssistantReportResponse>(session.Path + $"/reports/{byRole:D}",
            AssistantTurnTestSession.Json, Ct))!;
        Assert.Equal(RoleTexts.NameIn(SystemRoles.TenantAdmin, CultureInfo.GetCultureInfo("es")), Assert.Single(roles.Rows)[0].GetString());

        // La descarga, en las dos planillas, con todas las filas.
        using (var csv = await ExportAsync(session, reportId, "csv"))
        {
            Assert.Equal(HttpStatusCode.OK, csv.StatusCode);
            Assert.Equal("text/csv", csv.Content.Headers.ContentType?.MediaType);
            var bytes = await csv.Content.ReadAsByteArrayAsync(Ct);
            Assert.Equal(Encoding.UTF8.GetPreamble(), bytes[..3]);
            Assert.StartsWith("Estado;Cantidad\r\nActivo;1\r\n", Encoding.UTF8.GetString(bytes[3..]), StringComparison.Ordinal);
        }
        using (var xlsx = await ExportAsync(session, reportId, "xlsx"))
        {
            Assert.Equal(HttpStatusCode.OK, xlsx.StatusCode);
            Assert.EndsWith(".xlsx", xlsx.Content.Headers.ContentDisposition?.FileName?.Trim('"'), StringComparison.Ordinal);
            using var workbook = new XLWorkbook(new MemoryStream(await xlsx.Content.ReadAsByteArrayAsync(Ct)));
            var sheet = workbook.Worksheet(1);
            Assert.Equal("Estado", sheet.Cell(1, 1).GetString());
            Assert.Equal("Activo", sheet.Cell(2, 1).GetString());
            Assert.Equal(1m, sheet.Cell(2, 2).GetValue<decimal>());
        }

        // De otra persona: no existe. Uno que no existe, tampoco.
        var foreign = await SeedAsync(session, conversation.Id, "members", [], owner: Guid.NewGuid());
        using (var other = await session.Client.GetAsync(session.Path + $"/reports/{foreign:D}", Ct))
            await AssistantTurnTestSession.AssertProblemAsync(other, HttpStatusCode.NotFound, AssistantErrors.ReportNotFoundCode);
        using (var other = await ExportAsync(session, foreign, "csv"))
            await AssistantTurnTestSession.AssertProblemAsync(other, HttpStatusCode.NotFound, AssistantErrors.ReportNotFoundCode);
        using (var missing = await session.Client.GetAsync(session.Path + $"/reports/{Guid.NewGuid():D}", Ct))
            await AssistantTurnTestSession.AssertProblemAsync(missing, HttpStatusCode.NotFound, AssistantErrors.ReportNotFoundCode);

        // Sin el permiso del dataset: la tarjeta lo dice y la descarga es 409 con el motivo.
        var locked = await SeedAsync(session, conversation.Id, LockedDataset, []);
        await AssertUnavailableAsync(session, locked, "permission");

        // Una persona que proyectó se dio de baja (una cuenta que ya no está cuenta como baja).
        var gone = await SeedAsync(session, conversation.Id, "members", [Guid.NewGuid()]);
        await AssertUnavailableAsync(session, gone, "subject");

        // Una persona dada de baja que la corrida de ahora proyecta, aunque el turno no la vio (más allá de sus filas o nueva).
        var late = await SeedAsync(session, conversation.Id, LateSubjectDataset, []);
        await AssertUnavailableAsync(session, late, "subject");

        // Pasar el tope de la descarga pide filtrar más; la tarjeta se sigue viendo.
        var many = await SeedAsync(session, conversation.Id, ManyDataset, []);
        using (var tooMany = await ExportAsync(session, many, "xlsx"))
        {
            await AssistantTurnTestSession.AssertProblemAsync(tooMany, HttpStatusCode.Conflict, AssistantErrors.ReportTooManyRowsCode);
        }
    }

    [Fact]
    public async Task An_additional_export_permission_hides_downloads_and_blocks_the_direct_route()
    {
        await using var session = await AssistantTurnTestSession.CreateAsync("business", configure: builder =>
            builder.ConfigureTestServices(TestDatasets));
        var conversation = await session.ConversationAsync();
        var reportId = await SeedAsync(session, conversation.Id, ReadOnlyDataset, []);

        var card = (await session.Client.GetFromJsonAsync<AssistantReportResponse>(session.Path + $"/reports/{reportId:D}",
            AssistantTurnTestSession.Json, Ct))!;
        Assert.Null(card.Unavailable);
        Assert.False(card.CanExport);
        Assert.NotEmpty(card.Rows);

        using var export = await ExportAsync(session, reportId, "csv");
        await AssistantTurnTestSession.AssertProblemAsync(export, HttpStatusCode.Conflict, AssistantErrors.ReportUnavailableCode);
    }

    private static async Task AssertUnavailableAsync(AssistantTurnTestSession session, Guid reportId, string reason)
    {
        using (var card = await session.Client.GetAsync(session.Path + $"/reports/{reportId:D}", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, card.StatusCode);
            using var body = JsonDocument.Parse(await card.Content.ReadAsStringAsync(Ct));
            Assert.Equal(reason, body.RootElement.GetProperty("unavailable").GetString());
            Assert.Equal(0, body.RootElement.GetProperty("rows").GetArrayLength());
        }
        using var export = await ExportAsync(session, reportId, "csv");
        Assert.Equal(HttpStatusCode.Conflict, export.StatusCode);
        using var problem = JsonDocument.Parse(await export.Content.ReadAsStringAsync(Ct));
        Assert.Equal(AssistantErrors.ReportUnavailableCode, problem.RootElement.GetProperty("code").GetString());
        Assert.Contains(reason, problem.RootElement.ToString(), StringComparison.Ordinal);
    }

    private static Task<HttpResponseMessage> ExportAsync(AssistantTurnTestSession session, Guid reportId, string format) =>
        session.Client.PostAsJsonAsync(session.Path + $"/reports/{reportId:D}/export", new { format }, Ct);

    /// <summary>Un reporte guardado en un mensaje nuevo de la conversación, como lo deja un turno.</summary>
    private static async Task<Guid> SeedAsync(AssistantTurnTestSession session, Guid conversationId, string dataset, Guid[] subjects,
        Guid? owner = null, string groupBy = "status")
    {
        using var scope = session.Host.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(session.TenantId!.Value);
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var message = AssistantMessage.Create(conversationId, "Assistant", "Complete", "Reporte de prueba", nowUtc);
        var query = JsonSerializer.Serialize(new ReportQuery(dataset, 1, [], [new ReportGrouping(groupBy)], [new ReportMetricSelection("count")], []),
            AssistantTurnJson.Options);
        var report = AssistantReport.Create(Guid.CreateVersion7(), conversationId, message.Id, owner ?? session.Account.UserId, dataset, 1, query,
            subjects, nowUtc);
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ApplicationDbContext>().AddRange(message, report);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
        return report.Id;
    }

    /// <summary>Datasets de prueba para permisos, privacidad y tope de descarga.</summary>
    private static void TestDatasets(IServiceCollection services)
    {
        services.AddScoped<IReportDatasetSource, TestDatasetSource>();
        var real = services.Single(descriptor => descriptor.ServiceType == typeof(IReportExecutor));
        services.Remove(real);
        services.AddScoped(real.ImplementationType!);
        services.AddScoped<IReportExecutor>(provider => new ManyRowsExecutor((IReportExecutor)provider.GetRequiredService(real.ImplementationType!)));
    }

    private sealed class TestDatasetSource : IReportDatasetSource
    {
        public IReadOnlyList<ReportDatasetDefinition> Datasets { get; } = [Dataset(LockedDataset, "test.nobody.has.it"), Dataset(ManyDataset, null),
            Dataset(LateSubjectDataset, null), Dataset(ReadOnlyDataset, null) with { ExportPermission = "test.nobody.has.export" }];

        private static ReportDatasetDefinition Dataset(string key, string? permission) => new()
        {
            Key = key,
            Version = 1,
            Access = Access.Business,
            Permissions = permission is null ? [] : [permission],
            Exposure = CapabilityExposure.Organization,
            Routes = [],
            Screen = "business.home",
            Dimensions = [ReportDimension.Choice("status", ReportDimensionType.Enum)],
            Metrics = [new ReportMetric("count", ReportMetricKind.Count)],
        };
    }

    private sealed class ManyRowsExecutor(IReportExecutor real) : IReportExecutor
    {
        public Task<Result<ReportResult>> RunAsync(ReportQuery query, ReportRun run, CancellationToken cancellationToken) =>
            query.Dataset switch
            {
                ManyDataset => Task.FromResult(Result.Success(new ReportResult(Columns,
                    [.. Enumerable.Range(0, run.MaxRows).Select(index => (IReadOnlyList<object?>)[$"S{index}", 1L])], run.MaxRows + 1, true, []))),
                // Una cuenta que no existe cuenta como baja.
                LateSubjectDataset => Task.FromResult(Result.Success(new ReportResult(Columns, [["Active", 1L]], 1, false, [Guid.NewGuid()]))),
                ReadOnlyDataset => Task.FromResult(Result.Success(new ReportResult(Columns, [["Active", 1L]], 1, false, []))),
                _ => real.RunAsync(query, run, cancellationToken),
            };

        private static readonly ReportColumn[] Columns =
            [new ReportColumn("status", ReportColumnType.Enum, "status"), new ReportColumn("count", ReportColumnType.Number, "count")];
    }
}
