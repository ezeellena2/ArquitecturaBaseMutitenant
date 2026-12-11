using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormRecordIsolationTests
{
    [Fact]
    public async Task Entry_options_respect_the_sources_own_filters_and_the_writer_rejects_a_nonmatching_option()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Listas según una respuesta");
        using var owner = client;
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas",
            [new FormCatalogFieldInput(null, "m", "habilitada", "Habilitada", FormCatalogFieldType.Text,
                null, false, false, null, null, null, FormCatalogFieldRole.Filter)], [("N", "Norte"), ("S", "Sur")]);
        var suppliers = await FormsTestData.CreateManualAsync(factory, tenantId, "Proveedores",
            [new FormCatalogFieldInput(null, "z", "zona", "Zona", FormCatalogFieldType.Catalog,
                zones.Id, false, false, null, null, null, FormCatalogFieldRole.Filter)], [("PN", "Norte SA"), ("PS", "Sur SA")]);
        var carriers = await FormsTestData.CreateManualAsync(factory, tenantId, "Transportes",
            [new FormCatalogFieldInput(null, "p", "proveedor", "Proveedor", FormCatalogFieldType.Catalog,
                suppliers.Id, false, false, null, null, null, FormCatalogFieldRole.Filter)], [("TN", "Transporte Norte"), ("TS", "Transporte Sur")]);
        var (north, south, northSupplier, southSupplier) = await SeedDependentOptionsAsync(tenantId, zones.Id, suppliers.Id, carriers.Id);
        var sourceAlias = Guid.NewGuid();
        var supplierAlias = Guid.NewGuid();
        var (formId, versionId, questions) = await CreateAndActivateFormAsync(owner, tenantId, ownerId, "Compra", "COM",
            FormAudience.Employees,
            [
                new { type = "Choice", label = "Zona", required = true, catalogId = zones.Id, clientFieldId = sourceAlias,
                    recipientFilters = new[] { new { fieldId = zones.Fields[0].Id, mode = "fixed", value = "Disponible" } } },
                new { type = "Choice", label = "Proveedor", required = true, catalogId = suppliers.Id, clientFieldId = supplierAlias,
                    recipientFilters = new[] { new { fieldId = suppliers.Fields[0].Id, mode = "answer", sourceFieldId = sourceAlias } } },
                new { type = "Choice", label = "Transporte", required = false, catalogId = carriers.Id,
                    recipientFilters = new[] { new { fieldId = carriers.Fields[0].Id, mode = "answer", sourceFieldId = supplierAlias } } },
            ]);
        var source = questions[0].GetProperty("fieldId").GetGuid();
        var dependent = questions[1].GetProperty("fieldId").GetGuid();
        using var respondent = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.RecordsCreate);
        var entry = $"{FormsTestData.Forms}/{formId:D}/entry";
        var options = $"{entry}/questions/{dependent:D}/options";

        var version = await respondent.GetFromJsonAsync<JsonElement>(entry, Ct);
        Assert.Equal(source, version.GetProperty("questions")[1].GetProperty("dependsOnFieldId").GetGuid());
        var waiting = await respondent.GetFromJsonAsync<JsonElement>(options, Ct);
        Assert.Empty(waiting.GetProperty("items").EnumerateArray());
        var eligible = await respondent.GetFromJsonAsync<JsonElement>($"{options}?dependsOn={north:D}", Ct);
        Assert.Equal(northSupplier, Assert.Single(eligible.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        using var forbidden = await respondent.GetAsync($"{options}?dependsOn={south:D}", Ct);
        Assert.Equal(HttpStatusCode.Conflict, forbidden.StatusCode);

        var carrierOptions = $"{entry}/questions/{questions[2].GetProperty("fieldId").GetGuid():D}/options";
        var carriersPage = await respondent.GetFromJsonAsync<JsonElement>($"{carrierOptions}?dependsOn={northSupplier:D}", Ct);
        Assert.Equal("Transporte Norte", Assert.Single(carriersPage.GetProperty("items").EnumerateArray()).GetProperty("text").GetString());
        using var blockedThroughChain = await respondent.GetAsync($"{carrierOptions}?dependsOn={southSupplier:D}", Ct);
        Assert.Equal(HttpStatusCode.Conflict, blockedThroughChain.StatusCode);

        var now = TimeProvider.System.GetUtcNow().UtcDateTime;
        var capture = new StructuredRecordCapture("prueba web", formId, versionId, StructuredRecipient.Member(ownerId), now,
            [new(source, Choices: [new(north, "Norte")]), new(dependent, Choices: [new(southSupplier, "Sur SA")])]);
        var rejected = await WriteWebInScopeAsync(tenantId, capture, Guid.NewGuid(), now);
        Assert.Equal(FormRecordErrors.OptionWithdrawnCode, rejected.Error.Code);
        var accepted = await WriteWebInScopeAsync(tenantId, capture with
        {
            Values = [capture.Values[0], new(dependent, Choices: [new(northSupplier, "Norte SA")])],
        }, Guid.NewGuid(), now);
        Assert.Equal(1, accepted.Value.Snapshot.Number);
    }

    private async Task<(Guid North, Guid South, Guid NorthSupplier, Guid SouthSupplier)> SeedDependentOptionsAsync(
        Guid tenantId, Guid zonesId, Guid suppliersId, Guid carriersId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var seeded = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var rows = await db.Set<FormCatalogItem>()
                .Where(item => item.CatalogId == zonesId || item.CatalogId == suppliersId || item.CatalogId == carriersId)
                .ToDictionaryAsync(item => item.Code!, ct);
            rows["N"].ReplaceFieldValues(new Dictionary<string, JsonElement?> { ["habilitada"] = JsonSerializer.SerializeToElement("Disponible") });
            rows["S"].ReplaceFieldValues(new Dictionary<string, JsonElement?> { ["habilitada"] = JsonSerializer.SerializeToElement("Privada") });
            rows["PN"].ReplaceFieldValues(new Dictionary<string, JsonElement?> { ["zona"] = JsonSerializer.SerializeToElement(rows["N"].Id) });
            rows["PS"].ReplaceFieldValues(new Dictionary<string, JsonElement?> { ["zona"] = JsonSerializer.SerializeToElement(rows["S"].Id) });
            rows["TN"].ReplaceFieldValues(new Dictionary<string, JsonElement?> { ["proveedor"] = JsonSerializer.SerializeToElement(rows["PN"].Id) });
            rows["TS"].ReplaceFieldValues(new Dictionary<string, JsonElement?> { ["proveedor"] = JsonSerializer.SerializeToElement(rows["PS"].Id) });
            return Result.Success((rows["N"].Id, rows["S"].Id, rows["PN"].Id, rows["PS"].Id));
        }, CommitPolicy.OnSuccess, Ct);
        return seeded.Value;
    }

    [Fact]
    public async Task Entry_reads_the_sealed_version_with_records_create_and_refuses_a_deactivated_form()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Lee la versión para cargar");
        using var ownedClient = client;
        var catalog = await FormsTestData.CreateManualAsync(factory, tenantId, "Lugares", ("N", "Norte"));
        var (formId, versionId, questions) = await CreateAndActivateFormAsync(client, tenantId, ownerId,
            "Visita técnica", "ENT", FormAudience.Employees,
            [new { type = "ShortText", label = "Nota", required = true }, new { type = "Choice", label = "Lugar", required = true, catalogId = catalog.Id }]);
        using var respondent = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.RecordsCreate);
        var route = $"{FormsTestData.Forms}/{formId}/entry";

        var version = await respondent.GetFromJsonAsync<JsonElement>(route, Ct);
        Assert.Equal(versionId, version.GetProperty("versionId").GetGuid());
        Assert.Equal("Visita técnica", version.GetProperty("name").GetString());
        var question = version.GetProperty("questions")[0];
        Assert.Equal(questions[0].GetProperty("fieldId").GetGuid(), question.GetProperty("fieldId").GetGuid());
        Assert.Equal("Nota", question.GetProperty("label").GetString());
        var choice = version.GetProperty("questions")[1];
        var option = choice.GetProperty("options").GetProperty("single");
        Assert.Equal("Norte", option.GetProperty("text").GetString());
        var page = await respondent.GetFromJsonAsync<JsonElement>($"{route}/questions/{choice.GetProperty("fieldId").GetGuid()}/options", Ct);
        Assert.Equal(50, page.GetProperty("pageSize").GetInt32());
        Assert.Equal(option.GetRawText(), Assert.Single(page.GetProperty("items").EnumerateArray()).GetRawText());

        using var noQuestion = await respondent.GetAsync($"{route}/questions/{Guid.NewGuid()}/options", Ct);
        Assert.Equal(HttpStatusCode.NotFound, noQuestion.StatusCode);
        using var deactivated = await client.PostAsync($"{FormsTestData.Forms}/{formId}/deactivation", content: null, Ct);
        deactivated.EnsureSuccessStatusCode();
        using var blocked = await respondent.GetAsync(route, Ct);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
    }

    [Fact]
    public async Task Web_capture_shares_the_sequence_seals_companies_and_uses_server_time_and_a_key_scoped_to_the_member()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Carga desde la web");
        using var ownedClient = client;
        using var secondClient = FormsTestData.Client(factory);
        var second = await AccountJourney.RegisterAsync(factory, secondClient, Ct);
        var secondMember = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, second.UserId, Ct);
        await FormsTestData.GrantAsync(factory, tenantId, secondMember, Permissions.Forms.RecordsCreate);
        var companyId = await OrganizationJourney.CreateCompanyAsync(client, "Estancia Vieja", Ct);
        var (formId, versionId, questions) = await CreateAndActivateFormAsync(client, tenantId, ownerId,
            "Visita técnica", "VST", FormAudience.Both, [new { type = "ShortText", label = "Nota", required = true }]);
        var field = questions[0].GetProperty("fieldId").GetGuid();
        var receivedUtc = new DateTime(2026, 12, 3, 19, 0, 0, DateTimeKind.Utc);
        var issuedUtc = receivedUtc.AddDays(1);
        var idempotencyKey = Guid.CreateVersion7();
        var capture = new StructuredRecordCapture($"whatsapp:{Guid.CreateVersion7():D}", formId, versionId,
            StructuredRecipient.Member(ownerId), receivedUtc, [new StructuredCapturedValue(field, Text: "Revisado")]);

        var external = await CaptureInScopeAsync(tenantId, capture);
        Assert.Equal(1, external.Value.Number);

        var first = await WriteWebInScopeAsync(tenantId, capture, idempotencyKey, issuedUtc);
        Assert.True(first.IsSuccess, first.IsFailure ? first.Error.Code : null);
        var retry = await WriteWebInScopeAsync(tenantId, capture, idempotencyKey, issuedUtc.AddHours(1));
        Assert.Equal(first.Value.Snapshot.RecordId, retry.Value.Snapshot.RecordId);
        var byAnotherMember = await WriteWebInScopeAsync(tenantId, capture with { Respondent = StructuredRecipient.Member(second.UserId) },
            idempotencyKey, issuedUtc);
        Assert.NotEqual(first.Value.Snapshot.RecordId, byAnotherMember.Value.Snapshot.RecordId);
        var unauthorized = await WriteWebInScopeAsync(tenantId, capture with { Respondent = StructuredRecipient.Member(Guid.NewGuid()) },
            idempotencyKey, issuedUtc);
        Assert.Equal(FormRecordErrors.NotAllowedCode, unauthorized.Error.Code);

        using var deactivated = await client.PostAsync($"{FormsTestData.Forms}/{formId}/deactivation", content: null, Ct);
        deactivated.EnsureSuccessStatusCode();
        var closed = await WriteWebInScopeAsync(tenantId, capture, Guid.CreateVersion7(), issuedUtc);
        Assert.Equal(FormEntryErrors.Deactivated.Code, closed.Error.Code);
        var prior = await WriteWebInScopeAsync(tenantId, capture, idempotencyKey, issuedUtc.AddHours(2));
        Assert.Equal(first.Value.Snapshot.RecordId, prior.Value.Snapshot.RecordId);
        var historical = await CaptureInScopeAsync(tenantId, capture with { SourceKey = $"whatsapp:{Guid.CreateVersion7():D}" });
        Assert.Equal(4, historical.Value.Number);

        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var stored = await db.Set<FormRecord>().AsNoTracking().Where(record => record.DefinitionId == formId)
            .OrderBy(record => record.Number).ToArrayAsync(Ct);
        Assert.Collection(stored,
            whatsApp => Assert.Equal((1, "whatsapp", receivedUtc), (whatsApp.Number, whatsApp.Channel, whatsApp.SubmittedAtUtc)),
            web =>
            {
                Assert.Equal((2, "web", issuedUtc), (web.Number, web.Channel, web.SubmittedAtUtc));
                Assert.Equal($"web:{ownerId:N}:{idempotencyKey:N}", web.SourceKey);
                Assert.Equal(ownerId, web.RespondentUserId);
                Assert.Contains(companyId, web.RespondentCompanyIds);
            },
            other => Assert.Equal((3, $"web:{second.UserId:N}:{idempotencyKey:N}", second.UserId),
                (other.Number, other.SourceKey, other.RespondentUserId!.Value)),
            whatsApp => Assert.Equal((4, "whatsapp", receivedUtc), (whatsApp.Number, whatsApp.Channel, whatsApp.SubmittedAtUtc)));
    }

    private async Task<Result<FormRecordWriteOutcome>> WriteWebInScopeAsync(Guid tenantId, StructuredRecordCapture capture,
        Guid key, DateTime nowUtc)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        var writer = scope.ServiceProvider.GetRequiredService<FormRecordWriter>();
        return await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(
            ct => writer.WriteAsync(new FormRecordWriteRequest(capture, key), nowUtc, ct), CommitPolicy.OnSuccess, Ct);
    }
}
