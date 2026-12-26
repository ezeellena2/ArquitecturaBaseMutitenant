using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using Microsoft.EntityFrameworkCore;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms.FormFolderTestData;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// Crear, editar, mover y borrar carpetas (E26). El recorrido graba <c>docs/contracts/examples/forms-folders.json</c>; las demás prueban
/// lo que se rompe con dos personas a la vez, con un aviso viejo, con un doble toque y con muchos vínculos.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormFolderCrudTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_folder_route_records_its_contract_from_a_real_run()
    {
        var (client, tenant, ownerId) = await FormsTestData.BusinessAsync(factory, "Carpetas E26");
        using var owner = client;
        var (otherClient, _, _) = await FormsTestData.BusinessAsync(factory, "Otra org carpetas");
        using var foreign = otherClient;
        using var catalogManager = await FormsTestData.MemberAsync(factory, tenant, Permissions.Forms.CatalogsManage, Permissions.Forms.CatalogsRead);

        var contract = new ContractExampleRecorder("forms-folders.json");

        // 1. Crear carpeta raíz con emoji personalizado + errores de creación
        using var createdRoot = await FormsTestData.PostIdempotentAsync(owner, Folders, new { name = "Ventas", icon = "💼" });
        Assert.Equal(HttpStatusCode.Created, createdRoot.StatusCode);
        var root = await contract.RecordAsync("Crear carpeta raíz", "POST", Folders, createdRoot, Ct);
        var rootId = IdOf(root);
        Assert.Equal("💼", root.GetProperty("icon").GetString());

        using var badCreate = await FormsTestData.PostIdempotentAsync(owner, Folders, new { name = "" });
        Assert.Equal(HttpStatusCode.BadRequest, badCreate.StatusCode);
        await contract.RecordAsync("Crear carpeta sin nombre", "POST", Folders, badCreate, Ct);

        using var badEmoji = await FormsTestData.PostIdempotentAsync(owner, Folders, new { name = "Mal ícono", icon = "abc" });
        Assert.Equal(HttpStatusCode.BadRequest, badEmoji.StatusCode);
        var badEmojiBody = await contract.RecordAsync("Crear carpeta con emoji inválido", "POST", Folders, badEmoji, Ct);
        Assert.Equal(FormFolderErrors.IconInvalidCode, badEmojiBody.GetProperty("code").GetString());

        using var dupRoot = await FormsTestData.PostIdempotentAsync(owner, Folders, new { name = "  ventas  " });
        Assert.Equal(HttpStatusCode.Conflict, dupRoot.StatusCode);
        var dupRootBody = await contract.RecordAsync("Crear carpeta con nombre repetido", "POST", Folders, dupRoot, Ct);
        Assert.Equal(FormFolderErrors.NameTakenCode, dupRootBody.GetProperty("code").GetString());

        using var missingParent = await FormsTestData.PostIdempotentAsync(owner, Folders, new { name = "Huérfana", parentFolderId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.NotFound, missingParent.StatusCode);
        await contract.RecordAsync("Crear subcarpeta con padre inexistente", "POST", Folders, missingParent, Ct);

        using var missingForm = await FormsTestData.PostIdempotentAsync(owner, Folders, new { name = "Con form ausente", formIds = new[] { Guid.NewGuid() } });
        Assert.Equal(HttpStatusCode.NotFound, missingForm.StatusCode);
        await contract.RecordAsync("Crear carpeta con formulario inexistente", "POST", Folders, missingForm, Ct);

        // 2. Subcarpeta con emoji propio + tercer nivel bloqueado
        var sub = await CreateFolderAsync(owner, "Presupuestos", rootId, "🧾");
        var subId = IdOf(sub);
        var subVersion = VersionOf(sub);
        Assert.Equal("🧾", sub.GetProperty("icon").GetString());

        using var thirdLevel = await FormsTestData.PostIdempotentAsync(owner, Folders, new { name = "Nivel 3", parentFolderId = subId });
        Assert.Equal(HttpStatusCode.Conflict, thirdLevel.StatusCode);
        var thirdBody = await contract.RecordAsync("Crear carpeta en tercer nivel", "POST", Folders, thirdLevel, Ct);
        Assert.Equal(FormFolderErrors.MaxDepthExceededCode, thirdBody.GetProperty("code").GetString());

        // 3. Crear otra raíz para mover / probar colisiones
        var ops = await CreateFolderAsync(owner, "Operaciones");
        var opsId = IdOf(ops);
        var opsVersion = VersionOf(ops);
        Assert.Equal(FormIcon.Folder, ops.GetProperty("icon").GetString());

        // 4. Crear formulario y catálogo y asignarlos
        var formId = IdOf(await CreateDraftFormAsync(owner, "Pedido comercial"));
        var catalog = await FormsTestData.CreateManualAsync(factory, tenant, "Sucursales", ("A", "Centro"));

        // Menú, panel, opciones, detalle y formularios asignables
        using var menuResp = await owner.GetAsync($"{Folders}/menu", Ct);
        Assert.Equal(HttpStatusCode.OK, menuResp.StatusCode);
        await contract.RecordAsync("Menú de carpetas", "GET", $"{Folders}/menu", menuResp, Ct);

        using var panelResp = await owner.GetAsync($"{Folders}/{rootId:D}/panel", Ct);
        Assert.Equal(HttpStatusCode.OK, panelResp.StatusCode);
        await contract.RecordAsync("Panel de carpeta raíz", "GET", $"{Folders}/{{id}}/panel", panelResp, Ct);

        using var panelMissing = await owner.GetAsync($"{Folders}/{subId:D}/panel", Ct);
        Assert.Equal(HttpStatusCode.NotFound, panelMissing.StatusCode);
        await contract.RecordAsync("Panel de subcarpeta o carpeta inexistente", "GET", $"{Folders}/{{id}}/panel", panelMissing, Ct);

        using var optionsResp = await owner.GetAsync($"{Folders}/options?page=1&pageSize=20", Ct);
        Assert.Equal(HttpStatusCode.OK, optionsResp.StatusCode);
        await contract.RecordAsync("Opciones de carpetas", "GET", $"{Folders}/options", optionsResp, Ct);

        using var optionsInvalid = await owner.GetAsync($"{Folders}/options?scope=invalid", Ct);
        Assert.Equal(HttpStatusCode.BadRequest, optionsInvalid.StatusCode);
        await contract.RecordAsync("Opciones con alcance inválido", "GET", $"{Folders}/options", optionsInvalid, Ct);

        using var detailResp = await owner.GetAsync($"{Folders}/{rootId:D}", Ct);
        Assert.Equal(HttpStatusCode.OK, detailResp.StatusCode);
        var detail = await contract.RecordAsync("Detalle de carpeta", "GET", $"{Folders}/{{id}}", detailResp, Ct);
        var rootVersion = VersionOf(detail);
        Assert.Equal(1, detail.GetProperty("subfolderCount").GetInt32());
        Assert.False(detail.GetProperty("canMove").GetBoolean());
        Assert.True(detail.GetProperty("canDelete").GetBoolean());

        using var detailForeign = await foreign.GetAsync($"{Folders}/{rootId:D}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, detailForeign.StatusCode);
        await contract.RecordAsync("Detalle de carpeta ajena", "GET", $"{Folders}/{{id}}", detailForeign, Ct);

        // 5. Editar carpeta + errores (validación, emoji inválido, 404, 409 versión, 409 nombre repetido)
        using var editOk = await owner.PutAsJsonAsync($"{Folders}/{opsId:D}", new { name = "Operaciones Sur", icon = "🏭", version = opsVersion }, Ct);
        Assert.Equal(HttpStatusCode.OK, editOk.StatusCode);
        opsVersion = VersionOf(await contract.RecordAsync("Editar carpeta", "PUT", $"{Folders}/{{id}}", editOk, Ct));

        using var editValidation = await owner.PutAsJsonAsync($"{Folders}/{opsId:D}", new { name = "", version = opsVersion }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, editValidation.StatusCode);
        await contract.RecordAsync("Editar carpeta sin nombre", "PUT", $"{Folders}/{{id}}", editValidation, Ct);

        using var editBadIcon = await owner.PutAsJsonAsync($"{Folders}/{opsId:D}", new { name = "Operaciones Sur", icon = "xx", version = opsVersion }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, editBadIcon.StatusCode);
        await contract.RecordAsync("Editar carpeta con emoji inválido", "PUT", $"{Folders}/{{id}}", editBadIcon, Ct);

        using var editMissing = await owner.PutAsJsonAsync($"{Folders}/{Guid.NewGuid():D}", new { name = "X", version = 1u }, Ct);
        Assert.Equal(HttpStatusCode.NotFound, editMissing.StatusCode);
        await contract.RecordAsync("Editar carpeta inexistente", "PUT", $"{Folders}/{{id}}", editMissing, Ct);

        using var editStale = await owner.PutAsJsonAsync($"{Folders}/{opsId:D}", new { name = "Vieja", version = opsVersion + 10 }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, editStale.StatusCode);
        await contract.RecordAsync("Editar carpeta con versión vieja", "PUT", $"{Folders}/{{id}}", editStale, Ct);

        using var editDup = await owner.PutAsJsonAsync($"{Folders}/{opsId:D}", new { name = "Ventas", version = opsVersion }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, editDup.StatusCode);
        await contract.RecordAsync("Editar carpeta a nombre repetido", "PUT", $"{Folders}/{{id}}", editDup, Ct);

        // 6. Mover carpeta + todos sus conflictos
        using var moveValidation = await MoveFolderAsync(owner, subId, Guid.Empty, subVersion);
        Assert.Equal(HttpStatusCode.BadRequest, moveValidation.StatusCode);
        await contract.RecordAsync("Mover carpeta con padre vacío inválido", "PUT", $"{Folders}/{{id}}/parent", moveValidation, Ct);

        using var moveBadIcon = await owner.PutAsJsonAsync($"{Folders}/{subId:D}/parent", new { parentFolderId = (Guid?)null, icon = "no", version = subVersion }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, moveBadIcon.StatusCode);
        await contract.RecordAsync("Mover carpeta con emoji inválido", "PUT", $"{Folders}/{{id}}/parent", moveBadIcon, Ct);

        using var moveMissing = await MoveFolderAsync(owner, Guid.NewGuid(), null, 1);
        Assert.Equal(HttpStatusCode.NotFound, moveMissing.StatusCode);
        await contract.RecordAsync("Mover carpeta inexistente", "PUT", $"{Folders}/{{id}}/parent", moveMissing, Ct);

        using var moveStale = await MoveFolderAsync(owner, subId, null, subVersion + 5);
        Assert.Equal(HttpStatusCode.Conflict, moveStale.StatusCode);
        await contract.RecordAsync("Mover carpeta con versión vieja", "PUT", $"{Folders}/{{id}}/parent", moveStale, Ct);

        using var moveIntoSelf = await MoveFolderAsync(owner, opsId, opsId, opsVersion);
        Assert.Equal(HttpStatusCode.Conflict, moveIntoSelf.StatusCode);
        await contract.RecordAsync("Mover carpeta adentro de sí misma", "PUT", $"{Folders}/{{id}}/parent", moveIntoSelf, Ct);

        using var moveMaxDepth = await MoveFolderAsync(owner, opsId, subId, opsVersion);
        Assert.Equal(HttpStatusCode.Conflict, moveMaxDepth.StatusCode);
        await contract.RecordAsync("Mover carpeta adentro de una subcarpeta", "PUT", $"{Folders}/{{id}}/parent", moveMaxDepth, Ct);

        using var moveHasSub = await MoveFolderAsync(owner, rootId, opsId, rootVersion);
        Assert.Equal(HttpStatusCode.Conflict, moveHasSub.StatusCode);
        var hasSubBody = await contract.RecordAsync("Mover carpeta con subcarpetas", "PUT", $"{Folders}/{{id}}/parent", moveHasSub, Ct);
        Assert.Equal(FormFolderErrors.HasSubfoldersCode, hasSubBody.GetProperty("code").GetString());

        using var moveOk = await MoveFolderAsync(owner, subId, opsId, subVersion);
        Assert.Equal(HttpStatusCode.OK, moveOk.StatusCode);
        subVersion = VersionOf(await contract.RecordAsync("Mover subcarpeta a otra raíz", "PUT", $"{Folders}/{{id}}/parent", moveOk, Ct));

        // Colisión de nombre al mover
        await CreateFolderAsync(owner, "Presupuestos");
        using var moveNameTaken = await MoveFolderAsync(owner, subId, null, subVersion);
        Assert.Equal(HttpStatusCode.Conflict, moveNameTaken.StatusCode);
        var moveNameTakenBody = await contract.RecordAsync("Mover carpeta con nombre repetido en destino", "PUT", $"{Folders}/{{id}}/parent", moveNameTaken, Ct);
        Assert.Equal(FormFolderErrors.NameTakenCode, moveNameTakenBody.GetProperty("code").GetString());

        // 7. Asignables + asignar formularios desde carpeta + errores
        using var listFormsOk = await owner.GetAsync($"{Folders}/{opsId:D}/forms?page=1&pageSize=10", Ct);
        Assert.Equal(HttpStatusCode.OK, listFormsOk.StatusCode);
        await contract.RecordAsync("Formularios asignables de carpeta", "GET", $"{Folders}/{{id}}/forms", listFormsOk, Ct);

        using var listFormsInvalid = await owner.GetAsync($"{Folders}/{opsId:D}/forms?pageSize=99", Ct);
        Assert.Equal(HttpStatusCode.BadRequest, listFormsInvalid.StatusCode);
        await contract.RecordAsync("Formularios asignables con paginado inválido", "GET", $"{Folders}/{{id}}/forms", listFormsInvalid, Ct);

        using var listFormsMissing = await owner.GetAsync($"{Folders}/{Guid.NewGuid():D}/forms", Ct);
        Assert.Equal(HttpStatusCode.NotFound, listFormsMissing.StatusCode);
        await contract.RecordAsync("Formularios asignables de carpeta inexistente", "GET", $"{Folders}/{{id}}/forms", listFormsMissing, Ct);

        // La raíz que recibió la subcarpeta avanzó: se vuelve a leer.
        opsVersion = await VersionAsync(owner, opsId);
        using var assignFolderFormsOk = await ChangeFormsAsync(owner, opsId, opsVersion, [formId]);
        Assert.Equal(HttpStatusCode.OK, assignFolderFormsOk.StatusCode);
        opsVersion = VersionOf(await contract.RecordAsync("Asignar formularios desde carpeta", "PUT", $"{Folders}/{{id}}/forms", assignFolderFormsOk, Ct));

        using var assignFolderFormsBad = await owner.PutAsJsonAsync($"{Folders}/{opsId:D}/forms", new { addFormIds = new[] { formId } }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, assignFolderFormsBad.StatusCode);
        await contract.RecordAsync("Asignar formularios sin versión", "PUT", $"{Folders}/{{id}}/forms", assignFolderFormsBad, Ct);

        using var assignFolderFormsMissingFolder = await ChangeFormsAsync(owner, Guid.NewGuid(), 1, []);
        Assert.Equal(HttpStatusCode.NotFound, assignFolderFormsMissingFolder.StatusCode);
        await contract.RecordAsync("Asignar formularios en carpeta inexistente", "PUT", $"{Folders}/{{id}}/forms", assignFolderFormsMissingFolder, Ct);

        using var assignFolderFormsMissingForm = await ChangeFormsAsync(owner, opsId, opsVersion, [Guid.NewGuid()]);
        Assert.Equal(HttpStatusCode.NotFound, assignFolderFormsMissingForm.StatusCode);
        await contract.RecordAsync("Asignar formulario inexistente desde carpeta", "PUT", $"{Folders}/{{id}}/forms", assignFolderFormsMissingForm, Ct);

        using var assignFolderFormsStale = await ChangeFormsAsync(owner, opsId, opsVersion + 7, []);
        Assert.Equal(HttpStatusCode.Conflict, assignFolderFormsStale.StatusCode);
        await contract.RecordAsync("Asignar formularios con versión vieja", "PUT", $"{Folders}/{{id}}/forms", assignFolderFormsStale, Ct);

        // 8. Asignar carpetas a un formulario y a un catálogo
        const string formFolders = FormsTestData.Forms + "/{id}/folders";
        using var getFormFoldersOk = await owner.GetAsync($"{FormPath(formId)}/folders", Ct);
        Assert.Equal(HttpStatusCode.OK, getFormFoldersOk.StatusCode);
        var formRev = RevisionOf(await contract.RecordAsync("Leer carpetas de un formulario", "GET", formFolders, getFormFoldersOk, Ct));

        using var getFormFoldersMissing = await owner.GetAsync($"{FormPath(Guid.NewGuid())}/folders", Ct);
        Assert.Equal(HttpStatusCode.NotFound, getFormFoldersMissing.StatusCode);
        await contract.RecordAsync("Leer carpetas de formulario inexistente", "GET", formFolders, getFormFoldersMissing, Ct);

        using var putFormFoldersOk = await AssignAsync(owner, FormPath(formId), formRev, opsId, subId);
        Assert.Equal(HttpStatusCode.OK, putFormFoldersOk.StatusCode);
        var newFormRev = RevisionOf(await contract.RecordAsync("Asignar carpetas a formulario", "PUT", formFolders, putFormFoldersOk, Ct));

        using var putFormFoldersBad = await AssignAsync(owner, FormPath(formId), "");
        Assert.Equal(HttpStatusCode.BadRequest, putFormFoldersBad.StatusCode);
        await contract.RecordAsync("Asignar carpetas a formulario sin revisión", "PUT", formFolders, putFormFoldersBad, Ct);

        using var putFormFoldersMissingFolder = await AssignAsync(owner, FormPath(formId), newFormRev, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.NotFound, putFormFoldersMissingFolder.StatusCode);
        await contract.RecordAsync("Asignar carpeta inexistente a formulario", "PUT", formFolders, putFormFoldersMissingFolder, Ct);

        using var putFormFoldersMissingForm = await AssignAsync(owner, FormPath(Guid.NewGuid()), newFormRev);
        Assert.Equal(HttpStatusCode.NotFound, putFormFoldersMissingForm.StatusCode);
        await contract.RecordAsync("Asignar carpetas a formulario inexistente", "PUT", formFolders, putFormFoldersMissingForm, Ct);

        using var putFormFoldersStale = await AssignAsync(owner, FormPath(formId), formRev, opsId);
        Assert.Equal(HttpStatusCode.Conflict, putFormFoldersStale.StatusCode);
        await contract.RecordAsync("Asignar carpetas a formulario con revisión vieja", "PUT", formFolders, putFormFoldersStale, Ct);

        // Catálogo por quien solo tiene formcatalogs.manage
        const string catalogFolders = FormsTestData.Catalogs + "/{id}/folders";
        using var getCatFoldersOk = await catalogManager.GetAsync($"{CatalogPath(catalog.Id)}/folders", Ct);
        Assert.Equal(HttpStatusCode.OK, getCatFoldersOk.StatusCode);
        var catRev = RevisionOf(await contract.RecordAsync("Leer carpetas de un catálogo", "GET", catalogFolders, getCatFoldersOk, Ct));

        using var getCatFoldersMissing = await catalogManager.GetAsync($"{CatalogPath(Guid.NewGuid())}/folders", Ct);
        Assert.Equal(HttpStatusCode.NotFound, getCatFoldersMissing.StatusCode);
        await contract.RecordAsync("Leer carpetas de catálogo inexistente", "GET", catalogFolders, getCatFoldersMissing, Ct);

        using var putCatFoldersOk = await AssignAsync(catalogManager, CatalogPath(catalog.Id), catRev, opsId, subId);
        Assert.Equal(HttpStatusCode.OK, putCatFoldersOk.StatusCode);
        var newCatRev = RevisionOf(await contract.RecordAsync("Asignar carpetas a catálogo", "PUT", catalogFolders, putCatFoldersOk, Ct));

        using var putCatFoldersBad = await AssignAsync(catalogManager, CatalogPath(catalog.Id), "");
        Assert.Equal(HttpStatusCode.BadRequest, putCatFoldersBad.StatusCode);
        await contract.RecordAsync("Asignar carpetas a catálogo sin revisión", "PUT", catalogFolders, putCatFoldersBad, Ct);

        using var putCatFoldersMissingFolder = await AssignAsync(catalogManager, CatalogPath(catalog.Id), newCatRev, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.NotFound, putCatFoldersMissingFolder.StatusCode);
        await contract.RecordAsync("Asignar carpeta inexistente a catálogo", "PUT", catalogFolders, putCatFoldersMissingFolder, Ct);

        using var putCatFoldersMissingCat = await AssignAsync(catalogManager, CatalogPath(Guid.NewGuid()), newCatRev);
        Assert.Equal(HttpStatusCode.NotFound, putCatFoldersMissingCat.StatusCode);
        await contract.RecordAsync("Asignar carpetas a catálogo inexistente", "PUT", catalogFolders, putCatFoldersMissingCat, Ct);

        using var putCatFoldersStale = await AssignAsync(catalogManager, CatalogPath(catalog.Id), catRev);
        Assert.Equal(HttpStatusCode.Conflict, putCatFoldersStale.StatusCode);
        await contract.RecordAsync("Asignar carpetas a catálogo con revisión vieja", "PUT", catalogFolders, putCatFoldersStale, Ct);

        // 9. Errores InvalidFilter en los 5 listados
        foreach (var (name, path) in new[]
        {
            ("Listado forms filtro inválido", FormsTestData.Forms),
            ("Listado overview filtro inválido", FormsTestData.Forms + "/overview"),
            ("Listado entry filtro inválido", FormsTestData.Forms + "/entry"),
            ("Listado pending filtro inválido", FormsTestData.Forms + "/pending"),
            ("Listado catalogs filtro inválido", FormsTestData.Catalogs),
        })
        {
            using var invalidFilter = await owner.GetAsync($"{path}?folderId={opsId:D}&withoutFolder=true", Ct);
            Assert.Equal(HttpStatusCode.BadRequest, invalidFilter.StatusCode);
            var body = await contract.RecordAsync(name, "GET", path, invalidFilter, Ct);
            Assert.Equal(FormFolderErrors.InvalidFilterCode, body.GetProperty("code").GetString());
        }

        // 10. Carpeta del sistema: protegida al mover y al borrar, también después de renombrarla
        var (sysId, sysVersion) = await SeedSystemFolderAsync(factory, tenant, "ARCA", "arca");
        using (var renamed = await owner.PutAsJsonAsync($"{Folders}/{sysId:D}", new { name = "Impuestos", icon = "📑", version = sysVersion }, Ct))
            sysVersion = VersionOf(await ReadAsync(renamed));
        var system = await DetailAsync(owner, sysId);
        Assert.Equal(("Impuestos", "📑", "arca"), (system.GetProperty("name").GetString(), system.GetProperty("icon").GetString(), system.GetProperty("systemKey").GetString()));

        using var moveSys = await MoveFolderAsync(owner, sysId, rootId, sysVersion);
        Assert.Equal(HttpStatusCode.Conflict, moveSys.StatusCode);
        await contract.RecordAsync("Mover carpeta del sistema", "PUT", $"{Folders}/{{id}}/parent", moveSys, Ct);

        using var deleteSys = await DeleteFolderAsync(owner, sysId, sysVersion);
        Assert.Equal(HttpStatusCode.Conflict, deleteSys.StatusCode);
        await contract.RecordAsync("Borrar carpeta del sistema", "DELETE", $"{Folders}/{{id}}", deleteSys, Ct);

        using var deleteBad = await owner.DeleteAsync($"{Folders}/{opsId:D}", Ct);
        Assert.Equal(HttpStatusCode.BadRequest, deleteBad.StatusCode);
        await contract.RecordAsync("Borrar carpeta sin versión", "DELETE", $"{Folders}/{{id}}", deleteBad, Ct);

        using var deleteMissing = await DeleteFolderAsync(owner, Guid.NewGuid(), 1);
        Assert.Equal(HttpStatusCode.NotFound, deleteMissing.StatusCode);
        await contract.RecordAsync("Borrar carpeta inexistente", "DELETE", $"{Folders}/{{id}}", deleteMissing, Ct);

        using var deleteStale = await DeleteFolderAsync(owner, opsId, 999999);
        Assert.Equal(HttpStatusCode.Conflict, deleteStale.StatusCode);
        await contract.RecordAsync("Borrar carpeta con versión vieja", "DELETE", $"{Folders}/{{id}}", deleteStale, Ct);

        // 11. Borrar raíz con subcarpeta borra ambas y sus vínculos, pero conserva formulario y catálogo
        var latestOps = await DetailAsync(owner, opsId);
        Assert.Equal((1, 1, 1), CountsOf(latestOps));
        using var deleteRootWithSub = await DeleteFolderAsync(owner, opsId, VersionOf(latestOps));
        Assert.Equal(HttpStatusCode.NoContent, deleteRootWithSub.StatusCode);

        using var subGone = await owner.GetAsync($"{Folders}/{subId:D}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, subGone.StatusCode);
        Assert.Empty(FolderIdsOf(await AssignedAsync(owner, FormPath(formId))));
        Assert.Empty(FolderIdsOf(await AssignedAsync(owner, CatalogPath(catalog.Id))));

        // 12. Los errores de carpeta de /templates/{id}/use
        const string usePath = FormsTestData.Forms + "/templates/{id}/use";
        var (templateId, systemTemplateId) = await SeedPublishedTemplatesAsync(factory, ownerId);

        using var useMissingFolder = await FormsTestData.PostIdempotentAsync(owner, $"{FormsTestData.Forms}/templates/{templateId:D}/use",
            new { name = "Copia fallida", prefix = "CPF", folderId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.NotFound, useMissingFolder.StatusCode);
        await contract.RecordAsync("Usar plantilla con carpeta inexistente", "POST", usePath, useMissingFolder, Ct);

        using var useWrongSystemDest = await FormsTestData.PostIdempotentAsync(owner, $"{FormsTestData.Forms}/templates/{systemTemplateId:D}/use",
            new { name = "Copia ARCA", prefix = "ARC", folderId = rootId });
        Assert.Equal(HttpStatusCode.Conflict, useWrongSystemDest.StatusCode);
        await contract.RecordAsync("Usar plantilla estándar en carpeta ajena al sistema", "POST", usePath, useWrongSystemDest, Ct);

        await SeedSystemFolderAsync(factory, tenant, "Nexo", "otra");
        var clashingTemplateId = await PublishTemplateAsync(factory, ownerId, "Plantilla Nexo", "PNX", "nexo");
        using var useNameTaken = await FormsTestData.PostIdempotentAsync(owner, $"{FormsTestData.Forms}/templates/{clashingTemplateId:D}/use",
            new { name = "Copia Nexo", prefix = "CNX" });
        Assert.Equal(HttpStatusCode.Conflict, useNameTaken.StatusCode);
        await contract.RecordAsync("Usar plantilla estándar con el nombre de su carpeta tomado por otra del sistema", "POST", usePath, useNameTaken, Ct);

        // 13. Tope de 500 carpetas en una organización aparte: con lugar para una sola, dos a la vez no pasan las dos
        var (fullClient, fullTenant, _) = await FormsTestData.BusinessAsync(factory, "Org al tope de carpetas");
        using var fullOwner = fullClient;
        await SeedManyFoldersAsync(factory, fullTenant, FormFolder.MaxPerOrganization - 1);
        var last = await Task.WhenAll(FormsTestData.PostIdempotentAsync(fullOwner, Folders, new { name = "Última de Ana" }),
            FormsTestData.PostIdempotentAsync(fullOwner, Folders, new { name = "Última de Beto" }));
        using (last[0])
        using (last[1])
            Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], last.Select(response => response.StatusCode).Order());

        using var limitPost = await FormsTestData.PostIdempotentAsync(fullOwner, Folders, new { name = "Carpeta 501" });
        Assert.Equal(HttpStatusCode.Conflict, limitPost.StatusCode);
        var limitBody = await contract.RecordAsync("Crear carpeta superando el tope de 500", "POST", Folders, limitPost, Ct);
        Assert.Equal(FormFolderErrors.LimitReachedCode, limitBody.GetProperty("code").GetString());

        using var limitTemplate = await FormsTestData.PostIdempotentAsync(fullOwner, $"{FormsTestData.Forms}/templates/{systemTemplateId:D}/use",
            new { name = "Copia ARCA tope", prefix = "ART" });
        Assert.Equal(HttpStatusCode.Conflict, limitTemplate.StatusCode);
        await contract.RecordAsync("Usar plantilla estándar al tope de 500 carpetas", "POST", usePath, limitTemplate, Ct);

        contract.Publish();
    }

    [Fact]
    public async Task A_name_is_taken_in_its_level_whatever_its_case_spaces_or_accents_form_and_free_in_another()
    {
        var (client, _, _) = await FormsTestData.BusinessAsync(factory, "Nombres de carpeta");
        using var owner = client;
        var rootId = IdOf(await CreateFolderAsync(owner, "Atención al Público"));
        foreach (var name in new[] { "atención al público", "  ATENCIÓN   AL PÚBLICO ", "Atencio\u0301n al Pu\u0301blico" })
        {
            using var repeated = await FormsTestData.PostIdempotentAsync(owner, Folders, new { name });
            await AssertProblemAsync(repeated, HttpStatusCode.Conflict, FormFolderErrors.NameTakenCode);
        }

        // Adentro de una carpeta es otro nivel. Al sacarla o al renombrar otra raíz vuelve a chocar.
        var inside = await CreateFolderAsync(owner, "ATENCIÓN AL PÚBLICO", rootId);
        using var movedOut = await MoveFolderAsync(owner, IdOf(inside), null, VersionOf(inside));
        await AssertProblemAsync(movedOut, HttpStatusCode.Conflict, FormFolderErrors.NameTakenCode);
        var other = await CreateFolderAsync(owner, "Otra");
        using var renamed = await owner.PutAsJsonAsync($"{Folders}/{IdOf(other):D}", new { name = "atencio\u0301n  al público", version = VersionOf(other) }, Ct);
        await AssertProblemAsync(renamed, HttpStatusCode.Conflict, FormFolderErrors.NameTakenCode);
    }

    [Fact]
    public async Task Two_people_creating_the_same_folder_at_once_leave_one()
    {
        var hold = new CommitHold(context => context.ChangeTracker.Entries<FormFolder>().Any());
        await using var host = factory.WithWebHostBuilder(hold.Install);
        var (client, _, _) = await FormsTestData.BusinessAsync(factory, host, "Altas a la vez");
        using var owner = client;

        var (first, second) = await RaceAsync(hold, host.Services,
            () => FormsTestData.PostIdempotentAsync(owner, Folders, new { name = "Compras" }),
            () => FormsTestData.PostIdempotentAsync(owner, Folders, new { name = "COMPRAS" }));

        using (first)
        using (second)
        {
            await ReadAsync(first, HttpStatusCode.Created);
            await AssertProblemAsync(second, HttpStatusCode.Conflict, FormFolderErrors.NameTakenCode);
        }

        var menu = await owner.GetFromJsonAsync<JsonElement>($"{Folders}/menu", Ct);
        Assert.Equal("Compras", Assert.Single(menu.GetProperty("folders").EnumerateArray()).GetProperty("name").GetString());
    }

    /// <summary>Cada cambio dice qué carpeta entra en cuál: juntos harían un ciclo o un tercer nivel, y separados son válidos.</summary>
    [Theory]
    [InlineData("A>B", "B>A")]
    [InlineData("B>C", "A>B")]
    [InlineData("nueva>A", "A>B")]
    public async Task Two_changes_of_the_tree_at_once_never_leave_a_cycle_or_a_third_level(string firstChange, string secondChange)
    {
        var hold = new CommitHold(context => context.ChangeTracker.Entries<FormFolder>().Any());
        await using var host = factory.WithWebHostBuilder(hold.Install);
        var (client, _, _) = await FormsTestData.BusinessAsync(factory, host, "Movimientos a la vez");
        using var owner = client;
        var folders = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var name in new[] { "A", "B", "C" }) folders[name] = await CreateFolderAsync(owner, name);

        var (first, second) = await RaceAsync(hold, host.Services, () => ChangeAsync(firstChange), () => ChangeAsync(secondChange));

        using (first)
        using (second)
        {
            Assert.True(first.IsSuccessStatusCode, await first.Content.ReadAsStringAsync(Ct));
            Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        }

        var options = await owner.GetFromJsonAsync<JsonElement>($"{Folders}/options?pageSize=20", Ct);
        var parents = options.GetProperty("items").EnumerateArray().ToDictionary(IdOf, ParentOf);
        Assert.Single(parents, folder => folder.Value is not null);
        Assert.All(parents.Values.OfType<Guid>(), parentId => Assert.Null(parents[parentId]));

        Task<HttpResponseMessage> ChangeAsync(string change)
        {
            var names = change.Split('>');
            var parentFolderId = IdOf(folders[names[1]]);
            return folders.TryGetValue(names[0], out var child)
                ? MoveFolderAsync(owner, IdOf(child), parentFolderId, VersionOf(child))
                : FormsTestData.PostIdempotentAsync(owner, Folders, new { name = names[0], parentFolderId });
        }

        static Guid? ParentOf(JsonElement option) =>
            option.GetProperty("parentFolderId") is { ValueKind: JsonValueKind.String } parent ? parent.GetGuid() : null;
    }

    [Fact]
    public async Task A_root_is_not_deleted_with_a_notice_read_before_something_was_added_inside()
    {
        var (client, tenant, ownerId) = await FormsTestData.BusinessAsync(factory, "Aviso viejo");
        using var owner = client;
        var rootId = IdOf(await CreateFolderAsync(owner, "Ventas"));
        var subId = IdOf(await CreateFolderAsync(owner, "Visitas", rootId));
        var form = FormPath(IdOf(await CreateDraftFormAsync(owner, "Visita")));
        var otherFormId = IdOf(await CreateDraftFormAsync(owner, "Reclamo"));
        var catalog = CatalogPath((await FormsTestData.CreateManualAsync(factory, tenant, "Zonas", ("N", "Norte"))).Id);
        var (templateId, _) = await SeedPublishedTemplatesAsync(factory, ownerId);
        var loose = await CreateFolderAsync(owner, "Suelta");

        // Lo que otra persona suma entre que se lee el aviso y se confirma el borrado, por cada camino.
        (string Name, Func<Task<HttpResponseMessage>> AddAsync)[] additions =
        [
            ("crear una subcarpeta", () => FormsTestData.PostIdempotentAsync(owner, Folders, new { name = "Mayoristas", parentFolderId = rootId })),
            ("mover una carpeta adentro", () => MoveFolderAsync(owner, IdOf(loose), rootId, VersionOf(loose))),
            ("sumar un formulario desde la subcarpeta", async () => await ChangeFormsAsync(owner, subId, await VersionAsync(owner, subId), [otherFormId])),
            ("sumar la subcarpeta desde el formulario", async () => await AssignAsync(owner, form, RevisionOf(await AssignedAsync(owner, form)), subId)),
            ("sumar la subcarpeta desde el catálogo", async () => await AssignAsync(owner, catalog, RevisionOf(await AssignedAsync(owner, catalog)), subId)),
            ("copiar una plantilla en la subcarpeta", () => FormsTestData.PostIdempotentAsync(owner,
                $"{FormsTestData.Forms}/templates/{templateId:D}/use", new { name = "Copia", prefix = "CPA", folderId = subId })),
        ];
        foreach (var (name, addAsync) in additions)
        {
            var notice = await DetailAsync(owner, rootId);
            using (var added = await addAsync())
                Assert.True(added.IsSuccessStatusCode, $"{name}: {await added.Content.ReadAsStringAsync(Ct)}");
            Assert.NotEqual(CountsOf(notice), CountsOf(await DetailAsync(owner, rootId)));

            using var deleted = await DeleteFolderAsync(owner, rootId, VersionOf(notice));
            Assert.True(deleted.StatusCode == HttpStatusCode.Conflict, $"{name}: borró con el aviso viejo.");
            await AssertProblemAsync(deleted, HttpStatusCode.Conflict, "General.ConcurrencyConflict");
        }

        var latest = await DetailAsync(owner, rootId);
        Assert.Equal((3, 3, 1), CountsOf(latest));
        using var accepted = await DeleteFolderAsync(owner, rootId, VersionOf(latest));
        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);
    }

    [Fact]
    public async Task Deleting_a_root_costs_the_same_with_twenty_links_or_four_hundred_and_keeps_every_form_and_catalog()
    {
        var recorder = new RequestSqlRecorder();
        await using var host = recorder.Attach(factory);
        var (client, tenant, _) = await FormsTestData.BusinessAsync(factory, host, "Raíz con muchos vínculos");
        using var owner = client;
        var catalog = await FormsTestData.CreateManualAsync(factory, tenant, "Zonas", ("N", "Norte"));
        var commands = new List<int>();
        foreach (var (name, prefix, links) in new[] { ("Pocos", "POC", 20), ("Muchos", "MUC", 400) })
        {
            var root = FormFolder.Create(null, name).Value;
            FormFolder[] subfolders = [.. Enumerable.Range(1, 20).Select(number => FormFolder.Create(root.Id, $"Subcarpeta {number:D2}").Value)];
            FormDefinition[] forms = [.. Enumerable.Range(1, links / subfolders.Length).Select(number => FormDefinition.Create($"{name} {number}",
                $"{prefix}{number}", FormAudience.Employees, "Enviar", [new(null, FormQuestionType.ShortText, "Nota", null, false, 80, null, null,
                    null, null, null, [])], []).Value)];
            var nowUtc = new DateTime(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc);
            await SaveAsync(factory, tenant, [root, .. subfolders, .. forms, .. forms.Select(form => FormDefinitionState.Create(form.Id)),
                .. subfolders.SelectMany(folder => forms.Select(form => FormFolderForm.Create(folder.Id, form.Id, nowUtc, null))),
                .. subfolders.Select(folder => FormFolderCatalog.Create(folder.Id, catalog.Id, nowUtc, null))]);

            var version = await VersionAsync(owner, root.Id);
            recorder.Take();
            using var deleted = await DeleteFolderAsync(owner, root.Id, version);
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
            var folderCommands = recorder.Take().Where(command => command.Sql.Contains("\"FormFolder", StringComparison.Ordinal)).ToArray();
            Assert.DoesNotContain(folderCommands, command => command.Sql.Contains("\"FormFolderForms\"", StringComparison.Ordinal)
                || command.Sql.Contains("\"FormFolderCatalogs\"", StringComparison.Ordinal));
            commands.Add(folderCommands.Length);
        }

        Assert.Equal(commands[0], commands[1]);
        Assert.Equal((0, 0, 0), await InTenantAsync(factory, tenant, async db => (await db.Set<FormFolder>().CountAsync(Ct),
            await db.Set<FormFolderForm>().CountAsync(Ct), await db.Set<FormFolderCatalog>().CountAsync(Ct))));
        Assert.Equal((21, 1), await InTenantAsync(factory, tenant, async db => (await db.Set<FormDefinition>().CountAsync(Ct),
            await db.Set<FormCatalog>().CountAsync(Ct))));
    }

    [Fact]
    public async Task A_double_tap_with_the_same_key_creates_one_folder()
    {
        var (client, _, _) = await FormsTestData.BusinessAsync(factory, "Doble toque");
        using var owner = client;
        var formId = IdOf(await CreateDraftFormAsync(owner, "Parte de obra"));
        var key = Guid.NewGuid();
        var body = new { name = "Obras", formIds = new[] { formId } };

        // El segundo toque llega con el primero en curso o ya terminado.
        var taps = await Task.WhenAll(FormsTestData.PostIdempotentAsync(owner, Folders, body, key),
            FormsTestData.PostIdempotentAsync(owner, Folders, body, key));
        using (taps[0])
        using (taps[1])
        {
            Assert.Contains(taps, response => response.StatusCode == HttpStatusCode.Created);
            Assert.All(taps, response => Assert.True(response.StatusCode is HttpStatusCode.Created or HttpStatusCode.Conflict));
        }

        using var retried = await FormsTestData.PostIdempotentAsync(owner, Folders, body, key);
        var folderId = IdOf(await ReadAsync(retried, HttpStatusCode.Created));
        var menu = await owner.GetFromJsonAsync<JsonElement>($"{Folders}/menu", Ct);
        Assert.Equal(folderId, IdOf(Assert.Single(menu.GetProperty("folders").EnumerateArray())));
        Assert.Equal([folderId], FolderIdsOf(await AssignedAsync(owner, FormPath(formId))));

        using var changed = await FormsTestData.PostIdempotentAsync(owner, Folders, new { name = "Otras obras" }, key);
        await AssertProblemAsync(changed, HttpStatusCode.UnprocessableEntity, "Request.IdempotencyKeyReused");
    }

    /// <summary>Lo que dice el aviso de borrar: subcarpetas, formularios y catálogos de todo el árbol.</summary>
    private static (int Subfolders, int Forms, int Catalogs) CountsOf(JsonElement detail) => (detail.GetProperty("subfolderCount").GetInt32(),
        detail.GetProperty("formCount").GetInt32(), detail.GetProperty("catalogCount").GetInt32());
}
