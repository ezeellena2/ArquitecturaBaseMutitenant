using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

[Collection(ApiTestGroup.Name)]
public sealed partial class FormDocumentAuthoringTests(ApiFactory factory)
{
    private const string DocumentProposal = FormsTestData.Forms + "/documents/{id}/form-proposal";
    private const string DocumentDraft = FormsTestData.Forms + "/documents/{id}/form-drafts";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Draft_is_built_once_from_an_owned_proposal_and_replay_checks_live_inbox_access()
    {
        var contract = new ContractExampleRecorder("forms-document-authoring.json");
        var access = new InboxAccess();
        var author = new DocumentAuthor();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IStructuredInboxAccess>().AddSingleton<IStructuredInboxAccess>(access);
            services.RemoveAll<IStructuredDocumentAuthor>().AddSingleton<IStructuredDocumentAuthor>(author);
        }));
        var (browser, tenant, owner) = await FormsTestData.BusinessAsync(factory, host, "Autoría de un documento");
        using var client = browser;
        await EnableAssistantAsync(tenant);
        var source = await SeedAsync(tenant, owner);
        var other = await SeedAsync(tenant, owner);
        var basePath = Route(source);

        var first = await ProposeAsync(client, source);
        var current = await ProposeAsync(client, source, contract);
        Assert.NotEqual(first, current);
        using var stale = await FormsTestData.PostIdempotentAsync(client, basePath + "/form-drafts", new { ProposalId = first });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        await contract.RecordAsync("Propuesta reemplazada por otra del mismo documento", "POST", DocumentDraft, stale, Ct);
        using var unrelated = await FormsTestData.PostIdempotentAsync(client, Route(other) + "/form-drafts", new { ProposalId = current });
        Assert.Equal(HttpStatusCode.NotFound, unrelated.StatusCode);
        await contract.RecordAsync("Propuesta que pertenece a otro documento", "POST", DocumentDraft, unrelated, Ct);
        using var unrelatedTemplate = await FormsTestData.PostIdempotentAsync(client, basePath + "/form-drafts",
            new { ProposalId = current, TemplateId = Guid.NewGuid(), Name = "Copia", Prefix = "COP" });
        Assert.Equal(HttpStatusCode.NotFound, unrelatedTemplate.StatusCode);
        await contract.RecordAsync("Plantilla de origen que no existe", "POST", DocumentDraft, unrelatedTemplate, Ct);

        var key = Guid.NewGuid();
        var body = new { ProposalId = current };
        var created = await FormsTestData.PostIdempotentAsync(client, basePath + "/form-drafts", body, key);
        await contract.RecordAsync("Borrador de un acta con lectura propuesta por la IA", "POST", DocumentDraft, created, Ct);
        var formId = await CreatedIdAsync(created);
        var retried = await FormsTestData.PostIdempotentAsync(client, basePath + "/form-drafts", body);
        Assert.Equal(formId, await CreatedIdAsync(retried));

        using var scope = factory.Services.CreateScope();
        using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenant);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var document = await db.Set<FormDocument>().AsNoTracking().SingleAsync(row => row.Id == source, Ct);
        Assert.Equal(formId, document.BuiltDefinitionId);
        Assert.Equal(FormDocumentState.Unclassified, document.State);
        var definition = await db.Set<FormDefinition>().AsNoTracking().SingleAsync(row => row.Id == formId, Ct);
        Assert.True(definition.ReadDraft().Reading!.WrittenByAi);
        Assert.Single(await db.Set<FormAuthoringOutcome>().AsNoTracking().Where(row => row.CreatedId == formId).ToListAsync(Ct));

        access.Allowed = false;
        using var denied = await FormsTestData.PostIdempotentAsync(client, basePath + "/form-drafts", body, key);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        await contract.RecordAsync("Creación sin acceso vigente a la bandeja", "POST", DocumentDraft, denied, Ct);
        using var deniedProposal = await client.PostAsync(Route(other) + "/form-proposal", null, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, deniedProposal.StatusCode);
        await contract.RecordAsync("Propuesta sin permiso para atender la bandeja", "POST", DocumentProposal, deniedProposal, Ct);
        Assert.Equal(2, author.Calls);

        access.Allowed = true;
        author.AfterAnswer = () => access.Allowed = false;
        using var duringProposal = await client.PostAsync(Route(other) + "/form-proposal", null, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, duringProposal.StatusCode);
        Assert.Equal(3, author.Calls);
        Assert.Null((await db.Set<FormDocument>().AsNoTracking().SingleAsync(row => row.Id == other, Ct)).AuthoringProposal);
        contract.Publish();
    }

    [Fact]
    public async Task Home_form_and_catalog_proposals_are_created_by_their_owner()
    {
        var contract = new ContractExampleRecorder("forms-home-authoring.json");
        var lookup = new HomeProposalLookup();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.RemoveAll<IAssistantProposalLookup>().AddSingleton<IAssistantProposalLookup>(lookup)));
        var (browser, _, owner) = await FormsTestData.BusinessAsync(factory, host, "Autoría del Inicio");
        using var client = browser;
        using (var profile = await client.GetFromJsonAsync<JsonDocument>("/api/me", Ct))
            if (profile!.RootElement.GetProperty("displayName").GetString() is { Length: > 0 } displayName)
                contract.Replace(displayName, "Lucía Revisora");

        var form = lookup.Add(owner, StructuredAuthoringKind.Form, """
            {"name":"Control de equipos","prefix":"CEQ","audience":"Employees","submitLabel":"Registrar",
             "questions":[{"type":"ShortText","label":"Equipo revisado","required":true}],"titles":[]}
            """);
        var catalog = lookup.Add(owner, StructuredAuthoringKind.Catalog, """
            {"name":"Motivos de devolución","source":"Manual","valueType":"Text",
             "items":[{"localId":"rotura","code":"ROT","text":"Producto roto","isActive":true}]}
            """);
        await RecordCreationAsync(FormsTestData.Forms + "/assistant-proposals", form, "Formulario creado desde el Inicio");
        await RecordCreationAsync(FormsTestData.Catalogs + "/assistant-proposals", catalog, "Catálogo pendiente de aprobación creado desde el Inicio");
        contract.Publish();

        async Task RecordCreationAsync(string route, StructuredAuthoringProposal proposal, string name)
        {
            var request = new { proposal.TurnId, ProposalId = proposal.Id };
            using var response = await FormsTestData.PostIdempotentAsync(client, route, request);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            Assert.NotNull(response.Headers.Location);
            await contract.RecordAsync(name, "POST", route, response, Ct);
        }
    }

    [Fact]
    public async Task Only_materializing_a_home_proposal_records_the_original_catalog_after_replacing_the_draft()
    {
        var lookup = new HomeProposalLookup();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.RemoveAll<IAssistantProposalLookup>().AddSingleton<IAssistantProposalLookup>(lookup)));
        var (browser, tenant, owner) = await FormsTestData.BusinessAsync(factory, host, "Referencia desde Inicio");
        using var client = browser;
        var catalog = await FormsTestData.CreateManualAsync(factory, tenant, "Sedes", ("A", "Centro"));
        var proposal = lookup.Add(owner, StructuredAuthoringKind.Form, $$"""
            {"name":"Visitas","prefix":"VIS","audience":"Employees","submitLabel":"Registrar",
             "questions":[{"type":"Choice","label":"Sede","required":true,"catalogId":"{{catalog.Id}}"}],"titles":[]}
            """);
        var check = $"{FormsTestData.Catalogs}/{catalog.Id}/deletion";
        var before = await client.GetFromJsonAsync<JsonElement>(check, Ct);
        Assert.Equal("HistoryIncomplete", before.GetProperty("reason").GetString());
        using var created = await FormsTestData.PostIdempotentAsync(client, FormsTestData.Forms + "/assistant-proposals",
            new { proposal.TurnId, ProposalId = proposal.Id });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var form = await created.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var path = $"{FormsTestData.Forms}/{form.GetProperty("id").GetGuid()}/draft";
        using var changed = await client.PutAsJsonAsync(path, new
        {
            name = "Visitas",
            prefix = "VIS",
            audience = "Employees",
            submitLabel = "Registrar",
            questions = new[] { new { type = "ShortText", label = "Comentario", required = false } },
            titles = Array.Empty<object>(),
            version = form.GetProperty("version").GetUInt32(),
        }, Ct);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        var after = await client.GetFromJsonAsync<JsonElement>(check, Ct);
        Assert.Equal("Used", after.GetProperty("reason").GetString());
        Assert.False(after.GetProperty("canDelete").GetBoolean());
    }

    private async Task EnableAssistantAsync(Guid tenantId)
    {
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ITenantFeatureRepository>().Add(TenantFeature.Create(
                tenantId, "assistant", true, TenantFeatureSource.Manual, null).Value);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System,
                Guid.Empty, tenantId, "Document authoring fixture", services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
    }

    private async Task<Guid> SeedAsync(Guid tenantId, Guid user, bool readable = true)
    {
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var hash = string.Concat(Guid.NewGuid().ToString("N"), Guid.NewGuid().ToString("N"));
        var file = StoredFile.Create(new StoredFileData(FormDocument.FileUse, Guid.NewGuid().ToString("N"),
            null, "visita.pdf", "application/pdf", 16, hash, null, null), now);
        var document = FormDocument.Receive(file.Id, Guid.NewGuid(), Guid.NewGuid(), FormDocumentInbox.Internal, user, null, now);
        Assert.True(document.BeginRead("[]", now));
        if (readable)
            Assert.True(document.FinishClassified(hash, """{"definitionIds":[],"readText":"Acta de visita. Sector A.","topic":"Actas"}""", [], null, now));
        else
            document.FinishUnread(FormDocumentUnreadReason.Unreadable, now);
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ApplicationDbContext>().AddRange(file, document, StoredFileLink.Create(file.Id, FormDocument.FileUse, document.Id));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
        return document.Id;
    }

    private static string Route(Guid id) => $"{FormsTestData.Forms}/documents/{id:D}";

    private static async Task<Guid> ProposeAsync(HttpClient client, Guid id, ContractExampleRecorder? contract = null)
    {
        using var response = await client.PostAsync(Route(id) + "/form-proposal", null, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("Sector A", body.GetProperty("content").GetProperty("samples")[0].GetProperty("proposed").GetProperty("text").GetString());
        if (contract is not null)
            await contract.RecordAsync("Propuesta con reconocimiento, preguntas y una muestra del documento", "POST", DocumentProposal, response, Ct);
        return body.GetProperty("proposalId").GetGuid();
    }

    private static async Task<Guid> CreatedIdAsync(HttpResponseMessage response)
    {
        using (response)
        {
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        }
    }

    private sealed class InboxAccess : IStructuredInboxAccess
    {
        public bool Allowed { get; set; } = true;
        public Task<bool> CanAttendAsync(StructuredConversationInbox inbox, CancellationToken ct) => Task.FromResult(Allowed);
    }

    internal sealed class HomeProposalLookup : IAssistantProposalLookup
    {
        private readonly Dictionary<(Guid Turn, Guid Proposal), StructuredAuthoringProposal> _proposals = [];
        private readonly HashSet<(Guid Turn, Guid Proposal)> _replaced = [];

        internal void Replace(StructuredAuthoringProposal proposal) => _replaced.Add((proposal.TurnId, proposal.Id));

        internal StructuredAuthoringProposal Add(Guid owner, StructuredAuthoringKind kind, string draft)
        {
            using var json = JsonDocument.Parse(draft);
            var proposal = new StructuredAuthoringProposal(Guid.NewGuid(), Guid.NewGuid(), owner,
                new DateTime(2026, 12, 12, 15, 0, 0, DateTimeKind.Utc), StructuredAuthoringChannel.Home, kind,
                json.RootElement.Clone(), json.RootElement.Clone());
            _proposals.Add((proposal.TurnId, proposal.Id), proposal);
            return proposal;
        }

        public Task<Result<StructuredAuthoringProposal>> FindAsync(Guid turnId, Guid proposalId, CancellationToken ct) =>
            Task.FromResult<Result<StructuredAuthoringProposal>>(_replaced.Contains((turnId, proposalId))
                ? AssistantErrors.ProposalUnavailable("Replaced", null)
                : _proposals.TryGetValue((turnId, proposalId), out var proposal) ? proposal : AssistantErrors.ProposalNotFound);

        public Task<Result<StructuredAuthoringProposal>> LockAsync(Guid turnId, Guid proposalId, CancellationToken ct) =>
            FindAsync(turnId, proposalId, ct);

        public Task<Result<StructuredAuthoringFile>> ReadSpreadsheetAsync(StructuredAuthoringSpreadsheet spreadsheet, CancellationToken ct) =>
            Task.FromResult<Result<StructuredAuthoringFile>>(AssistantErrors.ProposalNotFound);
    }

    private sealed class DocumentAuthor : IStructuredDocumentAuthor
    {
        private static readonly Guid Field = Guid.Parse("10000000-0000-4000-8000-000000000001");
        public int Calls { get; private set; }
        public Action? AfterAnswer { get; set; }
        public Func<CancellationToken, Task>? BeforeReturningAsync { get; set; }
        public Error? Failure { get; set; }
        public string Name { get; set; } = "Acta de visita";
        public string Prefix { get; set; } = "ACT";
        public string Recognition { get; set; } = "Acta de visita con sector";
        public bool OmitReading { get; set; }
        public Guid? SimilarTemplateId { get; set; }

        public async Task<Result<StructuredDocumentAuthoringResult>> ProposeAsync(StructuredDocumentAuthoringInput input, CancellationToken ct)
        {
            Assert.True(await input.IsCurrent(ct));
            Assert.Equal("Acta de visita. Sector A.", Assert.IsType<StructuredDocumentText>(input.Document).Text);
            Calls++;
            if (Failure is { } error) return error;
            if (SimilarTemplateId is { } template) Assert.Contains(input.Templates, candidate => candidate.Id == template);
            var form = JsonSerializer.SerializeToElement(new
            {
                name = Name,
                prefix = Prefix,
                audience = "Employees",
                submitLabel = "Registrar",
                questions = new[] { new { clientFieldId = Field, type = "ShortText", label = "Sector", required = true } },
                reading = OmitReading ? null : new
                {
                    recognition = Recognition,
                    writtenByAi = true,
                    fields = new[] { new { fieldId = Field, data = "Sector visitado", validations = Array.Empty<string>() } },
                    duplicateFieldIds = Array.Empty<Guid>(),
                },
            });
            AfterAnswer?.Invoke();
            if (BeforeReturningAsync is { } beforeReturning) await beforeReturning(ct);
            return new StructuredDocumentAuthoringResult(form, SimilarTemplateId, [new(Field, Text: "Sector A")]);
        }
    }
}
