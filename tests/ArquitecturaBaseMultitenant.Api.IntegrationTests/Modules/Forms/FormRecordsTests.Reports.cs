using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormRecordsTests
{
    private const string SubmissionDataset = "form_submissions";
    private const string SubmissionId = SubmissionDataset + "@1";
    private const string SubmissionTool = SubmissionDataset + "_v1";

    [Fact]
    public Task Submission_dataset_declares_permissions_and_bilingual_columns() =>
        ReportDatasetJourney.AssertDeclaredAsync(factory, SubmissionId, [Permissions.Forms.RecordsRead], "forms");

    [Fact]
    public async Task Submission_report_distinguishes_unnamed_active_respondents_by_masked_email()
    {
        var world = await SeedAsync("Identidades de un reporte");
        using var owner = world.Client;
        using var firstClient = FormsTestData.Client(factory);
        using var secondClient = FormsTestData.Client(factory);
        var first = await AccountJourney.RegisterAsync(factory, firstClient, Ct, Email.Create($"al{Guid.NewGuid():N}@example.test").Value);
        var second = await AccountJourney.RegisterAsync(factory, secondClient, Ct, Email.Create($"be{Guid.NewGuid():N}@example.test").Value);
        await OrganizationJourney.AddActiveMemberAsync(factory, world.TenantId, first.UserId, Ct);
        await OrganizationJourney.AddActiveMemberAsync(factory, world.TenantId, second.UserId, Ct);
        var submittedAtUtc = StartUtc.AddDays(1);
        FormRecord Answer(Guid userId, int number) => FormRecord.CreateMember(world.FormId, world.VersionIds[3], number,
            $"whatsapp:{Guid.NewGuid():D}", "whatsapp", userId, [], submittedAtUtc, submittedAtUtc);

        await ReportDatasetJourney.SeedAsync(factory, world.TenantId, db =>
        {
            var forgotten = Answer(world.OwnerId, 8);
            forgotten.ForgetRespondent();
            db.AddRange(Answer(first.UserId, 6), Answer(second.UserId, 7), forgotten);
        });

        var query = ReportDatasetJourney.Query(SubmissionDataset, [
            new("form", ReportFilterOperator.Eq, Value: $"{world.FormId:D}"),
            new("received", ReportFilterOperator.Gte, Value: "2026-12-02"),
        ], ["respondent"]);
        var named = await ReportDatasetJourney.RunAsync(factory, world.TenantId, query, named: true);
        var labels = named.Rows.Select(row => Assert.IsType<string>(row[0])).ToArray();
        Assert.Equal(3, labels.Length);
        Assert.Contains(first.Email.MaskedDisplayValue, labels);
        Assert.Contains(second.Email.MaskedDisplayValue, labels);
        Assert.DoesNotContain(first.Email.Value, labels);
        Assert.DoesNotContain(second.Email.Value, labels);
        Assert.Contains(FormsTexts.ResourceManager.GetString("RecordExport.Respondent.Unknown", CultureInfo.CurrentUICulture), labels);

        var structured = await ReportDatasetJourney.RunAsync(factory, world.TenantId, query);
        Assert.Equal(new[] { first.UserId, second.UserId }.Order(), structured.Rows.Select(row => row[0]).OfType<Guid>().Order());
        Assert.Single(structured.Rows, row => row[0] is null);
    }

    [Fact]
    public async Task Submission_report_over_mcp_follows_live_record_permissions()
    {
        var world = await SeedAsync("Reporte externo de respuestas");
        using var owner = world.Client;
        using var mcp = FormsTestData.Client(factory);
        await EnableRecordMcpAsync(world.TenantId);

        const string roleName = "Lectura externa para reportes";
        var permissions = new[] { Permissions.Forms.RecordsRead, Permissions.Forms.CatalogsRead };
        using var role = await AccountJourney.PostAsync(owner, "/api/roles",
            new { name = roleName, scope = "Organization", permissions }, Ct);
        Assert.Equal(HttpStatusCode.Created, role.StatusCode);
        var roleId = await role.Content.ReadFromJsonAsync<Guid>(Ct);
        using var integration = await AccountJourney.PostAsync(owner, "/api/organization/integrations",
            new { name = "Reportes externos", expiresInDays = 90, roles = new[] { new { roleId } } }, Ct);
        Assert.Equal(HttpStatusCode.Created, integration.StatusCode);
        var credential = (await integration.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("secret").GetString()!;

        var query = new { name = SubmissionTool, arguments = new { metrics = new[] { new { key = "count" } } } };
        var before = await CallFormMcpAsync(mcp, credential, "tools/list");
        Assert.Contains(before.GetProperty("result").GetProperty("tools").EnumerateArray(), IsSubmissionTool);
        const string current = SubmissionDataset + "_v2";
        var tools = before.GetProperty("result").GetProperty("tools").EnumerateArray()
            .Select(tool => tool.GetProperty("name").GetString()).ToArray();
        Assert.Contains(current, tools);
        Assert.DoesNotContain("my_notices_v1", tools);
        Assert.DoesNotContain("my_approvals_v1", tools);
        Assert.DoesNotContain("my_submissions_v1", tools);
        var states = new { name = current, arguments = new { query.arguments.metrics, groupBy = new[] { new { dimension = "state" } } } };
        var grouped = await CallFormMcpAsync(mcp, credential, "tools/call", states);
        var counts = grouped.GetProperty("result").GetProperty("structuredContent").GetProperty("rows");
        Assert.Equal("5", Assert.Single(counts.EnumerateArray())[1].GetString());
        var report = await CallFormMcpAsync(mcp, credential, "tools/call", query);
        Assert.Equal("5", report.GetProperty("result").GetProperty("structuredContent").GetProperty("rows")[0][0].GetString());

        var rolePath = $"/api/roles/{roleId:D}";
        var version = (await owner.GetFromJsonAsync<JsonElement>(rolePath, Ct)).GetProperty("version").GetUInt32();
        using var updated = await owner.PutAsJsonAsync(rolePath, new
        {
            name = roleName,
            scope = "Organization",
            permissions = new[] { Permissions.Forms.CatalogsRead },
            version,
        }, Ct);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var after = await CallFormMcpAsync(mcp, credential, "tools/list");
        Assert.DoesNotContain(after.GetProperty("result").GetProperty("tools").EnumerateArray(), IsSubmissionTool);
        var blocked = await CallFormMcpAsync(mcp, credential, "tools/call", states);
        Assert.Equal(-32602, blocked.GetProperty("error").GetProperty("code").GetInt32());
        var denied = await CallFormMcpAsync(mcp, credential, "tools/call", query);
        Assert.Equal(-32602, denied.GetProperty("error").GetProperty("code").GetInt32());
    }

    private static bool IsSubmissionTool(JsonElement tool) => tool.GetProperty("name").GetString() == SubmissionTool;

    [Fact]
    public async Task Submission_report_groups_catalog_references_by_the_sealed_option_label()
    {
        var world = await SeedAsync("Reporte de referencias a catálogo");
        using var client = world.Client;
        var region = Guid.NewGuid();
        var catalog = world.Questions[1][2].CatalogId!.Value;
        await ReportDatasetJourney.SeedAsync(factory, world.TenantId, db =>
        {
            const string key = "region";
            const string label = "Región";
            db.Add(FormRecordCatalogField.Create(world.FormId, world.Customer, region, key, label, FormCatalogFieldType.Catalog, 2));
            var member = FormRecord.CreateMember(world.FormId, world.VersionIds[3], 6, $"whatsapp:{Guid.NewGuid():D}", "whatsapp",
                world.OwnerId, [], StartUtc, StartUtc);
            db.Add(member);
            var sealedFields = FormSealedChoiceField.ToJson(
                [new(region, key, label, FormCatalogFieldType.Catalog, JsonSerializer.SerializeToElement("Región histórica"))]);
            db.Add(FormRecordValue.ForChoice(member.Id, world.Customer, FormQuestionType.Choice, 0, Guid.NewGuid(),
                "Cliente de prueba", catalog, choiceFieldsJson: sealedFields));
        });

        var form = new ReportFilter("form", ReportFilterOperator.Eq, Value: $"{world.FormId:D}");
        var field = $"field:{world.Customer:D}:region";
        var group = await ReportDatasetJourney.RunAsync(factory, world.TenantId,
            ReportDatasetJourney.Query(SubmissionDataset, [form], [field]), named: true);
        Assert.Contains(group.Rows, row => Equals(row[0], "Región histórica") && Equals(row[1], 1m));
        Assert.Contains(group.Rows, row => row[0] is null && Equals(row[1], 5m));

        var match = new ReportFilter(field, ReportFilterOperator.In, Values: ["Región histórica"]);
        var query = ReportDatasetJourney.Query(SubmissionDataset, [form, match], [field]);
        var filtered = await ReportDatasetJourney.RunAsync(factory, world.TenantId,
            query, named: true);
        Assert.Equal(new object?[] { "Región histórica", 1m }, Assert.Single(filtered.Rows));
        var withoutNames = await ReportDatasetJourney.RunAsync(factory, world.TenantId, query);
        var row = Assert.Single(withoutNames.Rows);
        Assert.True(Guid.TryParse(Assert.IsType<string>(row[0]), out _));
        Assert.Equal(1m, row[1]);
    }

    [Fact]
    public async Task Submission_report_names_each_choice_from_the_latest_matching_response()
    {
        var world = await SeedAsync("Etiqueta de respuestas filtradas");
        using var client = world.Client;
        await ReportDatasetJourney.SeedAsync(factory, world.TenantId, db =>
        {
            var submittedAtUtc = StartUtc.AddDays(1);
            var member = FormRecord.CreateMember(world.FormId, world.VersionIds[3], 6, $"whatsapp:{Guid.NewGuid():D}", "whatsapp",
                world.OwnerId, [], submittedAtUtc, submittedAtUtc);
            db.Add(member);
            db.Add(FormRecordValue.ForChoice(member.Id, world.State, FormQuestionType.Choice, 0, world.Open, "Pendiente"));
        });

        var form = new ReportFilter("form", ReportFilterOperator.Eq, Value: $"{world.FormId:D}");
        var beforeRename = new ReportFilter("received", ReportFilterOperator.Lt, Value: "2026-12-02");
        var field = $"field:{world.State:D}";
        var all = await ReportDatasetJourney.RunAsync(factory, world.TenantId,
            ReportDatasetJourney.Query(SubmissionDataset, [form], [field]), named: true);
        Assert.Contains(all.Rows, row => Equals(row[0], "Pendiente") && Equals(row[1], 3m));
        var historical = await ReportDatasetJourney.RunAsync(factory, world.TenantId,
            ReportDatasetJourney.Query(SubmissionDataset, [form, beforeRename], [field]), named: true);
        Assert.Contains(historical.Rows, row => Equals(row[0], "Abierto") && Equals(row[1], 2m));
    }

    [Fact]
    public async Task Submission_report_company_membership_expands_only_when_grouped()
    {
        var world = await SeedAsync("Empresas en el reporte");
        using var client = world.Client;
        var first = await OrganizationJourney.CreateCompanyAsync(client, "Empresa uno", Ct);
        var second = await OrganizationJourney.CreateCompanyAsync(client, "Empresa dos", Ct);
        await ReportDatasetJourney.SeedAsync(factory, world.TenantId, db => db.Add(FormRecord.CreateMember(world.FormId,
            world.VersionIds[3], 6, $"whatsapp:{Guid.NewGuid():D}", "whatsapp", world.OwnerId, [first, second], StartUtc, StartUtc)));

        var form = new ReportFilter("form", ReportFilterOperator.Eq, Value: $"{world.FormId:D}");
        var selected = new ReportFilter("company", ReportFilterOperator.In, Values: [$"{first:D}", $"{second:D}"]);
        var total = await ReportDatasetJourney.RunAsync(factory, world.TenantId,
            ReportDatasetJourney.Query(SubmissionDataset, [form, selected], []));
        Assert.Equal(1m, Assert.Single(Assert.Single(total.Rows)));

        var grouped = await ReportDatasetJourney.RunAsync(factory, world.TenantId,
            ReportDatasetJourney.Query(SubmissionDataset, [form, selected], ["company", $"field:{world.Faults:D}"]));
        Assert.Equal(2, grouped.TotalRows);
        Assert.Contains(grouped.Rows, row => Equals(row[0], first) && row[1] is null && Equals(row[2], 1m));
        Assert.Contains(grouped.Rows, row => Equals(row[0], second) && row[1] is null && Equals(row[2], 1m));

        await ReportDatasetJourney.SeedAsync(factory, world.TenantId, db =>
        {
            var record = FormRecord.CreateMember(world.FormId, world.VersionIds[3], 7, $"whatsapp:{Guid.NewGuid():D}",
                "whatsapp", world.OwnerId, [], StartUtc, StartUtc);
            record.ForgetRespondent();
            db.Add(record);
        });
        var respondents = await ReportDatasetJourney.RunAsync(factory, world.TenantId,
            ReportDatasetJourney.Query(SubmissionDataset, [form], [], "count", "respondents"));
        Assert.Equal(new object?[] { 7m, 2m }, Assert.Single(respondents.Rows));
    }

    [Fact]
    public async Task Submission_report_requires_currency_and_counts_empty_items_without_multiplying_responses()
    {
        var data = await SeedLogicAsync("Reporte de montos e ítems");
        using var client = data.World.Client;
        var form = new ReportFilter("form", ReportFilterOperator.Eq, Value: $"{data.World.FormId:D}");
        var metric = $"sum:field:{data.Total:D}";
        var currency = $"currency:field:{data.Total:D}";
        var metrics = new[] { "count", "items", metric };

        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(data.World.TenantId, TenantKind.Business);
        var executor = services.GetRequiredService<IReportExecutor>();
        var mixed = await executor.RunAsync(ReportDatasetJourney.Query(SubmissionDataset, [form], [], metrics), new ReportRun(50), Ct);
        Assert.Equal(ReportQueryErrors.MixedCurrenciesCode, mixed.Error.Code);

        var all = await executor.RunAsync(ReportDatasetJourney.Query(SubmissionDataset, [form], [currency], metrics), new ReportRun(50), Ct);
        Assert.True(all.IsSuccess, all.IsFailure ? all.Error.Code : null);
        Assert.Contains(all.Value.Rows, row => row.SequenceEqual(new object?[] { "ARS", 2m, 5m, 12.5m }));
        Assert.Contains(all.Value.Rows, row => row[0] is null && Equals(row[1], 1m));

        var selected = await executor.RunAsync(ReportDatasetJourney.Query(SubmissionDataset,
            [form, new(currency, ReportFilterOperator.Eq, Value: "ARS"),
                new($"field:{data.Quantity:D}", ReportFilterOperator.Gte, Value: "10"),
                new($"field:{data.ItemText:D}", ReportFilterOperator.Contains, Value: "motor")], [], metrics), new ReportRun(50), Ct);
        Assert.True(selected.IsSuccess, selected.IsFailure ? selected.Error.Code : null);
        Assert.Equal(new object?[] { 1m, 3m, 2.5m }, Assert.Single(selected.Value.Rows));
    }

    [Fact]
    public async Task Submission_report_counts_each_response_once_and_resolves_fields_in_the_published_form()
    {
        var world = await SeedAsync("Reporte de respuestas");
        using var client = world.Client;
        var form = new ReportFilter("form", ReportFilterOperator.Eq, Value: $"{world.FormId:D}");
        var liters = $"field:{world.Liters:D}";
        var quota = $"field:{world.Customer:D}:cupo";
        var totals = await ReportDatasetJourney.RunAsync(factory, world.TenantId,
            ReportDatasetJourney.Query(SubmissionDataset, [form], [], "count", $"sum:{liters}", $"avg:{liters}", $"sum:{quota}"));
        Assert.Equal(new object?[] { 5m, 12.5m, 6.25m, 1730m }, Assert.Single(totals.Rows));

        var faults = $"field:{world.Faults:D}";
        var filtered = await ReportDatasetJourney.RunAsync(factory, world.TenantId,
            ReportDatasetJourney.Query(SubmissionDataset, [form, new(faults, ReportFilterOperator.In, Values: [$"{world.Noise:D}"])], []));
        Assert.Equal(1m, Assert.Single(Assert.Single(filtered.Rows)));

        var grouped = await ReportDatasetJourney.RunAsync(factory, world.TenantId,
            ReportDatasetJourney.Query(SubmissionDataset, [form], [faults]), named: true);
        Assert.Contains(grouped.Rows, row => Equals(row[0], "Ruido") && Equals(row[1], 1m));
        Assert.Contains(grouped.Rows, row => Equals(row[0], "Frío") && Equals(row[1], 1m));
        Assert.Contains(grouped.Rows, row => row[0] is null && Equals(row[1], 4m));

        var historical = await ReportDatasetJourney.RunAsync(factory, world.TenantId,
            ReportDatasetJourney.Query(SubmissionDataset, [form], [$"field:{world.State:D}"]), named: true);
        Assert.Contains(historical.Rows, row => Equals(row[0], "Cerrado") && Equals(row[1], 1m));

        var people = await ReportDatasetJourney.RunAsync(factory, world.TenantId,
            ReportDatasetJourney.Query(SubmissionDataset, [form], ["respondent"]));
        Assert.Equal([world.OwnerId], people.SubjectUserIds);

        var stranger = await SeedAsync("Reporte de otra organización");
        using var otherClient = stranger.Client;
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(stranger.TenantId, TenantKind.Business);
        var executor = services.GetRequiredService<IReportExecutor>();
        var cross = await executor.RunAsync(ReportDatasetJourney.Query(SubmissionDataset, [form], []), new ReportRun(50), Ct);
        Assert.Equal(FormDefinitionErrors.NotFound.Code, cross.Error.Code);
        var crossIn = new ReportFilter("form", ReportFilterOperator.In, Values: [$"{world.FormId:D}", $"{stranger.FormId:D}"]);
        var crossSelection = await executor.RunAsync(ReportDatasetJourney.Query(SubmissionDataset, [crossIn], []), new ReportRun(50), Ct);
        Assert.Equal(FormDefinitionErrors.NotFound.Code, crossSelection.Error.Code);
        var own = crossIn with { Values = [$"{stranger.FormId:D}"] };
        var ownSelection = await executor.RunAsync(ReportDatasetJourney.Query(SubmissionDataset, [own], []), new ReportRun(50), Ct);
        Assert.True(ownSelection.IsSuccess, ownSelection.IsFailure ? ownSelection.Error.Code : null);
        Assert.Equal(new object?[] { 5m }, Assert.Single(ownSelection.Value.Rows));
    }
}
