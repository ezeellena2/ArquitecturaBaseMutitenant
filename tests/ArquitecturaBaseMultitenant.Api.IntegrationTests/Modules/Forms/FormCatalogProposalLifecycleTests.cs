using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Catalogs;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

[Collection(ApiTestGroup.Name)]
public sealed class FormCatalogProposalLifecycleTests(ApiFactory factory)
{
    private const string Catalog = FormsTestData.Catalogs + "/{id}";
    private const string Approval = Catalog + "/approval";
    private const string Authoring = FormsTestData.Catalogs + "/assistant-proposals";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly DateTime RequestedAtUtc = new(2026, 12, 12, 10, 30, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Saving_a_proposal_leaves_it_inactive_and_approval_preserves_attribution()
    {
        var contract = new ContractExampleRecorder("forms-catalog-approval.json");
        var (browser, organization, author) = await FormsTestData.BusinessAsync(factory, "Aprobar propuesta");
        using var owner = browser;
        var catalog = await SeedAsync(organization, author);
        var path = $"{FormsTestData.Catalogs}/{catalog.Id:D}";

        var draft = await DetailAsync(owner, path);
        Assert.True(draft.GetProperty("isProposal").GetBoolean());
        Assert.False(draft.GetProperty("isActive").GetBoolean());
        var attribution = draft.GetProperty("proposal");
        Assert.Equal("home", attribution.GetProperty("channel").GetString());
        Assert.Equal(RequestedAtUtc, attribution.GetProperty("requestedAtUtc").GetDateTime());
        var list = await owner.GetFromJsonAsync<JsonElement>(FormsTestData.Catalogs, Ct);
        Assert.True(Assert.Single(list.GetProperty("items").EnumerateArray()).GetProperty("isProposal").GetBoolean());

        using var bypass = await owner.PutAsJsonAsync(path, new { name = catalog.Name, isActive = true, catalog.Version }, Ct);
        await AssertProblemAsync(bypass, HttpStatusCode.Conflict, FormCatalogErrors.ApprovalPendingCode);
        await contract.RecordAsync("Activar un catálogo que todavía espera aprobación", "PUT", Catalog, bypass, Ct);

        using var saved = await owner.PutAsJsonAsync(path, new
        {
            name = "Proveedores revisados",
            isActive = false,
            catalog.Version,
            items = new[] { new { localId = "new-option", code = "A", text = "Proveedor A", isActive = true } },
        }, Ct);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var revised = (await saved.Content.ReadFromJsonAsync<VersionResponse>(Ct))!;
        Assert.False((await DetailAsync(owner, path)).GetProperty("isActive").GetBoolean());

        using var stale = await owner.PostAsJsonAsync(path + "/approval", new { catalog.Version }, Ct);
        await AssertProblemAsync(stale, HttpStatusCode.Conflict, "General.ConcurrencyConflict");
        await contract.RecordAsync("Aprobación con una versión anterior del catálogo", "POST", Approval, stale, Ct);
        using var noVersion = await owner.PostAsJsonAsync(path + "/approval", new { }, Ct);
        await AssertProblemAsync(noVersion, HttpStatusCode.BadRequest, "Request.Invalid");
        await contract.RecordAsync("Aprobación sin versión", "POST", Approval, noVersion, Ct);
        using var approved = await owner.PostAsJsonAsync(path + "/approval", new { revised.Version }, Ct);
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        await contract.RecordAsync("Aprobar y activar un catálogo propuesto", "POST", Approval, approved, Ct);
        var version = (await approved.Content.ReadFromJsonAsync<VersionResponse>(Ct))!.Version;

        var active = await DetailAsync(owner, path);
        Assert.True(active.GetProperty("isActive").GetBoolean());
        Assert.False(active.TryGetProperty("isProposal", out _));
        Assert.Equal(attribution.GetRawText(), active.GetProperty("proposal").GetRawText());
        Assert.Equal("Proveedores revisados", active.GetProperty("name").GetString());
        using var again = await owner.PostAsJsonAsync(path + "/approval", new { version }, Ct);
        await AssertProblemAsync(again, HttpStatusCode.Conflict, FormCatalogErrors.NotProposedCode);
        await contract.RecordAsync("Catálogo que ya fue aprobado", "POST", Approval, again, Ct);
        contract.Publish();
    }

    [Fact]
    public async Task Approval_revalidates_current_members_filters_and_returns_empty_identity_maps()
    {
        var contract = new ContractExampleRecorder("forms-catalog-approval-errors.json");
        var (browser, organization, author) = await FormsTestData.BusinessAsync(factory, "Filtros de propuesta");
        using var owner = browser;
        var stale = await SeedAsync(organization, author, new(MembersCatalogSource.Version + 1, [], true, null, null, null));
        var path = $"{FormsTestData.Catalogs}/{stale.Id:D}";
        using var rejected = await owner.PostAsJsonAsync(path + "/approval", new { stale.Version }, Ct);
        await AssertProblemAsync(rejected, HttpStatusCode.BadRequest, FormCatalogErrors.FiltersInvalidCode);
        await contract.RecordAsync("Aprobación con filtros de otra versión de la fuente", "POST", Approval, rejected, Ct);
        Assert.False((await DetailAsync(owner, path)).GetProperty("isActive").GetBoolean());

        using var missing = await owner.PostAsJsonAsync($"{FormsTestData.Catalogs}/{Guid.NewGuid():D}/approval", new { stale.Version }, Ct);
        await AssertProblemAsync(missing, HttpStatusCode.NotFound, FormCatalogErrors.NotFoundCode);
        await contract.RecordAsync("Aprobación de un catálogo inexistente", "POST", Approval, missing, Ct);

        FormCatalogFilters memberFilters = new(MembersCatalogSource.Version,
            [new(MembersCatalogSource.Active, FormCatalogOperators.Is, ["true"])], true, null, null, null);
        var withoutSample = await SeedAsync(organization, author, memberFilters, name: "Miembros sin persona de ejemplo");
        await RecordSampleErrorAsync(withoutSample, "Aprobación sin la persona de ejemplo de un filtro", FormCatalogErrors.SampleRequiredCode);
        var missingMember = await SeedAsync(organization, author, memberFilters with { SampleId = Guid.NewGuid() },
            name: "Miembros con ejemplo inexistente");
        await RecordSampleErrorAsync(missingMember, "Aprobación con una persona de ejemplo inexistente", FormCatalogErrors.SampleMemberNotFoundCode);
        var missingContact = await SeedAsync(organization, author, new(ContactsCatalogSource.Version, [], true, null, null, Guid.NewGuid()),
            contacts: true, name: "Contactos con ejemplo inexistente");
        await RecordSampleErrorAsync(missingContact, "Aprobación con un contacto de ejemplo inexistente", FormCatalogErrors.SampleContactNotFoundCode);

        var valid = await SeedAsync(organization, author, memberFilters with { Conditions = [] }, name: "Miembros sin filtros");
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(organization);
        var result = await services.GetRequiredService<IFormCatalogService>().ApproveAsync(valid.Id, valid.Version, Ct);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        Assert.Empty(result.Value.ItemIdentityMap);
        Assert.Empty(result.Value.FieldIdentityMap);
        contract.Publish();

        async Task RecordSampleErrorAsync(FormCatalog catalog, string description, string code)
        {
            using var response = await owner.PostAsJsonAsync($"{FormsTestData.Catalogs}/{catalog.Id:D}/approval", new { catalog.Version }, Ct);
            await AssertProblemAsync(response, HttpStatusCode.BadRequest, code);
            await contract.RecordAsync(description, "POST", Approval, response, Ct);
        }
    }

    [Fact]
    public async Task A_proposal_can_be_imported_without_activating_or_losing_its_provenance()
    {
        var (browser, organization, author) = await FormsTestData.BusinessAsync(factory, "Importar propuesta");
        using var owner = browser;
        var catalog = await SeedAsync(organization, author);
        var path = $"{FormsTestData.Catalogs}/{catalog.Id:D}";
        using var toPreview = ImportFile(catalog.Version);
        using var preview = await owner.PostAsync(path + "/imports/previews", toPreview, Ct);
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        var data = await preview.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var sha = data.GetProperty("sha256").GetString();
        Assert.NotNull(sha);

        using var apply = new HttpRequestMessage(HttpMethod.Post, path + "/imports") { Content = ImportFile(catalog.Version, sha) };
        apply.Headers.Add("Idempotency-Key", Guid.CreateVersion7().ToString("D"));
        using var imported = await owner.SendAsync(apply, Ct);
        Assert.Equal(HttpStatusCode.OK, imported.StatusCode);
        var after = await DetailAsync(owner, path);
        Assert.True(after.GetProperty("isProposal").GetBoolean());
        Assert.False(after.GetProperty("isActive").GetBoolean());
        Assert.Equal(RequestedAtUtc, after.GetProperty("proposal").GetProperty("requestedAtUtc").GetDateTime());
        Assert.Equal(1, after.GetProperty("itemCounts").GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Discard_requires_manage_and_only_removes_an_own_pending_catalog_and_its_options()
    {
        var contract = new ContractExampleRecorder("forms-catalog-discard-errors.json");
        var (browser, organization, author) = await FormsTestData.BusinessAsync(factory, "Descartar propuesta");
        using var owner = browser;
        using var reader = await FormsTestData.MemberAsync(factory, organization, Permissions.Forms.CatalogsRead);
        using var anonymous = FormsTestData.Client(factory);
        var (foreignBrowser, other, anotherAuthor) = await FormsTestData.BusinessAsync(factory, "Propuesta ajena");
        using var otherOwner = foreignBrowser;
        var own = await SeedAsync(organization, author, withItem: true);
        var foreign = await SeedAsync(other, anotherAuthor);
        var ordinary = await FormsTestData.CreateManualAsync(factory, organization, "Catálogo existente");
        var path = $"{FormsTestData.Catalogs}/{own.Id:D}";
        var target = $"{path}?version={own.Version}";

        var preview = await DetailAsync(owner, path + "/deletion");
        Assert.False(preview.GetProperty("canDelete").GetBoolean());
        Assert.Equal("PendingProposal", preview.GetProperty("reason").GetString());
        using var blocked = await owner.DeleteAsync($"{path}/deletion?version={own.Version}", Ct);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        var reason = await blocked.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("Forms.Catalog.DeletionBlocked", reason.GetProperty("code").GetString());
        Assert.Equal("PendingProposal", reason.GetProperty("reason").GetString());
        using var noVersion = await owner.DeleteAsync(path, Ct);
        await AssertProblemAsync(noVersion, HttpStatusCode.BadRequest, "Request.Invalid");
        using var notSignedIn = await anonymous.DeleteAsync(target, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, notSignedIn.StatusCode);
        using var forbidden = await reader.DeleteAsync(target, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        using var notFound = await owner.DeleteAsync($"{FormsTestData.Catalogs}/{foreign.Id:D}?version={foreign.Version}", Ct);
        await AssertProblemAsync(notFound, HttpStatusCode.NotFound, FormCatalogErrors.NotFoundCode);
        await contract.RecordAsync("Descartar un catálogo ajeno", "DELETE", Catalog, notFound, Ct);
        using var regular = await owner.DeleteAsync($"{FormsTestData.Catalogs}/{ordinary.Id:D}?version={ordinary.Version}", Ct);
        await AssertProblemAsync(regular, HttpStatusCode.Conflict, FormCatalogErrors.NotProposedCode);
        await contract.RecordAsync("Descartar como propuesta un catálogo que no está pendiente", "DELETE", Catalog, regular, Ct);
        using var stale = await owner.DeleteAsync($"{path}?version={own.Version + 1}", Ct);
        await AssertProblemAsync(stale, HttpStatusCode.Conflict, "General.ConcurrencyConflict");
        await contract.RecordAsync("Descartar con una versión que no coincide con el catálogo", "DELETE", Catalog, stale, Ct);
        using var discarded = await owner.DeleteAsync(target, Ct);
        Assert.Equal(HttpStatusCode.NoContent, discarded.StatusCode);
        using var gone = await owner.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(organization);
        var db = services.GetRequiredService<ApplicationDbContext>();
        Assert.False(await db.Set<FormCatalogItem>().AnyAsync(item => item.CatalogId == own.Id, Ct));
        var deletions = db.Set<AuditEntry>().Where(entry => entry.TenantId == organization
            && entry.EntityType == nameof(FormCatalog) && entry.Action == AuditAction.Deleted);
        Assert.False(await deletions.AnyAsync(entry => entry.EntityId == ordinary.Id, Ct));
        Assert.Equal(author, await deletions.Where(entry => entry.EntityId == own.Id).Select(entry => entry.ActorId).SingleAsync(Ct));
        contract.Publish();
    }

    [Fact]
    public async Task Creating_a_catalog_from_a_proposal_rejects_an_existing_name_missing_and_replaced_proposals()
    {
        var contract = new ContractExampleRecorder("forms-catalog-authoring-errors.json");
        var lookup = new FormDocumentAuthoringTests.HomeProposalLookup();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.RemoveAll<IAssistantProposalLookup>().AddSingleton<IAssistantProposalLookup>(lookup)));
        var (browser, organization, author) = await FormsTestData.BusinessAsync(factory, host, "Autoría de catálogos");
        using var owner = browser;
        await FormsTestData.CreateManualAsync(factory, organization, "Motivos de devolución");
        var proposal = lookup.Add(author, StructuredAuthoringKind.Catalog, """
            {"name":"Motivos de devolución","source":"Manual","valueType":"Text",
             "items":[{"localId":"rotura","code":"ROT","text":"Producto roto","isActive":true}]}
            """);

        await RecordAsync(proposal.Id, "Catálogo propuesto con un nombre que ya existe", HttpStatusCode.BadRequest, FormProposalErrors.NameInUseCode);
        await RecordAsync(Guid.NewGuid(), "Propuesta de catálogo inexistente", HttpStatusCode.NotFound, FormProposalErrors.NotFoundCode);
        lookup.Replace(proposal);
        await RecordAsync(proposal.Id, "Propuesta de catálogo reemplazada por otra", HttpStatusCode.Conflict, FormProposalErrors.ReplacedCode);
        contract.Publish();

        async Task RecordAsync(Guid id, string description, HttpStatusCode status, string code)
        {
            using var response = await FormsTestData.PostIdempotentAsync(owner, Authoring, new { proposal.TurnId, ProposalId = id });
            await AssertProblemAsync(response, status, code);
            await contract.RecordAsync(description, "POST", Authoring, response, Ct);
        }
    }

    private async Task<FormCatalog> SeedAsync(Guid organization, Guid author, FormCatalogFilters? filters = null, bool withItem = false,
        bool contacts = false, string? name = null)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(organization);
        var origin = new FormCatalogProposal(author, FormCatalogProposalChannel.Home, RequestedAtUtc);
        var catalog = filters switch
        {
            null => FormCatalog.CreateManual("Propuesta de proveedores", null, FormCatalogValueType.Text, origin),
            _ when contacts => FormCatalog.CreateContacts(name ?? "Propuesta de contactos", null, filters, origin),
            _ => FormCatalog.CreateMembers(name ?? "Propuesta de miembros", null, filters, origin),
        };
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var repository = services.GetRequiredService<IFormCatalogRepository>();
            repository.Add(catalog);
            if (withItem) repository.Add(FormCatalogItem.Create(catalog, 0, "A", "Uno", null, null, true, 0).Value);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        return catalog;
    }

    private static Task<JsonElement> DetailAsync(HttpClient client, string path) => client.GetFromJsonAsync<JsonElement>(path, Ct);

    private static MultipartFormDataContent ImportFile(uint version, string? sha = null)
    {
        var data = new MultipartFormDataContent();
        data.Add(new StringContent("Append"), "mode");
        data.Add(new StringContent(version.ToString(CultureInfo.InvariantCulture)), "version");
        data.Add(new ByteArrayContent("Código;Texto\r\nA;Proveedor A\r\n"u8.ToArray()), "file", "proveedores.csv");
        if (sha is not null) data.Add(new StringContent(sha), "sha256");
        return data;
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == status, $"{response.StatusCode}: {body}");
        using var problem = JsonDocument.Parse(body);
        Assert.Equal(code, problem.RootElement.GetProperty("code").GetString());
    }
}
