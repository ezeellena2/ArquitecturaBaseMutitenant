using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms.FormFolderTestData;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// Las tres rutas que cambian qué hay en cada carpeta (E26): desde la carpeta, desde el formulario y desde el catálogo. Prueban a dos
/// personas a la vez, los borrados que se cruzan, los topes y lo que queda en la auditoría.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormFolderAssignmentTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task What_each_route_returns_serves_the_next_request_and_a_request_without_changes_leaves_no_trace()
    {
        var (client, tenant, _) = await FormsTestData.BusinessAsync(factory, "Pedidos encadenados");
        using var owner = client;
        var rootId = IdOf(await CreateFolderAsync(owner, "Ventas"));
        var subId = IdOf(await CreateFolderAsync(owner, "Visitas", rootId));
        var formId = IdOf(await CreateDraftFormAsync(owner, "Visita"));
        var otherFormId = IdOf(await CreateDraftFormAsync(owner, "Reclamo"));
        var catalog = await FormsTestData.CreateManualAsync(factory, tenant, "Zonas", ("N", "Norte"));

        // Desde la carpeta, dos tandas seguidas con la versión que devolvió la anterior, como un cliente que agrega de a 200.
        var version = await VersionAsync(owner, subId);
        foreach (var added in new[] { formId, otherFormId })
        {
            using var response = await ChangeFormsAsync(owner, subId, version, [added]);
            var returned = VersionOf(await ReadAsync(response));
            Assert.NotEqual(version, returned);
            Assert.Equal(returned, await VersionAsync(owner, subId));
            version = returned;
        }

        // Desde el formulario y desde el catálogo, con la revisión que devolvió el pedido anterior.
        foreach (var element in new[] { FormPath(formId), CatalogPath(catalog.Id) })
        {
            using var first = await AssignAsync(owner, element, RevisionOf(await AssignedAsync(owner, element)), subId, rootId, subId);
            var assigned = await ReadAsync(first);
            Assert.Equal(new[] { rootId, subId }.Order(), FolderIdsOf(assigned));
            Assert.Equal((await AssignedAsync(owner, element)).GetRawText(), assigned.GetRawText());
            using var next = await AssignAsync(owner, element, RevisionOf(assigned), rootId);
            Assert.Equal([rootId], FolderIdsOf(await ReadAsync(next)));
        }

        // Pedir lo que ya está, o sacar lo que no está, no avanza ninguna versión ni deja auditoría.
        var before = (Root: await VersionAsync(owner, rootId), Sub: await VersionAsync(owner, subId), Audits: await CountAuditsAsync(tenant));
        using (var same = await ChangeFormsAsync(owner, subId, before.Sub, [otherFormId], formId))
            Assert.Equal(before.Sub, VersionOf(await ReadAsync(same)));
        foreach (var element in new[] { FormPath(formId), CatalogPath(catalog.Id) })
            using (var same = await AssignAsync(owner, element, RevisionOf(await AssignedAsync(owner, element)), rootId))
                await ReadAsync(same);
        Assert.Equal(before, (await VersionAsync(owner, rootId), await VersionAsync(owner, subId), await CountAuditsAsync(tenant)));
    }

    /// <summary>
    /// Quien guarda segundo eligió mirando un formulario suelto: si las dos entraran, quedaría en las dos carpetas y ninguna persona lo
    /// eligió así. El primero puede llegar desde el formulario, desde la carpeta o al crear una carpeta con él.
    /// </summary>
    [Theory]
    [InlineData("formulario")]
    [InlineData("carpeta")]
    [InlineData("alta de carpeta")]
    public async Task Two_people_choosing_different_folders_for_a_loose_form_do_not_mix(string firstFrom)
    {
        var hold = new CommitHold(context => context.ChangeTracker.Entries<FormFolderForm>().Any());
        await using var host = factory.WithWebHostBuilder(hold.Install);
        var (client, _, _) = await FormsTestData.BusinessAsync(factory, host, "Dos personas asignan");
        using var owner = client;
        var sales = await CreateFolderAsync(owner, "Ventas");
        var financeId = IdOf(await CreateFolderAsync(owner, "Finanzas"));
        var formId = IdOf(await CreateDraftFormAsync(owner, "Visita"));
        var loose = RevisionOf(await AssignedAsync(owner, FormPath(formId)));

        var (first, second) = await RaceAsync(hold, host.Services,
            () => firstFrom switch
            {
                "formulario" => AssignAsync(owner, FormPath(formId), loose, IdOf(sales)),
                "carpeta" => ChangeFormsAsync(owner, IdOf(sales), VersionOf(sales), [formId]),
                _ => FormsTestData.PostIdempotentAsync(owner, Folders, new { name = "Obras", formIds = new[] { formId } }),
            },
            () => AssignAsync(owner, FormPath(formId), loose, financeId));

        using (first)
        using (second)
        {
            Assert.True(first.IsSuccessStatusCode, await first.Content.ReadAsStringAsync(Ct));
            await AssertProblemAsync(second, HttpStatusCode.Conflict, "General.ConcurrencyConflict");
        }

        Assert.NotEqual(financeId, Assert.Single(FolderIdsOf(await AssignedAsync(owner, FormPath(formId)))));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Assigning_and_deleting_a_catalog_at_once_never_leaves_a_link_to_nothing(bool assignFirst)
    {
        var hold = new CommitHold(context => assignFirst
            ? context.ChangeTracker.Entries<FormFolderCatalog>().Any()
            : Deletes(context, nameof(FormCatalog)));
        await using var host = factory.WithWebHostBuilder(builder => InstallWithDeletableCatalogs(hold, builder));
        var (client, tenant, _) = await FormsTestData.BusinessAsync(factory, host, "Asignar y borrar un catálogo");
        using var owner = client;
        var folderId = IdOf(await CreateFolderAsync(owner, "Contabilidad"));
        var catalog = await FormsTestData.CreateManualAsync(factory, tenant, "Centros de costo", ("A", "Casa central"));
        var path = CatalogPath(catalog.Id);
        var loose = RevisionOf(await AssignedAsync(owner, path));

        var (first, second) = assignFirst
            ? await RaceAsync(hold, host.Services, AssignCatalogAsync, DeleteCatalogAsync)
            : await RaceAsync(hold, host.Services, DeleteCatalogAsync, AssignCatalogAsync);

        using (first)
        using (second)
        {
            var (assigned, deleted) = assignFirst ? (first, second) : (second, first);
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
            if (assignFirst) await ReadAsync(assigned);
            else await AssertProblemAsync(assigned, HttpStatusCode.NotFound, FormCatalogErrors.NotFoundCode);
        }

        Assert.Equal((0, 0), await InTenantAsync(factory, tenant, async db => (await db.Set<FormCatalog>().CountAsync(Ct),
            await db.Set<FormFolderCatalog>().CountAsync(Ct))));
        Assert.Equal(0, (await DetailAsync(owner, folderId)).GetProperty("catalogCount").GetInt32());

        Task<HttpResponseMessage> AssignCatalogAsync() => AssignAsync(owner, path, loose, folderId);
        Task<HttpResponseMessage> DeleteCatalogAsync() => owner.DeleteAsync($"{path}/deletion?version={catalog.Version}", Ct);
    }

    /// <summary>
    /// Si la carpeta se borra primero, lo de adentro se borra igual. Al revés, quien iba a borrar la carpeta leyó un aviso que ya no es
    /// cierto y tiene que volver a leerlo.
    /// </summary>
    [Theory]
    [InlineData(nameof(FormCatalog), true)]
    [InlineData(nameof(FormDefinition), true)]
    [InlineData(nameof(FormCatalog), false)]
    [InlineData(nameof(FormDefinition), false)]
    public async Task Deleting_a_folder_and_something_in_it_at_once_only_asks_again_when_the_notice_got_old(string element, bool folderFirst)
    {
        var hold = new CommitHold(context => Deletes(context, folderFirst ? nameof(FormFolder) : element));
        await using var host = factory.WithWebHostBuilder(builder => InstallWithDeletableCatalogs(hold, builder));
        var (client, tenant, _) = await FormsTestData.BusinessAsync(factory, host, "Borrar la carpeta y lo de adentro");
        using var owner = client;
        var folderId = IdOf(await CreateFolderAsync(owner, "Contabilidad"));
        string path, deletion;
        if (element == nameof(FormCatalog))
        {
            var catalog = await FormsTestData.CreateManualAsync(factory, tenant, "Centros de costo", ("A", "Casa central"));
            path = CatalogPath(catalog.Id);
            deletion = $"{path}/deletion?version={catalog.Version}";
        }
        else
        {
            var form = await CreateDraftFormAsync(owner, "Rendición");
            path = FormPath(IdOf(form));
            deletion = $"{path}?version={VersionOf(form)}";
        }

        using (var assigned = await AssignAsync(owner, path, RevisionOf(await AssignedAsync(owner, path)), folderId)) await ReadAsync(assigned);
        var version = await VersionAsync(owner, folderId);

        var (first, second) = folderFirst
            ? await RaceAsync(hold, host.Services, DeleteWithNoticeAsync, DeleteElementAsync)
            : await RaceAsync(hold, host.Services, DeleteElementAsync, DeleteWithNoticeAsync);

        using (first)
        using (second)
        {
            Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
            if (folderFirst) await ReadAsync(second, HttpStatusCode.NoContent);
            else await AssertProblemAsync(second, HttpStatusCode.Conflict, "General.ConcurrencyConflict");
        }

        using var gone = await owner.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
        if (folderFirst) return;
        using var retried = await DeleteFolderAsync(owner, folderId, await VersionAsync(owner, folderId));
        Assert.Equal(HttpStatusCode.NoContent, retried.StatusCode);

        Task<HttpResponseMessage> DeleteWithNoticeAsync() => DeleteFolderAsync(owner, folderId, version);
        Task<HttpResponseMessage> DeleteElementAsync() => owner.DeleteAsync(deletion, Ct);
    }

    [Fact]
    public async Task A_request_over_the_limit_or_with_something_foreign_is_refused_whole()
    {
        var (client, tenant, _) = await FormsTestData.BusinessAsync(factory, "Pedidos rechazados enteros");
        using var owner = client;
        var (otherClient, _, _) = await FormsTestData.BusinessAsync(factory, "Organización ajena");
        using var foreign = otherClient;
        var foreignFolderId = IdOf(await CreateFolderAsync(foreign, "Ventas"));
        var foreignFormId = IdOf(await CreateDraftFormAsync(foreign, "Visita ajena"));
        var folderId = IdOf(await CreateFolderAsync(owner, "Ventas"));
        var formId = IdOf(await CreateDraftFormAsync(owner, "Visita"));
        var catalog = await FormsTestData.CreateManualAsync(factory, tenant, "Zonas", ("N", "Norte"));
        var version = await VersionAsync(owner, folderId);
        var audits = await CountAuditsAsync(tenant);

        using (var tooMany = await ChangeFormsAsync(owner, folderId, version, [.. Enumerable.Range(0, 201).Select(_ => Guid.NewGuid())]))
            await AssertProblemAsync(tooMany, HttpStatusCode.BadRequest, "Validation.Failed");
        // Dice cuáles faltan, para que la pantalla los saque de lo elegido, sin distinguir uno ajeno de uno que no existe.
        using (var mixed = await ChangeFormsAsync(owner, folderId, version, [formId, foreignFormId]))
        {
            await AssertProblemAsync(mixed, HttpStatusCode.NotFound, FormDefinitionErrors.NotFoundCode);
            Assert.Equal([foreignFormId], await MissingFormIdsAsync(mixed));
        }

        using (var created = await FormsTestData.PostIdempotentAsync(owner, Folders, new { name = "Obras", formIds = new[] { formId, foreignFormId } }))
        {
            await AssertProblemAsync(created, HttpStatusCode.NotFound, FormDefinitionErrors.NotFoundCode);
            Assert.Equal([foreignFormId], await MissingFormIdsAsync(created));
        }

        foreach (var element in new[] { FormPath(formId), CatalogPath(catalog.Id) })
        {
            var revision = RevisionOf(await AssignedAsync(owner, element));
            using var tooManyFolders = await AssignAsync(owner, element, revision, [.. Enumerable.Range(0, 501).Select(_ => Guid.NewGuid())]);
            await AssertProblemAsync(tooManyFolders, HttpStatusCode.BadRequest, "Validation.Failed");
            using var mixedFolders = await AssignAsync(owner, element, revision, folderId, foreignFolderId);
            await AssertProblemAsync(mixedFolders, HttpStatusCode.NotFound, FormFolderErrors.NotFoundCode);
            Assert.Empty(FolderIdsOf(await AssignedAsync(owner, element)));
        }

        // Nada de lo rechazado dejó rastro, y sacar un formulario ajeno no toca nada.
        using (var removed = await ChangeFormsAsync(owner, folderId, version, [], foreignFormId))
            Assert.Equal(version, VersionOf(await ReadAsync(removed)));
        Assert.Equal(audits, await CountAuditsAsync(tenant));
        var menu = await owner.GetFromJsonAsync<JsonElement>($"{Folders}/menu", Ct);
        Assert.Equal(folderId, IdOf(Assert.Single(menu.GetProperty("folders").EnumerateArray())));

        // Repetir un identificador es pedirlo una vez.
        using var repeated = await ChangeFormsAsync(owner, folderId, version, [formId, formId]);
        await ReadAsync(repeated);
        Assert.Equal(1, (await DetailAsync(owner, folderId)).GetProperty("directFormCount").GetInt32());
    }

    [Fact]
    public async Task A_form_in_fifty_folders_locks_them_all_in_one_trip()
    {
        var recorder = new RequestSqlRecorder();
        await using var host = recorder.Attach(factory);
        var (client, tenant, _) = await FormsTestData.BusinessAsync(factory, host, "Un formulario en cincuenta carpetas");
        using var owner = client;
        var form = FormPath(IdOf(await CreateDraftFormAsync(owner, "Visita")));
        await SeedManyFoldersAsync(factory, tenant, 50);
        var folderIds = await InTenantAsync(factory, tenant, db => db.Set<FormFolder>().Select(folder => folder.Id).ToArrayAsync(Ct));
        using var all = await AssignAsync(owner, form, RevisionOf(await AssignedAsync(owner, form)), folderIds);
        var assigned = await ReadAsync(all);

        recorder.Take();
        using var one = await AssignAsync(owner, form, RevisionOf(assigned), folderIds[1..]);
        await ReadAsync(one);

        var commands = recorder.Take();
        Assert.Single(commands, command => command.Sql.Contains("\"FormFolders\"", StringComparison.Ordinal)
            && command.Sql.Contains("FOR UPDATE", StringComparison.Ordinal));
        Assert.Single(commands, command => command.Sql.Contains("pg_advisory_xact_lock", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_audit_says_what_changed_in_the_folders_and_counts_each_deletion_once()
    {
        var (client, tenant, _) = await FormsTestData.BusinessAsync(factory, "Auditoría de carpetas");
        using var owner = client;
        var formId = IdOf(await CreateDraftFormAsync(owner, "Parte de obra"));
        var otherFormId = IdOf(await CreateDraftFormAsync(owner, "Remito"));
        var catalog = await FormsTestData.CreateManualAsync(factory, tenant, "Obras", ("A", "Torre Norte"));
        var folderId = IdOf(await CreateFolderAsync(owner, "Obras", null, null, formId));
        using (var fromFolder = await ChangeFormsAsync(owner, folderId, await VersionAsync(owner, folderId), [otherFormId], formId))
            await ReadAsync(fromFolder);
        foreach (var element in new[] { FormPath(formId), CatalogPath(catalog.Id) })
            using (var fromElement = await AssignAsync(owner, element, RevisionOf(await AssignedAsync(owner, element)), folderId))
                await ReadAsync(fromElement);
        using (var deleted = await DeleteFolderAsync(owner, folderId, await VersionAsync(owner, folderId)))
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/organization/audit?period=all&limit=50");
        request.Headers.AcceptLanguage.ParseAdd("es-AR");
        using var audit = await owner.SendAsync(request, Ct);
        string[] texts = [.. (await ReadAsync(audit)).GetProperty("items").EnumerateArray().Select(entry => entry.GetProperty("actionText").GetString()!)
            .Where(text => text.Contains("carpeta", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];
        Assert.Equal(
            [
                "Borró una carpeta",
                "Cambió las carpetas de un catálogo",
                "Cambió las carpetas de un formulario",
                "Cambió los formularios de una carpeta",
                "Cambió los formularios de una carpeta",
                "Creó una carpeta",
            ],
            texts);

        // Los datos dicen cuáles: qué salió y qué entró.
        var changes = await InTenantAsync(factory, tenant, db => db.Set<AuditEntry>().AsNoTracking()
            .Where(entry => entry.EntityId == folderId && entry.Action == AuditAction.Updated)
            .OrderByDescending(entry => entry.Id).Select(entry => entry.Changes).FirstAsync(Ct));
        using var data = JsonDocument.Parse(changes);
        var moved = Assert.Single(data.RootElement.EnumerateObject()).Value;
        Assert.Equal((1, 1), (moved.GetProperty("addedCount").GetInt32(), moved.GetProperty("removedCount").GetInt32()));
        Assert.Equal(otherFormId, Assert.Single(moved.GetProperty("addedFormIds").EnumerateArray()).GetGuid());
        Assert.Equal(formId, Assert.Single(moved.GetProperty("removedFormIds").EnumerateArray()).GetGuid());
    }

    private static async Task<Guid[]> MissingFormIdsAsync(HttpResponseMessage response) =>
        [.. (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty(FormDefinitionErrors.MissingFormIdsKey).EnumerateArray().Select(id => id.GetGuid())];

    private Task<int> CountAuditsAsync(Guid tenantId) => InTenantAsync(factory, tenantId, db => db.Set<AuditEntry>().CountAsync(Ct));

    /// <summary>
    /// Suma al host la pausa y la condición que solo cumple Development, sin la que ningún catálogo se borra: la lectura es la de siempre
    /// y dice que este tiene su historia completa.
    /// </summary>
    private static void InstallWithDeletableCatalogs(CommitHold hold, IWebHostBuilder builder)
    {
        hold.Install(builder);
        builder.ConfigureTestServices(services =>
        {
            services.AddScoped<FormCatalogDeletionReader>();
            services.Replace(ServiceDescriptor.Scoped<IFormCatalogDeletionReader>(provider =>
                new CompleteHistoryReader(provider.GetRequiredService<FormCatalogDeletionReader>())));
        });
    }

    private sealed class CompleteHistoryReader(FormCatalogDeletionReader inner) : IFormCatalogDeletionReader
    {
        public async Task<FormCatalogDeletionRow?> FindAsync(Guid catalogId, CancellationToken ct) =>
            await inner.FindAsync(catalogId, ct) is { } row ? row with { HasEligibleHistory = true } : null;
    }
}
