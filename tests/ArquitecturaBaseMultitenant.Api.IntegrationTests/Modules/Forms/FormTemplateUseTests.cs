using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Idempotency;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

[Collection(ApiTestGroup.Name)]
public sealed class FormTemplateUseTests(ApiFactory factory)
{
    private const string ProposalPath = FormsTestData.Forms + "/templates/{id}/use-proposal";
    private const string UsePath = FormsTestData.Forms + "/templates/{id}/use";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public Task Copy_seals_once_per_organization_maps_its_own_catalog_options_preserves_history_and_allows_empty_rules() =>
        VerifyCopyAsync(null);

    [Fact]
    public async Task Replay_after_losing_the_transport_receipt_reuses_the_same_copy_without_buffering_its_detail()
    {
        var (client, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Organización con copia recuperable");
        using var owner = client;
        var (templateId, _) = await SeedPublishedTemplateAsync(factory);
        var template = $"{FormsTestData.Forms}/templates/{templateId:D}";
        var key = Guid.NewGuid();
        using var created = await UseAsync(owner, template, null, key);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var original = await ReadAsync(created);
        var originalId = original.GetProperty("id").GetGuid();
        // Sin prefijo pedido, el sugerido por la plantilla, como lo propone la pantalla, y no uno armado con el nombre.
        Assert.Equal("LBR", original.GetProperty("prefix").GetString());

        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var receipt = await db.Set<IdempotencyKey>().AsNoTracking().SingleAsync(row => row.TenantId == tenantId && row.Key == key, Ct);
        await services.GetRequiredService<IIdempotencyStore>().ReleaseAsync(receipt.Id, Ct);

        using var retried = await UseAsync(owner, template, null, key);
        Assert.Equal(HttpStatusCode.Created, retried.StatusCode);
        Assert.Equal(originalId, (await ReadAsync(retried)).GetProperty("id").GetGuid());
        Assert.Equal(created.Headers.Location, retried.Headers.Location);
        Assert.Equal("true", Assert.Single(retried.Headers.GetValues("Idempotent-Replayed")));
        Assert.Null(receipt.ResponseBody);
        Assert.Equal(originalId, receipt.ReferenceId);

        using var changed = await UseAsync(owner, template, null, key, name: "Otra copia");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, changed.StatusCode);
        Assert.Equal("Request.IdempotencyKeyReused", (await ReadAsync(changed)).GetProperty("code").GetString());

        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        Assert.Equal(1, await db.Set<FormDefinition>().CountAsync(row => row.SourceTemplateId == templateId, Ct));
        Assert.Equal(originalId, await db.DurableIdempotencyBindings.AsNoTracking().Where(row => row.Key == key)
            .Select(row => row.TargetId).SingleAsync(Ct));
    }

    internal async Task VerifyCopyAsync(ContractExampleRecorder? recorder)
    {
        var (first, ownTenantId, _) = await FormsTestData.BusinessAsync(factory, "Primera organización de biblioteca");
        using var own = first;
        var (second, otherTenantId, _) = await FormsTestData.BusinessAsync(factory, "Segunda organización de biblioteca");
        using var other = second;
        using var limited = await FormsTestData.MemberAsync(factory, ownTenantId, Permissions.Forms.Manage);
        var (templateId, fieldId) = await SeedPublishedTemplateAsync(factory);
        var template = $"{FormsTestData.Forms}/templates/{templateId:D}";
        using var proposed = await own.GetAsync(template + "/use-proposal", Ct);
        Assert.Equal(HttpStatusCode.OK, proposed.StatusCode);
        var proposal = await RecordAsync("Biblioteca propone nombre y prefijo", "GET", ProposalPath, proposed);
        Assert.Equal("LBR", proposal.GetProperty("prefix").GetString());

        using var forbidden = await UseAsync(limited, template, "LBR", Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        var denied = await RecordAsync("Copiar plantilla con catálogo requiere permiso adicional", "POST", UsePath, forbidden);
        Assert.Equal("Forms.Template.CatalogPermissionRequired", denied.GetProperty("code").GetString());

        using var invalidName = await UseAsync(own, template, "LBR", Guid.NewGuid(), name: "");
        Assert.Equal(HttpStatusCode.BadRequest, invalidName.StatusCode);
        Assert.Equal("Validation.Failed", (await RecordAsync("Nombre de la copia obligatorio", "POST", UsePath, invalidName))
            .GetProperty("code").GetString());
        using var invalidPrefix = await UseAsync(own, template, "12", Guid.NewGuid());
        Assert.Equal(HttpStatusCode.BadRequest, invalidPrefix.StatusCode);
        Assert.Equal(FormDefinitionErrors.PrefixInvalid.Code,
            (await RecordAsync("Prefijo de la copia inválido", "POST", UsePath, invalidPrefix)).GetProperty("code").GetString());

        var key = Guid.NewGuid();
        using var firstCopy = await UseAsync(own, template, "LBR", key);
        Assert.Equal(HttpStatusCode.Created, firstCopy.StatusCode);
        var native = await RecordAsync("Crear borrador desde una plantilla", "POST", UsePath, firstCopy);
        var formId = native.GetProperty("id").GetGuid();
        Assert.EndsWith($"/{formId:D}", firstCopy.Headers.Location?.ToString(), StringComparison.Ordinal);
        Assert.Equal(fieldId, Assert.Single(native.GetProperty("questions").EnumerateArray()).GetProperty("fieldId").GetGuid());
        using var replay = await UseAsync(own, template, "LBR", key);
        Assert.Equal(firstCopy.StatusCode, replay.StatusCode);
        Assert.Equal(formId, (await ReadAsync(replay)).GetProperty("id").GetGuid());
        using var taken = await UseAsync(own, template, "LBR", Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);
        Assert.Equal(FormDefinitionErrors.PrefixTaken.Code,
            (await RecordAsync("Prefijo de la copia reservado", "POST", UsePath, taken)).GetProperty("code").GetString());

        var copies = await Task.WhenAll(UseAsync(own, template, "LB2", Guid.NewGuid()),
            UseAsync(other, template, "LBR", Guid.NewGuid()));
        using var ownAgain = copies[0];
        using var external = copies[1];
        Assert.Equal(HttpStatusCode.Created, ownAgain.StatusCode);
        Assert.Equal(HttpStatusCode.Created, external.StatusCode);
        var externalId = (await ReadAsync(external)).GetProperty("id").GetGuid();
        var ownOption = await ReadSuggestedOptionAsync(own, formId, fieldId);
        var otherOption = await ReadSuggestedOptionAsync(other, externalId, fieldId);
        Assert.NotEqual(ownOption, otherOption);

        var design = await own.GetFromJsonAsync<JsonElement>($"{FormsTestData.Forms}/{formId:D}/pdf-design", Ct);
        Assert.Equal(1, design.GetProperty("revision").GetInt32());
        Assert.Equal("Comprobante de visita", design.GetProperty("design").GetProperty("name").GetString());
        await RetireTemplateAsync(templateId);
        Assert.Equal(ownOption, await ReadSuggestedOptionAsync(own, formId, fieldId));
        using var retired = await UseAsync(other, template, "LB2", Guid.NewGuid());
        Assert.Equal(HttpStatusCode.NotFound, retired.StatusCode);
        Assert.Equal(FormTemplateErrors.NotFound.Code,
            (await RecordAsync("Intentar copiar una plantilla retirada", "POST", UsePath, retired)).GetProperty("code").GetString());
        using var missingProposal = await other.GetAsync(template + "/use-proposal", Ct);
        Assert.Equal(HttpStatusCode.NotFound, missingProposal.StatusCode);
        Assert.Equal(FormTemplateErrors.NotFound.Code,
            (await RecordAsync("No se propone una plantilla retirada", "GET", ProposalPath, missingProposal)).GetProperty("code").GetString());
        var rules = $"{FormsTestData.Forms}/{formId:D}/rules";
        using var emptied = await own.PutAsJsonAsync(rules, new { revision = 0, rules = Array.Empty<object>() }, Ct);
        Assert.Equal(HttpStatusCode.OK, emptied.StatusCode);
        Assert.Equal(1, (await ReadAsync(emptied)).GetProperty("revision").GetInt32());
        var configured = await own.GetFromJsonAsync<JsonElement>(rules, Ct);
        Assert.False(configured.TryGetProperty("suggestedRules", out var suggestions) && suggestions.ValueKind != JsonValueKind.Null);
        var formRoute = $"{FormsTestData.Forms}/{formId:D}";
        var latest = await own.GetFromJsonAsync<JsonElement>(formRoute, Ct);
        var currentVersion = latest.GetProperty("version").GetUInt32();
        using var removed = await own.DeleteAsync($"{formRoute}?version={currentVersion}", Ct);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        using var replayAfterDeletion = await UseAsync(own, template, "LBR", key);
        Assert.Equal(HttpStatusCode.NotFound, replayAfterDeletion.StatusCode);
        Assert.Equal(FormDefinitionErrors.NotFound.Code,
            (await RecordAsync("Repetir la copia después de borrar el borrador", "POST", UsePath, replayAfterDeletion))
            .GetProperty("code").GetString());

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(2, await db.Set<FormTemplateUsage>().Where(row => row.TemplateId == templateId).Select(row => row.UsedByCount).SingleAsync(Ct));
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(otherTenantId);
        Assert.Equal(1, await db.Set<FormDefinition>().CountAsync(row => row.SourceTemplateId == templateId, Ct));

        Task<JsonElement> RecordAsync(string name, string method, string path, HttpResponseMessage response) =>
            recorder is null ? ReadAsync(response) : recorder.RecordAsync(name, method, path, response, Ct);
    }

    private static async Task<Guid> ReadSuggestedOptionAsync(HttpClient client, Guid formId, Guid fieldId)
    {
        var result = await client.GetFromJsonAsync<JsonElement>($"{FormsTestData.Forms}/{formId:D}/rules", Ct);
        var rule = Assert.Single(result.GetProperty("suggestedRules").EnumerateArray());
        var condition = Assert.Single(rule.GetProperty("conditions").EnumerateArray());
        Assert.Equal(fieldId, condition.GetProperty("fieldId").GetGuid());
        var option = Guid.Parse(Assert.Single(condition.GetProperty("values").EnumerateArray()).GetString()!);
        var selected = Assert.Single(result.GetProperty("selectedOptions").GetProperty("questionOptions").EnumerateArray());
        Assert.Equal(option, selected.GetProperty("id").GetGuid());
        Assert.Equal("Primera opción", selected.GetProperty("label").GetString());
        Assert.True(selected.GetProperty("available").GetBoolean());
        var action = Assert.Single(rule.GetProperty("actions").EnumerateArray());
        Assert.Equal("Supervisor", action.GetProperty("roleHint").GetString());
        Assert.False(action.TryGetProperty("roleId", out _));
        return option;
    }

    internal static async Task<(Guid TemplateId, Guid FieldId)> SeedPublishedTemplateAsync(ApiFactory factory,
        string categoryName = "Copias de biblioteca", string templateName = "Visita para copiar")
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var position = await db.Set<FormTemplateCategory>().MaxAsync(category => (int?)category.Position, Ct) ?? 0;
        var category = FormTemplateCategory.Create(categoryName, position + 1).Value;
        var template = FormTemplate.Create(templateName, category.Id).Value;
        var field = Guid.CreateVersion7();
        var catalog = Guid.CreateVersion7();
        var draft = new FormTemplateDraft(template.Name, null, "LBR", "Enviar", FormAudience.Employees,
            [new(field, FormQuestionType.Choice, "Tipo de visita", false, CatalogRef: catalog)], [],
            [new(catalog, "Tipos de visita", FormCatalogSource.Manual, FormCatalogValueType.Text, [], [new("UNO", "Primera opción")])],
            [new(FormRuleEvent.Received, [new(field, "in", ["UNO"], catalog)], [new(FormRuleActionKind.RequestApproval, "Supervisor")])],
            new("Comprobante de visita", FormPdfStyle.Classic, true, [], false, false, [], null));
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        Assert.True(template.SaveDraft(draft.ToPackage(), category.Id, null, now).IsSuccess);
        var version = template.Publish(null, "Publicar caso de copia", Guid.CreateVersion7(), now).Value.VersionToAdd!;
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            db.AddRange(category, template, version);
            db.SecurityEvents.Add(SecurityEvent.ForPlatformSettings(AuditActorKind.System, Guid.Empty, "Preparar copia", now));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        return (template.Id, field);
    }

    private async Task RetireTemplateAsync(Guid templateId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var template = await db.Set<FormTemplate>().SingleAsync(row => row.Id == templateId, ct);
            var retired = template.Retire("Retirar caso de copia", Guid.CreateVersion7(), now);
            if (retired.IsSuccess)
                db.SecurityEvents.Add(SecurityEvent.ForPlatformSettings(AuditActorKind.System, Guid.Empty, "Retirar plantilla", now));
            return retired;
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
    }

    private static async Task<HttpResponseMessage> UseAsync(HttpClient client, string template, string? prefix, Guid key,
        string name = "Mi visita")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, template + "/use")
        {
            Content = JsonContent.Create(new { name, prefix }),
        };
        request.Headers.Add("Idempotency-Key", key.ToString("D"));
        return await client.SendAsync(request, Ct);
    }

    private static Task<JsonElement> ReadAsync(HttpResponseMessage response) => response.Content.ReadFromJsonAsync<JsonElement>(Ct);
}
