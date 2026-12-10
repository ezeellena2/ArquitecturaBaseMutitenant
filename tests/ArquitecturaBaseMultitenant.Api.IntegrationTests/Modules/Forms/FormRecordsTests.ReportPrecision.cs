using System.Globalization;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormRecordsTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Report_and_csv_use_each_money_scale_and_keep_the_plain_decimal_policy(bool grouped)
    {
        const string code = "KWD";
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Precisión de los reportes");
        using var owner = client;
        var definition = FormDefinition.Create("Gastos", "GAS", FormAudience.Both, "Enviar", [
            Input(FormQuestionType.Calculation, "Importe") with { Calculation = new([new(FormFormulaTokenKind.Number, 1m)], code, 3) },
            Input(FormQuestionType.Number, "Cantidad") with { Decimals = 3 },
        ], []).Value;
        var state = FormDefinitionState.Create(definition.Id);
        state.LockPrefix(StartUtc);
        var currency = CurrencyCode.Create(code).Value;
        var answers = new[] { 1.005m, 1.006m };
        Guid amountId = default, quantityId = default;
        await ReportDatasetJourney.SeedAsync(factory, tenantId, db =>
        {
            db.AddRange(definition, state);
            var version = Publish(db, definition, state, 1, ownerId, fails: false);
            var questions = FormDraft.QuestionsFromJson(version.QuestionsJson);
            amountId = questions[0].FieldId;
            quantityId = questions[1].FieldId;
            for (var index = 0; index < answers.Length; index++)
            {
                var record = FormRecord.CreateMember(definition.Id, version.Id, index + 1, $"whatsapp:{Guid.NewGuid():D}",
                    "whatsapp", ownerId, [], StartUtc, StartUtc);
                db.AddRange(record, FormRecordValue.ForCalculation(record.Id, amountId, answers[index], currency),
                    FormRecordValue.ForNumber(record.Id, quantityId, answers[index]));
            }
        });

        var currencyDimension = $"currency:field:{amountId:D}";
        var form = new ReportFilter("form", ReportFilterOperator.Eq, Value: $"{definition.Id:D}");
        var query = ReportDatasetJourney.Query(SubmissionDataset,
            grouped ? [form] : [form, new(currencyDimension, ReportFilterOperator.In, Values: [code])],
            grouped ? [currencyDimension] : [], $"avg:field:{amountId:D}", $"sum:field:{amountId:D}", $"avg:field:{quantityId:D}");
        var result = await ReportDatasetJourney.RunAsync(factory, tenantId, query, named: true);

        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        var dataset = services.GetServices<IReportDatasetSource>().SelectMany(source => source.Datasets).Single(item => item.Id == SubmissionId);
        var previousCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("es-AR");
            var csv = await services.GetRequiredService<AssistantReportSheetBuilder>().BuildAsync(dataset, result, AssistantReportExportFormat.Csv, Ct);
            using var reader = new StreamReader(csv.Content);
            _ = await reader.ReadLineAsync(Ct);
            var line = await reader.ReadLineAsync(Ct);
            Assert.Multiple(
                () => Assert.Equal(grouped ? new object?[] { code, 1.006m, 2.011m, 1.01m } : [1.006m, 2.011m, 1.01m], Assert.Single(result.Rows)),
                () => Assert.Equal(grouped ? new object?[] { code, "1.006", "2.011", "1.01" } : ["1.006", "2.011", "1.01"],
                    Assert.Single(result.RowsForJson(dataset))),
                () => Assert.Equal(grouped ? "KWD;1,006;2,011;1,01" : "1,006;2,011;1,01", line));
        }
        finally
        {
            CultureInfo.CurrentUICulture = previousCulture;
        }
    }
}
