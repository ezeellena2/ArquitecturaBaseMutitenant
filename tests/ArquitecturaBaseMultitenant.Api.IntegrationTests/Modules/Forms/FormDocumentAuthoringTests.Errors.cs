using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormDocumentAuthoringTests
{
    [Fact]
    public async Task Home_form_authoring_records_creation_conflicts_from_http()
    {
        const string route = FormsTestData.Forms + "/assistant-proposals";
        var contract = new ContractExampleRecorder("forms-home-form-authoring-errors.json");
        var lookup = new HomeProposalLookup();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.RemoveAll<IAssistantProposalLookup>().AddSingleton<IAssistantProposalLookup>(lookup)));
        var (browser, _, owner) = await FormsTestData.BusinessAsync(factory, host, "Conflictos de autoría en Inicio");
        using var client = browser;

        var accepted = Proposal("Control de equipos", "CEQ");
        using var created = await PostAsync(accepted);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var duplicateName = Proposal("Control de equipos", "CE2");
        await ProblemAsync("Otro formulario ya usa el nombre", PostAsync(duplicateName), HttpStatusCode.BadRequest, FormProposalErrors.NameInUse);
        var duplicatePrefix = Proposal("Inventario de equipos", "CEQ");
        await ProblemAsync("Otro formulario ya usa el prefijo", PostAsync(duplicatePrefix), HttpStatusCode.Conflict, FormDefinitionErrors.PrefixTaken);
        var replaced = Proposal("Revisión de equipos", "REQ");
        lookup.Replace(replaced);
        await ProblemAsync("La propuesta ya se reemplazó", PostAsync(replaced), HttpStatusCode.Conflict, FormProposalErrors.Replaced);
        await ProblemAsync("La propuesta no existe", FormsTestData.PostIdempotentAsync(client, route,
            new { TurnId = Guid.NewGuid(), ProposalId = Guid.NewGuid() }), HttpStatusCode.NotFound, FormProposalErrors.NotFound);

        var removedCatalog = lookup.Add(owner, StructuredAuthoringKind.Form, $$"""
            {"name":"Registro de zonas","prefix":"RZO","audience":"Employees","submitLabel":"Registrar",
             "questions":[{"type":"Choice","label":"Zona","catalogId":"{{Guid.NewGuid():D}}","required":true}],"titles":[]}
            """);
        await ProblemAsync("El catálogo de la pregunta ya no está disponible", PostAsync(removedCatalog), HttpStatusCode.BadRequest,
            FormDraftErrors.CatalogUnavailable(0));
        contract.Publish();

        StructuredAuthoringProposal Proposal(string name, string prefix) => lookup.Add(owner, StructuredAuthoringKind.Form, $$"""
            {"name":"{{name}}","prefix":"{{prefix}}","audience":"Employees","submitLabel":"Registrar",
             "questions":[{"type":"ShortText","label":"Equipo revisado","required":true}],"titles":[]}
            """);

        Task<HttpResponseMessage> PostAsync(StructuredAuthoringProposal proposal) =>
            FormsTestData.PostIdempotentAsync(client, route, new { proposal.TurnId, ProposalId = proposal.Id });

        Task ProblemAsync(string name, Task<HttpResponseMessage> request, HttpStatusCode status, Error error) =>
            RecordProblemAsync(contract, name, "POST", route, request, status, error);
    }

    [Fact]
    public async Task Document_authoring_records_proposal_creation_and_edit_errors_from_http()
    {
        var contract = new ContractExampleRecorder("forms-document-authoring-errors.json");
        var author = new DocumentAuthor();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IStructuredInboxAccess>().AddSingleton<IStructuredInboxAccess>(new InboxAccess());
            services.RemoveAll<IStructuredDocumentAuthor>().AddSingleton<IStructuredDocumentAuthor>(author);
        }));
        var (browser, tenant, owner) = await FormsTestData.BusinessAsync(factory, host, "Conflictos de autoría en bandeja");
        using var client = browser;
        await EnableAssistantAsync(tenant);
        await RecordDocumentProposalErrorsAsync(client, tenant, owner, author, contract);
        await RecordDocumentDraftErrorsAsync(client, tenant, owner, author, contract);

        using var limited = await FormsTestData.MemberAsync(factory, host, tenant, Permissions.Forms.Read,
            Permissions.Forms.RecordsRead, Permissions.Forms.Manage);
        var (templateId, _) = await FormTemplateUseTests.SeedPublishedTemplateAsync(factory, "Bandeja y biblioteca", "Visita de biblioteca");
        var source = await SeedAsync(tenant, owner);
        author.Name = "Acta con plantilla";
        author.Prefix = "APL";
        author.SimilarTemplateId = templateId;
        var proposal = await ProposeAsync(limited, source);
        await RecordProblemAsync(contract, "Copiar una plantilla con catálogo requiere permiso adicional", "POST", DocumentDraft,
            FormsTestData.PostIdempotentAsync(limited, Route(source) + "/form-drafts",
                new { ProposalId = proposal, TemplateId = templateId, Name = "Copia de acta", Prefix = "CAC" }),
            HttpStatusCode.Forbidden, FormTemplateErrors.CatalogPermissionRequired);
        await RecordDocumentFolderErrorsAsync(client, tenant, owner, author, contract);
        contract.Publish();
    }

    private async Task RecordDocumentProposalErrorsAsync(HttpClient client, Guid tenant, Guid owner,
        DocumentAuthor author, ContractExampleRecorder contract)
    {
        await ProblemAsync(Guid.NewGuid(), "El documento no está en la bandeja", HttpStatusCode.NotFound, FormDocumentErrors.NotFound);
        var missing = await SeedAsync(tenant, owner, readable: false);
        await ProblemAsync(missing, "El documento no tiene texto ni archivo legible", HttpStatusCode.Conflict, FormDocumentErrors.ReadingUnavailable);
        var source = await SeedAsync(tenant, owner);
        author.Failure = AssistantErrors.LimitMonthlyReached(60);
        await ProblemAsync(source, "Se agotó el cupo de autoría", HttpStatusCode.Conflict, FormDocumentErrors.BudgetExhausted);
        author.Failure = null;
        author.OmitReading = true;
        await ProblemAsync(source, "La propuesta omitió la lectura", HttpStatusCode.BadRequest, FormProposalErrors.Invalid("reading"));
        author.OmitReading = false;
        author.Recognition = "";
        await ProblemAsync(source, "La propuesta tiene una lectura inválida", HttpStatusCode.BadRequest,
            FormDraftErrors.ReadingInvalid("reading.recognition"));
        author.Recognition = "Acta de visita con sector";
        author.BeforeReturningAsync = ct => MutateDocumentAsync(tenant, source, (document, now) =>
        {
            Assert.True(document.Discard(now).IsSuccess);
            Assert.True(document.Reopen(now.AddSeconds(1)).IsSuccess);
        }, ct);
        await ProblemAsync(source, "El documento cambió mientras la IA trabajaba", HttpStatusCode.Conflict, RequestErrors.ConcurrencyConflict);
        author.BeforeReturningAsync = null;

        Task ProblemAsync(Guid id, string name, HttpStatusCode status, Error error) =>
            RecordProblemAsync(contract, name, "POST", DocumentProposal, client.PostAsync(Route(id) + "/form-proposal", null, Ct), status, error);
    }

    private async Task RecordDocumentDraftErrorsAsync(HttpClient client, Guid tenant, Guid owner,
        DocumentAuthor author, ContractExampleRecorder contract)
    {
        await ProblemAsync(Guid.NewGuid(), Guid.NewGuid(), "El documento de la propuesta ya no está", HttpStatusCode.NotFound, FormDocumentErrors.NotFound);
        var named = await SeedAsync(tenant, owner);
        await ProblemAsync(named, Guid.Empty, "La solicitud no identifica la propuesta", HttpStatusCode.BadRequest, FormProposalErrors.Invalid("proposalId"));
        var namedProposal = await ProposeAsync(client, named);

        author.Name = "Anexo de visita";
        author.Prefix = "ANX";
        var prefixed = await SeedAsync(tenant, owner);
        var prefixedProposal = await ProposeAsync(client, prefixed);
        var resolved = await SeedAsync(tenant, owner);
        var resolvedProposal = await ProposeAsync(client, resolved);

        var competing = await CreateExistingFormAsync(client, "Acta de visita", "VIS");
        await ProblemAsync(named, namedProposal, "El nombre se ocupó antes de crear el borrador", HttpStatusCode.BadRequest, FormProposalErrors.NameInUse);
        await CreateExistingFormAsync(client, "Otro formulario", "ANX");
        await ProblemAsync(prefixed, prefixedProposal, "El prefijo se ocupó antes de crear el borrador", HttpStatusCode.Conflict, FormDefinitionErrors.PrefixTaken);

        var (_, _, records) = await FormsTestData.SeedPublishedFormAsync(factory, tenant, owner, "Visitas revisadas", "REV", 1,
            new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc));
        await MutateDocumentAsync(tenant, resolved,
            (document, now) => Assert.True(document.MarkConfirmed(Assert.Single(records), owner, now).IsSuccess), Ct);
        await ProblemAsync(resolved, resolvedProposal, "El documento ya se registró antes de crear el borrador", HttpStatusCode.Conflict, FormDocumentErrors.AlreadyResolved);
        await RecordProblemAsync(contract, "El documento ya registrado no admite otra propuesta", "POST", DocumentProposal,
            client.PostAsync(Route(resolved) + "/form-proposal", null, Ct), HttpStatusCode.Conflict, FormDocumentErrors.AlreadyResolved);

        var id = competing.GetProperty("id").GetGuid();
        var question = competing.GetProperty("questions")[0].GetProperty("fieldId").GetGuid();
        var update = new
        {
            name = "Acta de visita",
            prefix = "VIS",
            audience = "Employees",
            submitLabel = "Registrar",
            version = competing.GetProperty("version").GetUInt32(),
            questions = new[] { new { fieldId = question, type = "ShortText", label = "Sector", required = true } },
            reading = new { recognition = "", fields = Array.Empty<object>(), duplicateFieldIds = Array.Empty<Guid>() },
        };
        await RecordProblemAsync(contract, "El borrador no admite una lectura sin reconocimiento", "PUT", FormsTestData.Forms + "/{id}/draft",
            client.PutAsJsonAsync($"{FormsTestData.Forms}/{id:D}/draft", update, Ct), HttpStatusCode.BadRequest,
            FormDraftErrors.ReadingInvalid("reading.recognition"));

        Task ProblemAsync(Guid id, Guid proposal, string name, HttpStatusCode status, Error error) =>
            RecordProblemAsync(contract, name, "POST", DocumentDraft,
                FormsTestData.PostIdempotentAsync(client, Route(id) + "/form-drafts", new { ProposalId = proposal }), status, error);
    }

    private async Task MutateDocumentAsync(Guid tenantId, Guid id, Action<FormDocument, DateTime> edit, CancellationToken ct)
    {
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var clock = services.GetRequiredService<TimeProvider>();
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            var row = await db.Set<FormDocument>().SingleAsync(document => document.Id == id, token);
            edit(row, clock.GetUtcNow().UtcDateTime);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);
        Assert.True(saved.IsSuccess);
    }

    private static async Task<JsonElement> CreateExistingFormAsync(HttpClient client, string name, string prefix)
    {
        using var response = await FormsTestData.PostIdempotentAsync(client, FormsTestData.Forms, new
        {
            name,
            prefix,
            audience = "Employees",
            submitLabel = "Registrar",
            questions = new[] { new { type = "ShortText", label = "Sector", required = true } },
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private static async Task RecordProblemAsync(ContractExampleRecorder contract, string name, string method, string route,
        Task<HttpResponseMessage> request, HttpStatusCode status, Error error)
    {
        using var response = await request;
        var body = await contract.RecordAsync(name, method, route, response, Ct);
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(error.Code, body.GetProperty("code").GetString());
    }
}
