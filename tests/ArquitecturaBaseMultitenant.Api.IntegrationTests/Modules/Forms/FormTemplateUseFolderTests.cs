using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Forms;
using Microsoft.EntityFrameworkCore;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms.FormFolderTestData;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>Dónde queda la copia de una plantilla de la biblioteca (E26): en la carpeta elegida o en la del sistema, si es estándar.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormTemplateUseFolderTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_double_tap_leaves_one_copy_in_the_chosen_folder_and_the_audit_says_which()
    {
        var (client, tenant, ownerId) = await FormsTestData.BusinessAsync(factory, "Copia en una carpeta");
        using var owner = client;
        var (templateId, _) = await SeedPublishedTemplatesAsync(factory, ownerId);
        var rootId = IdOf(await CreateFolderAsync(owner, "Ventas"));
        var subId = IdOf(await CreateFolderAsync(owner, "Visitas", rootId));
        var before = (Root: await VersionAsync(owner, rootId), Sub: await VersionAsync(owner, subId));
        var key = Guid.NewGuid();
        var body = new { name = "Mi copia", prefix = "MIC", folderId = subId };

        // El segundo toque llega con el primero en curso o ya terminado.
        var taps = await Task.WhenAll(UseAsync(owner, templateId, body, key), UseAsync(owner, templateId, body, key));
        using (taps[0])
        using (taps[1])
        {
            Assert.Contains(taps, response => response.StatusCode == HttpStatusCode.Created);
            Assert.All(taps, response => Assert.True(response.StatusCode is HttpStatusCode.Created or HttpStatusCode.Conflict));
        }

        using var retried = await UseAsync(owner, templateId, body, key);
        var formId = IdOf(await ReadAsync(retried, HttpStatusCode.Created));
        Assert.Equal([subId], FolderIdsOf(await AssignedAsync(owner, FormPath(formId))));
        Assert.Equal(1, await CountCopiesAsync(tenant, templateId));
        Assert.NotEqual(before.Root, await VersionAsync(owner, rootId));
        Assert.NotEqual(before.Sub, await VersionAsync(owner, subId));

        // La misma clave con otro destino es otro pedido.
        using var elsewhere = await UseAsync(owner, templateId, new { name = "Mi copia", prefix = "MIC", folderId = rootId }, key);
        await AssertProblemAsync(elsewhere, HttpStatusCode.UnprocessableEntity, "Request.IdempotencyKeyReused");

        var changes = Assert.Single(await InTenantAsync(factory, tenant, db => db.Set<AuditEntry>().AsNoTracking()
            .Where(entry => entry.EntityType == nameof(FormDefinition) && entry.EntityId == formId && entry.Action == AuditAction.Updated)
            .Select(entry => entry.Changes).ToListAsync(Ct)));
        using var data = JsonDocument.Parse(changes);
        var assigned = Assert.Single(data.RootElement.EnumerateObject());
        Assert.Equal("FoldersAssigned", assigned.Name);
        Assert.Equal(subId, Assert.Single(assigned.Value.GetProperty("addedFolderIds").EnumerateArray()).GetGuid());
    }

    [Fact]
    public async Task A_folder_deleted_while_the_copy_waits_leaves_no_copy()
    {
        var hold = new CommitHold(context => Deletes(context, nameof(FormFolder)));
        await using var host = factory.WithWebHostBuilder(hold.Install);
        var (client, tenant, ownerId) = await FormsTestData.BusinessAsync(factory, host, "Carpeta borrada en el medio");
        using var owner = client;
        var (templateId, _) = await SeedPublishedTemplatesAsync(factory, ownerId);
        var folder = await CreateFolderAsync(owner, "Ventas");

        var (deleted, used) = await RaceAsync(hold, host.Services,
            () => DeleteFolderAsync(owner, IdOf(folder), VersionOf(folder)),
            () => UseAsync(owner, templateId, new { name = "Mi copia", prefix = "MIC", folderId = IdOf(folder) }));

        using (deleted)
        using (used)
        {
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
            await AssertProblemAsync(used, HttpStatusCode.NotFound, FormFolderErrors.NotFoundCode);
        }

        Assert.Equal(0, await CountCopiesAsync(tenant, templateId));
    }

    [Fact]
    public async Task Two_first_copies_of_a_standard_share_one_system_folder_and_the_next_finds_it_renamed()
    {
        var hold = new CommitHold(context => context.ChangeTracker.Entries<FormFolder>().Any());
        await using var host = factory.WithWebHostBuilder(hold.Install);
        var (client, _, ownerId) = await FormsTestData.BusinessAsync(factory, host, "Copias de un estándar");
        using var owner = client;
        var (_, standardId) = await SeedPublishedTemplatesAsync(factory, ownerId);

        var (first, second) = await RaceAsync(hold, host.Services,
            () => UseAsync(owner, standardId, new { name = "Factura", prefix = "FAC" }),
            () => UseAsync(owner, standardId, new { name = "Remito", prefix = "REM" }));

        Guid[] formIds;
        using (first)
        using (second)
            formIds = [IdOf(await ReadAsync(first, HttpStatusCode.Created)), IdOf(await ReadAsync(second, HttpStatusCode.Created))];
        var menu = await owner.GetFromJsonAsync<JsonElement>($"{Folders}/menu", Ct);
        var system = Assert.Single(menu.GetProperty("folders").EnumerateArray());
        Assert.Equal(("ARCA", "arca"), (system.GetProperty("name").GetString(), system.GetProperty("systemKey").GetString()));
        foreach (var formId in formIds) Assert.Equal([IdOf(system)], FolderIdsOf(await AssignedAsync(owner, FormPath(formId))));

        using (var renamed = await owner.PutAsJsonAsync($"{Folders}/{IdOf(system):D}", new { name = "Impuestos", version = VersionOf(system) }, Ct))
            await ReadAsync(renamed);
        using var third = await UseAsync(owner, standardId, new { name = "Recibo", prefix = "REC" });
        var thirdId = IdOf(await ReadAsync(third, HttpStatusCode.Created));
        Assert.Equal([IdOf(system)], FolderIdsOf(await AssignedAsync(owner, FormPath(thirdId))));
    }

    [Fact]
    public async Task A_destination_that_cannot_be_used_leaves_neither_a_copy_nor_a_folder()
    {
        var (client, tenant, ownerId) = await FormsTestData.BusinessAsync(factory, "Destinos rechazados");
        using var owner = client;
        var (otherClient, _, _) = await FormsTestData.BusinessAsync(factory, "Dueña de la carpeta ajena");
        using var foreign = otherClient;
        var foreignFolderId = IdOf(await CreateFolderAsync(foreign, "Ventas"));
        var ownFolderId = IdOf(await CreateFolderAsync(owner, "Ventas"));
        var (templateId, standardId) = await SeedPublishedTemplatesAsync(factory, ownerId);
        // La organización renombró una carpeta del sistema con el nombre con el que nacería la de otro estándar.
        var (renamedId, _) = await SeedSystemFolderAsync(factory, tenant, "Nexo", "otra");
        var clashingId = await PublishTemplateAsync(factory, ownerId, "Plantilla Nexo", "PNX", "nexo");

        using var fromAnother = await UseAsync(owner, templateId, new { name = "Copia", prefix = "CPA", folderId = foreignFolderId });
        await AssertProblemAsync(fromAnother, HttpStatusCode.NotFound, FormFolderErrors.NotFoundCode);
        using var notItsOwn = await UseAsync(owner, standardId, new { name = "Copia", prefix = "CPA", folderId = ownFolderId });
        await AssertProblemAsync(notItsOwn, HttpStatusCode.Conflict, FormFolderErrors.SystemDestinationRequiredCode);
        using var nameTaken = await UseAsync(owner, clashingId, new { name = "Copia", prefix = "CPA" });
        var problem = await ReadAsync(nameTaken, HttpStatusCode.Conflict);
        Assert.Equal(FormFolderErrors.NameTakenCode, problem.GetProperty("code").GetString());
        // El campo es el destino: en esa pantalla «name» es el nombre del formulario.
        Assert.Equal("folderId", Assert.Single(problem.GetProperty("errors").EnumerateObject()).Name);

        Assert.Equal(0, await CountCopiesAsync(tenant, templateId, standardId, clashingId));
        var menu = await owner.GetFromJsonAsync<JsonElement>($"{Folders}/menu", Ct);
        Assert.Equal(new[] { ownFolderId, renamedId }.Order(), menu.GetProperty("folders").EnumerateArray().Select(IdOf).Order());
    }

    private Task<int> CountCopiesAsync(Guid tenantId, params Guid[] templateIds) => InTenantAsync(factory, tenantId, db =>
        db.Set<FormDefinition>().CountAsync(form => form.SourceTemplateId != null && templateIds.Contains(form.SourceTemplateId.Value), Ct));

    private static Task<HttpResponseMessage> UseAsync(HttpClient client, Guid templateId, object body, Guid? key = null) =>
        FormsTestData.PostIdempotentAsync(client, $"{FormsTestData.Forms}/templates/{templateId:D}/use", body, key);
}
