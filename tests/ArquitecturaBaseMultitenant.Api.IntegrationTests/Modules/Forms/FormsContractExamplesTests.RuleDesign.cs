using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormsContractExamplesTests
{
    private const string RuleExampleFormPath = FormsTestData.Forms + "/{id}";
    private const string RuleExamplePath = RuleExampleFormPath + "/rules";
    private const string PdfExamplePath = RuleExampleFormPath + "/pdf-design";
    private const string RuleExampleOrganization = "Ejemplos de reglas y PDF";
    private const string RuleExampleOwner = "Laura Ríos";


    private async Task RecordRuleDesignExamplesAsync()
    {
        var (owner, tenantId, _) = await FormsTestData.BusinessAsync(factory, RuleExampleOrganization);
        using var http = owner;
        var profile = await owner.GetFromJsonAsync<JsonElement>("/api/me", Ct);
        if (profile.GetProperty("displayName").GetString() is { Length: > 0 } ownerName)
            _recorder.Replace(ownerName, RuleExampleOwner);
        var catalog = await FormsTestData.CreateManualAsync(factory, tenantId, "Proveedores de visita", ("N", "Proveedor norte"));
        using var created = await AccountJourney.PostAsync(owner, FormsTestData.Forms, new
        {
            name = "Visita a cliente",
            prefix = "VIS",
            audience = "Employees",
            submitLabel = "Enviar",
            questions = new[] { new { type = "Choice", label = "Proveedor", catalogId = catalog.Id, required = false } },
        }, Ct);
        Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        var form = await created.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var formId = form.GetProperty("id").GetGuid();
        var questionId = form.GetProperty("questions")[0].GetProperty("fieldId").GetGuid();

        using var role = await AccountJourney.PostAsync(owner, "/api/roles", new
        {
            name = "Supervisor de visitas",
            scope = "Organization",
            permissions = new[] { Permissions.Forms.ApprovalsDecide },
        }, Ct);
        Assert.True(role.StatusCode == HttpStatusCode.Created, await role.Content.ReadAsStringAsync(Ct));
        await OrganizationJourney.AddNamedMemberAsync(factory, tenantId, "Ana Gómez", Ct);

        var actualRules = $"{FormsTestData.Forms}/{formId:D}/rules";
        var actualQuestion = $"/questions/{questionId:D}/options";
        var options = await RecordRuleReadAsync(owner, "Opciones de una pregunta con catálogo", "/questions/{fieldId}/options", actualRules + actualQuestion);
        var optionId = Assert.Single(options.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid();
        await RecordRuleReadAsync(owner, "Roles disponibles para una regla", "/options/roles", actualRules + "/options/roles?search=Supervisor");
        await RecordRuleReadAsync(owner, "Miembros disponibles para una regla", "/options/members", actualRules + "/options/members?search=Ana");
        await RecordRuleReadAsync(owner, "Plantillas disponibles cuando no hay aprobadas", "/options/templates", actualRules + "/options/templates");
        await RecordRuleReadAsync(owner, "Reglas de un formulario sin revisiones", "", actualRules);

        object Body(int revision, Guid option) => new
        {
            revision,
            rules = new[] { new
        {
            @event = "Received",
            conditions = new[] { new { fieldId = questionId, @operator = "in", values = new[] { option.ToString("D") } } },
            actions = new[] { new { kind = "BuildPdf" } },
        } }
        };
        var body = Body(0, optionId);
        await RecordRuleWriteAsync(owner, "Guardar la primera revisión de reglas", HttpMethod.Put, RuleExamplePath, actualRules, body);
        await RecordRuleReadAsync(owner, "Reglas vigentes con su catálogo", "", actualRules);
        await RecordRuleReadAsync(owner, "Historial paginado de reglas", "/revisions", actualRules + "/revisions");
        await RecordRuleReadAsync(owner, "Detalle de una revisión anterior", "/revisions/{revision}", actualRules + "/revisions/1");
        await RecordRuleWriteAsync(owner, "La revisión de las reglas cambió", HttpMethod.Put, RuleExamplePath, actualRules, body,
            HttpStatusCode.Conflict, "General.ConcurrencyConflict");

        await RecordRuleErrorsAsync(owner, tenantId, actualRules, actualQuestion, questionId);
        await RecordPdfDesignExamplesAsync(owner, formId, questionId);
    }

    private async Task RecordRuleErrorsAsync(HttpClient owner, Guid tenantId, string actualRules, string actualQuestion,
        Guid questionId)
    {
        var missingRules = $"{FormsTestData.Forms}/{Guid.NewGuid():D}/rules";
        foreach (var (path, url) in new[]
        {
            ("", ""), ("/revisions", "/revisions"), ("/revisions/{revision}", "/revisions/1"),
            ("/options/roles", "/options/roles"), ("/options/members", "/options/members"), ("/options/templates", "/options/templates"),
            ("/questions/{fieldId}/options", actualQuestion),
        })
            await RecordRuleReadAsync(owner, "El formulario de las reglas no existe" + (path.Length == 0 ? "" : $" ({path.TrimStart('/')})"), path, missingRules + url,
                HttpStatusCode.NotFound, FormDefinitionErrors.NotFound.Code);

        foreach (var (path, url) in new[]
        {
            ("/revisions", "/revisions"), ("/options/roles", "/options/roles"), ("/options/members", "/options/members"),
            ("/options/templates", "/options/templates"), ("/questions/{fieldId}/options", actualQuestion),
        })
            await RecordRuleReadAsync(owner, "Paginado inválido de reglas (" + path.TrimStart('/') + ")", path, actualRules + url + "?pageSize=3",
                HttpStatusCode.BadRequest, "Validation.Failed");

        await RecordRuleReadAsync(owner, "La revisión de reglas no existe", "/revisions/{revision}", actualRules + "/revisions/99",
            HttpStatusCode.NotFound, FormRuleErrors.RevisionNotFound.Code);
        await RecordRuleReadAsync(owner, "La pregunta de la regla no existe", "/questions/{fieldId}/options",
            actualRules + $"/questions/{Guid.NewGuid():D}/options", HttpStatusCode.NotFound, FormRuleErrors.QuestionNotFound.Code);

        await RecordRuleWriteAsync(owner, "Guardar reglas en un formulario inexistente", HttpMethod.Put, RuleExamplePath, missingRules,
            new { revision = 0, rules = Array.Empty<object>() }, HttpStatusCode.NotFound, FormDefinitionErrors.NotFound.Code);
        await RecordRuleWriteAsync(owner, "La revisión de reglas no es un número", HttpMethod.Put, RuleExamplePath, actualRules,
            new { revision = "anterior", rules = Array.Empty<object>() }, HttpStatusCode.BadRequest, "Request.Invalid");
        await RecordRuleWriteAsync(owner, "Una regla requiere una acción", HttpMethod.Put, RuleExamplePath, actualRules,
            new { revision = 1, rules = new[] { new { @event = "Received", conditions = Array.Empty<object>(), actions = Array.Empty<object>() } } },
            HttpStatusCode.BadRequest, FormRuleErrors.Invalid.Code);
        await RecordRuleWriteAsync(owner, "Demasiadas reglas en el formulario", HttpMethod.Put, RuleExamplePath, actualRules,
            new
            {
                revision = 1,
                rules = Enumerable.Repeat(new
                {
                    @event = "Received",
                    conditions = Array.Empty<object>(),
                    actions = new[] { new { kind = "BuildPdf" } },
                }, FormRuleSet.MaxRules + 1).ToArray()
            }, HttpStatusCode.BadRequest, FormRuleErrors.TooMany.Code);
        await RecordRuleWriteAsync(owner, "El mensaje menciona una pregunta inexistente", HttpMethod.Put, RuleExamplePath, actualRules,
            RuleNotice($"{{{Guid.NewGuid():D}}}"), HttpStatusCode.BadRequest, FormRuleErrors.PlaceholderInvalid.Code);

        await RecordRuleWriteAsync(owner, "La opción ya no pertenece al catálogo", HttpMethod.Put, RuleExamplePath, actualRules,
            new
            {
                revision = 1,
                rules = new[] { new
            {
                @event = "Received",
                conditions = new[] { new { fieldId = questionId, @operator = "in", values = new[] { Guid.NewGuid().ToString("D") } } },
                actions = new[] { new { kind = "BuildPdf" } },
            } }
            }, HttpStatusCode.BadRequest, FormRuleErrors.OptionUnavailable.Code);

        using var editor = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.RulesManage);
        await RecordRuleWriteAsync(editor, "Se necesita permiso para leer valores en un aviso", HttpMethod.Put, RuleExamplePath, actualRules,
            RuleNotice($"{{{questionId:D}}}"), HttpStatusCode.Forbidden, FormRuleErrors.RecordsReadRequired.Code);
    }

    private async Task RecordPdfDesignExamplesAsync(HttpClient owner, Guid formId, Guid questionId)
    {
        var actual = $"{FormsTestData.Forms}/{formId:D}/pdf-design";
        var missing = $"{FormsTestData.Forms}/{Guid.NewGuid():D}/pdf-design";
        var original = await owner.GetFromJsonAsync<JsonElement>(actual, Ct);
        _recorder.Replace(original.GetProperty("organization").GetProperty("name").GetString()!, RuleExampleOrganization);
        await RecordRuleReadAsync(owner, "Diseño inicial del PDF", string.Empty, actual, contractPrefix: PdfExamplePath);
        await RecordRuleReadAsync(owner, "No hay diseño PDF para un formulario inexistente", string.Empty, missing,
            HttpStatusCode.NotFound, FormDefinitionErrors.NotFound.Code, PdfExamplePath);

        var design = new
        {
            name = "Informe de visita",
            style = "Classic",
            includeOrganizationHeader = true,
            includePhotos = false,
            includeApprover = true,
            sections = new[] { new { title = "Información", fieldIds = new[] { questionId } } },
            signatures = new[] { "Firma de supervisión" },
            footer = "Contacto comercial",
        };
        using (var preview = await owner.PostAsJsonAsync(actual + "/preview", new { design }, Ct))
        {
            Assert.True(preview.StatusCode == HttpStatusCode.OK, $"Vista previa PDF: {preview.StatusCode}");
            Assert.Equal("application/pdf", preview.Content.Headers.ContentType?.MediaType);
            Assert.True(preview.Headers.CacheControl?.NoStore);
        }

        await RecordRuleWriteAsync(owner, "Guardar un diseño PDF", HttpMethod.Put, PdfExamplePath, actual, new { revision = 0, design });
        await RecordRuleReadAsync(owner, "Diseño PDF con secciones y firma", string.Empty, actual, contractPrefix: PdfExamplePath);
        await RecordRuleWriteAsync(owner, "La revisión del diseño PDF cambió", HttpMethod.Put, PdfExamplePath, actual,
            new { revision = 0, design }, HttpStatusCode.Conflict, "General.ConcurrencyConflict");
        await RecordRuleWriteAsync(owner, "La revisión del diseño PDF no es un número", HttpMethod.Put, PdfExamplePath, actual,
            new { revision = "anterior", design }, HttpStatusCode.BadRequest, "Request.Invalid");
        await RecordRuleWriteAsync(owner, "El formulario del diseño PDF no existe", HttpMethod.Put, PdfExamplePath, missing,
            new { revision = 0, design }, HttpStatusCode.NotFound, FormDefinitionErrors.NotFound.Code);
        await RecordRuleWriteAsync(owner, "El diseño PDF necesita un nombre", HttpMethod.Put, PdfExamplePath, actual,
            new
            {
                revision = 1,
                design = new
                {
                    name = " ",
                    design.style,
                    design.includeOrganizationHeader,
                    design.sections,
                    design.signatures,
                    design.includePhotos,
                    design.includeApprover,
                    design.footer
                }
            }, HttpStatusCode.BadRequest, FormPdfDesignErrors.Invalid.Code);
        await RecordRuleWriteAsync(owner, "El diseño de la vista previa no es un objeto", HttpMethod.Post, PdfExamplePath + "/preview", actual + "/preview",
            new { design = "Informe" }, HttpStatusCode.BadRequest, "Request.Invalid");
        await RecordRuleWriteAsync(owner, "El formulario de la vista previa no existe", HttpMethod.Post, PdfExamplePath + "/preview", missing + "/preview",
            new { design }, HttpStatusCode.NotFound, FormDefinitionErrors.NotFound.Code);
        await RecordRuleWriteAsync(owner, "La vista previa del PDF menciona una pregunta inexistente", HttpMethod.Post, PdfExamplePath + "/preview", actual + "/preview",
            new
            {
                design = new
                {
                    design.name,
                    design.style,
                    design.includeOrganizationHeader,
                    design.includePhotos,
                    design.includeApprover,
                    design.signatures,
                    design.footer,
                    sections = new[] { new { title = "Información", fieldIds = new[] { Guid.NewGuid() } } }
                }
            },
            HttpStatusCode.BadRequest, FormPdfDesignErrors.Invalid.Code);
    }

    private static object RuleNotice(string text) => new
    {
        revision = 1,
        rules = new[] { new
    {
        @event = "Received", conditions = Array.Empty<object>(), actions = new[] { new { kind = "NotifySubmitter", text } },
    } }
    };

    private async Task<JsonElement> RecordRuleReadAsync(HttpClient client, string name, string path, string url,
        HttpStatusCode status = HttpStatusCode.OK, string? code = null, string contractPrefix = RuleExamplePath)
    {
        using var response = await client.GetAsync(url, Ct);
        return await RecordRuleResponseAsync(response, name, HttpMethod.Get, contractPrefix + path, status, code);
    }

    private async Task RecordRuleWriteAsync(HttpClient client, string name, HttpMethod method, string path, string url,
        object body, HttpStatusCode status = HttpStatusCode.OK, string? code = null)
    {
        using var request = new HttpRequestMessage(method, url) { Content = JsonContent.Create(body) };
        using var response = await client.SendAsync(request, Ct);
        await RecordRuleResponseAsync(response, name, method, path, status, code);
    }

    private async Task<JsonElement> RecordRuleResponseAsync(HttpResponseMessage response, string name, HttpMethod method,
        string path, HttpStatusCode status, string? code)
    {
        var body = await _recorder.RecordAsync("E21 · " + name, method.Method, path, response, Ct);
        Assert.True(response.StatusCode == status, $"{name}: se esperaba {status}, llegó {response.StatusCode}\n{body}");
        if (code is not null)
            Assert.True(body.GetProperty("code").GetString() == code, $"{name}: se esperaba {code}\n{body}");
        return body;
    }
}
