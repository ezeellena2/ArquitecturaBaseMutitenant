using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormsContractExamplesTests
{
    private const string Suggestions = FormsTestData.Forms + "/{id}/suggestions";
    private const string MissingTopics = FormsTestData.Forms + "/missing";
    private const string RuleProposals = FormsTestData.Forms + "/{id}/rules/proposals";
    private const string Validation = "Validation.Failed";
    private const string BadBinding = "Request.Invalid";
    private const string Concurrency = "General.ConcurrencyConflict";

    private readonly ContractExampleRecorder _assistantExamples = new("forms-e23-fragment.json");

    private async Task RecordAssistantExamplesAsync()
    {
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IStructuredRuleDrafter>();
            services.AddScoped<IStructuredRuleDrafter, ExampleRuleDrafter>();
        }));
        var (session, tenant, owner) = await FormsTestData.BusinessAsync(factory, host, "Ejemplos de sugerencias");
        using var browser = session;
        using (var profile = await browser.GetFromJsonAsync<JsonDocument>("/api/me", Ct))
            if (profile!.RootElement.GetProperty("displayName").GetString() is { Length: > 0 } ownerName)
                _assistantExamples.Replace(ownerName, "Laura Ríos");

        var nowUtc = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        await SeedMissingTopicAsync(tenant, nowUtc);
        await RecordMissingTopicsAsync(browser);
        var fields = await CreateSuggestionSourceAsync(browser, tenant, owner, nowUtc);
        var destination = await FormsTestData.SeedPublishedFormAsync(factory, tenant, owner, "Reparación", "REP", 0, nowUtc);
        await RecordSuggestionsAsync(browser, fields, (destination.FormId, destination.FieldId));
        await RecordRuleProposalsAsync(host, browser, tenant, fields.FormId);
    }

    private async Task SeedMissingTopicAsync(Guid tenantId, DateTime nowUtc)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ITenantFeatureRepository>().Add(
                TenantFeature.Create(tenantId, "assistant", true, TenantFeatureSource.Manual, null).Value);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System,
                Guid.Empty, tenantId, "Ejemplo de formularios", nowUtc));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var topic = new FormMissingTopic("Control de motor", "Preguntaron cómo registrar un control de motor.", nowUtc);
            topic.RecordQuestion(addsPerson: true, nowUtc);
            services.GetRequiredService<ApplicationDbContext>().Set<FormMissingTopic>().Add(topic);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
    }

    private async Task RecordMissingTopicsAsync(HttpClient browser)
    {
        var pending = await ExampleAsync(browser, "Temas que necesitan formulario", HttpMethod.Get, MissingTopics, MissingTopics);
        var first = Assert.Single(pending.GetProperty("items").EnumerateArray());
        var id = first.GetProperty("id").GetGuid();
        var initial = first.GetProperty("version").GetUInt32();
        await ExampleAsync(browser, "Paginado inválido de temas sin formulario", HttpMethod.Get, MissingTopics, MissingTopics + "?pageSize=3",
            status: HttpStatusCode.BadRequest, code: Validation);
        var counts = MissingTopics + "/filter-counts";
        await ExampleAsync(browser, "Conteos de temas sin formulario", HttpMethod.Get, counts, counts);
        await ExampleAsync(browser, "Búsqueda demasiado larga de temas sin formulario", HttpMethod.Get, counts,
            counts + "?search=" + new string('x', 101), status: HttpStatusCode.BadRequest, code: Validation);

        var version = initial;
        foreach (var (operation, label) in new[] { ("review", "revisar"), ("dismiss", "descartar") })
        {
            var path = MissingTopics + "/{id}/" + operation;
            var url = $"{MissingTopics}/{id:D}/{operation}";
            await ExampleAsync(browser, "Tema inexistente al " + label, HttpMethod.Post, path,
                $"{MissingTopics}/{Guid.NewGuid():D}/{operation}", new { version }, HttpStatusCode.NotFound, "Forms.MissingTopic.NotFound");
            await ExampleAsync(browser, "Tipo de versión inválido al " + label, HttpMethod.Post, path,
                url, new { version = "anterior" }, HttpStatusCode.BadRequest, BadBinding);
            var saved = await ExampleAsync(browser, "Cambio guardado al " + label, HttpMethod.Post, path, url, new { version });
            await ExampleAsync(browser, "Versión anterior al " + label, HttpMethod.Post, path, url, new { version }, HttpStatusCode.Conflict, Concurrency);
            version = saved.GetProperty("version").GetUInt32();
        }
    }

    private async Task<(Guid FormId, Guid Text, Guid Catalog)> CreateSuggestionSourceAsync(HttpClient browser, Guid tenantId, Guid owner,
        DateTime publishedAtUtc)
    {
        var catalog = await FormsTestData.CreateManualAsync(factory, tenantId, "Resultados del control", ("N", "Normal"));
        using var response = await AccountJourney.PostAsync(browser, FormsTestData.Forms, new
        {
            name = "Diagnóstico",
            prefix = "DIA",
            audience = "Both",
            submitLabel = "Enviar",
            questions = new object[]
            {
                new { type = "ShortText", label = "Motor", maxLength = 80, required = false },
                new { type = "Choice", label = "Resultado", catalogId = catalog.Id, required = false },
            },
        }, Ct);
        var form = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.True(response.StatusCode == HttpStatusCode.Created, form.ToString());
        var id = form.GetProperty("id").GetGuid();
        await FormsTestData.PublishWithRecordsAsync(factory, tenantId, id, owner, 0, publishedAtUtc, (_, _) => []);
        return (id, form.GetProperty("questions")[0].GetProperty("fieldId").GetGuid(),
            form.GetProperty("questions")[1].GetProperty("fieldId").GetGuid());
    }

    private async Task RecordSuggestionsAsync(HttpClient browser, (Guid FormId, Guid Text, Guid Catalog) source, (Guid Id, Guid Field) target)
    {
        var actual = $"{FormsTestData.Forms}/{source.FormId:D}/suggestions";
        var absent = $"{FormsTestData.Forms}/{Guid.NewGuid():D}/suggestions";
        var questions = $"/options/forms/{target.Id:D}/questions";
        var catalog = $"/options/questions/{source.Catalog:D}/options";
        var edge = new
        {
            id = Guid.NewGuid(),
            destinationId = target.Id,
            mode = "Always",
            conditions = new[] { new { fieldId = source.Text, @operator = "contains", values = new[] { "motor" } } },
            mappings = new[] { new { fromFieldId = source.Text, toFieldId = target.Field } },
        };
        var write = new { revision = 0, suggestions = new[] { edge } };
        await ExampleAsync(browser, "Guardar una sugerencia entre formularios", HttpMethod.Put, Suggestions, actual, write);
        await ExampleAsync(browser, "La revisión de sugerencias cambió", HttpMethod.Put, Suggestions, actual, write, HttpStatusCode.Conflict, Concurrency);
        await ExampleAsync(browser, "Guardar sugerencias de un formulario inexistente", HttpMethod.Put, Suggestions, absent, write,
            HttpStatusCode.NotFound, FormDefinitionErrors.NotFound.Code);
        await ExampleAsync(browser, "La revisión de sugerencias no es un número", HttpMethod.Put, Suggestions, actual,
            new { revision = "anterior", suggestions = new[] { edge } }, HttpStatusCode.BadRequest, BadBinding);
        await ExampleAsync(browser, "Falta la lista de sugerencias", HttpMethod.Put, Suggestions, actual,
            new { revision = 1 }, HttpStatusCode.BadRequest, FormSuggestionErrors.Invalid.Code, "suggestions");

        foreach (var (suffix, instance) in new[]
        {
            ("", ""), ("/revisions", "/revisions"), ("/revisions/{revision}", "/revisions/1"), ("/options/forms", "/options/forms"),
            ("/options/forms/{destinationId}/questions", questions), ("/options/questions/{fieldId}/options", catalog),
        })
        {
            await ExampleAsync(browser, "Leer sugerencias " + suffix, HttpMethod.Get, Suggestions + suffix, actual + instance);
            await ExampleAsync(browser, "Formulario de sugerencias inexistente " + suffix, HttpMethod.Get, Suggestions + suffix, absent + instance,
                status: HttpStatusCode.NotFound, code: FormDefinitionErrors.NotFound.Code);
        }

        foreach (var (suffix, instance) in new[] { ("/revisions", "/revisions"), ("/options/forms", "/options/forms"),
            ("/options/questions/{fieldId}/options", catalog) })
            await ExampleAsync(browser, "Paginado inválido de sugerencias " + suffix, HttpMethod.Get, Suggestions + suffix,
                actual + instance + "?pageSize=3", status: HttpStatusCode.BadRequest, code: Validation);

        await ExampleAsync(browser, "Revisión de sugerencias inexistente", HttpMethod.Get, Suggestions + "/revisions/{revision}", actual + "/revisions/99",
            status: HttpStatusCode.NotFound, code: "Forms.Suggestions.RevisionNotFound");
        await ExampleAsync(browser, "La pregunta no tiene opciones de catálogo", HttpMethod.Get, Suggestions + "/options/questions/{fieldId}/options",
            actual + $"/options/questions/{source.Text:D}/options", status: HttpStatusCode.NotFound, code: FormRuleErrors.QuestionNotFound.Code);
    }

    private async Task RecordRuleProposalsAsync(WebApplicationFactory<Program> host, HttpClient browser, Guid tenant, Guid formId)
    {
        var actual = $"{FormsTestData.Forms}/{formId:D}/rules/proposals";
        await ExampleAsync(browser, "Armar una regla desde un texto", HttpMethod.Post, RuleProposals, actual, new { text = "Creá el PDF al recibir la respuesta" });
        await ExampleAsync(browser, "El texto de la regla no tiene contenido", HttpMethod.Post, RuleProposals, actual, new { text = " " },
            HttpStatusCode.BadRequest, FormRuleErrors.Invalid.Code, "text");
        await ExampleAsync(browser, "El texto de la regla no es texto", HttpMethod.Post, RuleProposals, actual, new { text = 25 },
            HttpStatusCode.BadRequest, BadBinding);
        await ExampleAsync(browser, "El modelo propone una regla incompleta", HttpMethod.Post, RuleProposals, actual, new { text = "Regla incompleta" },
            HttpStatusCode.BadRequest, FormRuleErrors.Invalid.Code);
        await ExampleAsync(browser, "La opción propuesta no existe", HttpMethod.Post, RuleProposals, actual, new { text = "Opción retirada" },
            HttpStatusCode.BadRequest, FormRuleErrors.OptionUnavailable.Code);
        await ExampleAsync(browser, "Proponer en un formulario ajeno o inexistente", HttpMethod.Post, RuleProposals,
            $"{FormsTestData.Forms}/{Guid.NewGuid():D}/rules/proposals", new { text = "Creá un PDF" },
            HttpStatusCode.NotFound, FormDefinitionErrors.NotFound.Code);

        using var editor = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var member = await AccountJourney.RegisterAsync(host, editor, Ct);
        var memberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenant, member.UserId, Ct);
        await FormsTestData.GrantAsync(factory, tenant, memberId, Permissions.Forms.RulesManage);
        await AccountJourney.AuthorizeAsync(editor, "business", Ct, tenant);
        await ExampleAsync(editor, "La regla necesita permiso para leer las respuestas", HttpMethod.Post, RuleProposals, actual,
            new { text = "Incluí el valor en el aviso" }, HttpStatusCode.Forbidden, FormRuleErrors.RecordsReadRequired.Code);
    }

    private async Task<JsonElement> ExampleAsync(HttpClient browser, string name, HttpMethod method, string path, string url,
        object? payload = null, HttpStatusCode status = HttpStatusCode.OK, string? code = null, string? field = null)
    {
        using var request = new HttpRequestMessage(method, url);
        if (payload is not null) request.Content = JsonContent.Create(payload);
        using var response = await browser.SendAsync(request, Ct);
        var value = await _assistantExamples.RecordAsync("E23 · " + name.TrimEnd(), method.Method, path, response, Ct);
        Assert.True(response.StatusCode == status, $"{name}: se esperaba {status}, llegó {response.StatusCode} {value}");
        if (code is not null) Assert.True(value.GetProperty("code").GetString() == code, $"{name}: se esperaba {code} {value}");
        if (field is not null)
            Assert.Contains(value.GetProperty("errors").EnumerateObject(), error => error.Name.StartsWith(field, StringComparison.Ordinal));
        return value;
    }

    private sealed class ExampleRuleDrafter : IStructuredRuleDrafter
    {
        public Task<Result<StructuredRuleDraft>> DraftAsync(StructuredRuleRequest request, CancellationToken ct)
        {
            var rule = request.Text switch
            {
                "Regla incompleta" => JsonSerializer.SerializeToElement(new { actions = Array.Empty<object>() }),
                "Opción retirada" => Rule(new[] { new { fieldId = request.Questions[1].FieldId, @operator = "in",
                    values = new[] { Guid.NewGuid().ToString("D") } } }, [new { kind = "BuildPdf" }]),
                "Incluí el valor en el aviso" => Rule([], [new { kind = "NotifyRole", text = $"Motor: {{{request.Questions[0].FieldId:D}}}" }]),
                _ => Rule([], [new { kind = "BuildPdf" }]),
            };
            return Task.FromResult(Result.Success(new StructuredRuleDraft(rule)));
        }

        private static JsonElement Rule(object[] conditions, object[] actions) =>
            JsonSerializer.SerializeToElement(new { @event = "Received", conditions, actions });
    }
}
