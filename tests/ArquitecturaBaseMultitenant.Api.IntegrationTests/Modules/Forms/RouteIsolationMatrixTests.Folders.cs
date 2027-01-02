using System.Globalization;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy;

// Las rutas de carpetas con un identificador (E26): con el de otra organización tienen que responder igual que con uno que no existe.
public sealed partial class RouteIsolationMatrixTests
{
    private const string FolderRoot = DefinitionsRoot + "/folders";

    /// <summary>
    /// Las carpetas (E26): la ajena en cada ruta y lo propio mezclado con lo ajeno, que tampoco deja nada a medias. Van con la versión y la
    /// revisión de verdad: con otras, un 409 taparía que el dato ajeno pasó.
    /// </summary>
    private static void AddFolderCases(Dictionary<string, RouteCase> cases)
    {
        const string folder = FolderRoot + "/{id:guid}";
        foreach (var tail in new[] { "", "/panel", "/forms" })
            cases["GET " + folder + tail] = Foreign(w => Business(Theirs(w) + tail));
        cases["PUT " + folder] = Foreign(w => Business(Theirs(w), new { name = "Matriz", version = Version(w, "forms.folder") }));
        cases["DELETE " + folder] = Foreign(w => Business($"{Theirs(w)}?version={Version(w, "forms.folder")}"));
        cases["PUT " + folder + "/parent"] = Foreign(
            w => Business($"{FolderRoot}/{w.B("forms.subfolder")}/parent",
                new { parentFolderId = (Guid?)null, version = Version(w, "forms.subfolder") }),
            w => Business(Ours(w) + "/parent", new { parentFolderId = w.B("forms.folder"), version = Version(w, "forms.own-folder") }));
        cases["PUT " + folder + "/forms"] = Foreign(
            w => Business(Theirs(w) + "/forms", new { version = Version(w, "forms.folder"), addFormIds = new[] { w.A("forms.definition") } }),
            w => Business(Ours(w) + "/forms",
                new { version = Version(w, "forms.own-folder"), addFormIds = new[] { w.A("forms.definition"), w.B("forms.definition") } }));

        foreach (var (root, element) in new[] { (DefinitionsRoot, "forms.definition"), (FormsRoot, "forms.catalog") })
        {
            cases[$"GET {root}/{{id:guid}}/folders"] = Foreign(w => Business($"{root}/{w.B(element)}/folders"));
            cases[$"PUT {root}/{{id:guid}}/folders"] = Foreign(
                w => Business($"{root}/{w.B(element)}/folders", Change(w.Foreign["forms.folder"], w.A("forms.folder"))),
                w => Business($"{root}/{w.A(element)}/folders", Change(w.A("forms.folder"), w.A("forms.folder"), w.B("forms.folder"))));
            // El emoji (KAN-882) busca el recurso antes de comparar la versión: uno ajeno da 404 y nunca un 409.
            cases[$"PUT {root}/{{id:guid}}/icon"] = Foreign(
                w => Business($"{root}/{w.B(element)}/icon", new { icon = "📎", expectedIcon = (string?)null, version = 1u }));
        }

        static string Theirs(World w) => $"{FolderRoot}/{w.B("forms.folder")}";
        static string Ours(World w) => $"{FolderRoot}/{w.A("forms.folder")}";
        static uint Version(World w, string name) => uint.Parse(w.ForeignText[name + ".version"], CultureInfo.InvariantCulture);
        static object Change(Guid current, params Guid[] desired) =>
            new { revision = FormFolderMembershipRevision.Compute([current]), folderIds = desired };
    }

    /// <summary>En cada organización, una raíz con su formulario y su catálogo; en la ajena, también una subcarpeta.</summary>
    private static async Task SeedFolderCasesAsync(World world)
    {
        var own = FormFolder.Create(null, "Matriz propia").Value;
        await FormFolderTestData.SaveAsync(world.Factory, world.OrganizationA, own,
            FormFolderForm.Create(own.Id, world.A("forms.definition"), FormsRecordsStartUtc, world.OwnerA.UserId),
            FormFolderCatalog.Create(own.Id, world.A("forms.catalog"), FormsRecordsStartUtc, world.OwnerA.UserId));
        var root = FormFolder.Create(null, world.OrganizationMark).Value;
        var sub = FormFolder.Create(root.Id, world.OrganizationMark + " interna").Value;
        await FormFolderTestData.SaveAsync(world.Factory, world.OrganizationB, root, sub,
            FormFolderForm.Create(root.Id, world.B("forms.definition"), FormsRecordsStartUtc, world.OwnerB.UserId),
            FormFolderCatalog.Create(root.Id, world.B("forms.catalog"), FormsRecordsStartUtc, world.OwnerB.UserId));

        world.Own["forms.folder"] = own.Id;
        (world.Foreign["forms.folder"], world.Foreign["forms.subfolder"]) = (root.Id, sub.Id);
        foreach (var (name, folder) in new[] { ("forms.own-folder", own), ("forms.folder", root), ("forms.subfolder", sub) })
            world.ForeignText[name + ".version"] = folder.Version.ToString(CultureInfo.InvariantCulture);
        world.OpenDoors.AddRange([
            (Caller.Business, $"{FolderRoot}/{own.Id}/panel"),
            (Caller.Business, $"{DefinitionsRoot}/{world.A("forms.definition")}/folders"),
            (Caller.Business, $"{FormsRoot}/{world.A("forms.catalog")}/folders"),
        ]);
        world.SeededTables.AddRange(["tenant.FormFolders", "tenant.FormFolderForms", "tenant.FormFolderCatalogs"]);
    }
}
