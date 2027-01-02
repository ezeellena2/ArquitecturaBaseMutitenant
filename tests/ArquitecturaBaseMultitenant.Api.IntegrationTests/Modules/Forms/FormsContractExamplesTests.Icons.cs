using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>Alta y retiro del emoji sin cambiar el nombre ni permitir que una pantalla vieja pise el cambio.</summary>
public sealed partial class FormsContractExamplesTests
{
    private async Task RecordIconExamplesAsync()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Emojis del taller");
        using var owner = client;
        const string FormName = "Inscripción al taller";
        const string CatalogName = "Materiales del taller";
        var formId = FormFolderTestData.IdOf(await FormFolderTestData.CreateDraftFormAsync(owner, FormName));
        var catalog = await FormsTestData.CreateManualAsync(factory, tenantId, CatalogName, ("P", "Papel"));
        await RecordIconChangesAsync(owner, FormsTestData.Forms, formId, FormName, "formulario");
        await RecordIconChangesAsync(owner, Root, catalog.Id, CatalogName, "catálogo");

        var now = new DateTime(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc);
        var (published, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Control anterior", "ANT", 0, now);
        using var deactivate = await owner.PostAsync($"{FormsTestData.Forms}/{published}/deactivation", null, Ct);
        Assert.True(deactivate.IsSuccessStatusCode);
        var inactive = FormCatalog.CreateManual("Archivo", null, FormCatalogValueType.Text);
        inactive.Deactivate();
        var pending = FormCatalog.CreateManual("Sugerencias", null, FormCatalogValueType.Text,
            new FormCatalogProposal(ownerId, FormCatalogProposalChannel.Home, now));
        await FormFolderTestData.SaveAsync(factory, tenantId, inactive, pending);
        await RecordBlockedAsync(FormsTestData.Forms, published, "Formulario dado de baja", FormDefinitionErrors.AlreadyDeactivatedCode);
        await RecordBlockedAsync(Root, inactive.Id, "Catálogo dado de baja", FormCatalogErrors.InactiveCode);
        await RecordBlockedAsync(Root, pending.Id, "Catálogo por aprobar", FormCatalogErrors.ApprovalPendingCode);

        async Task RecordBlockedAsync(string root, Guid id, string title, string code)
        {
            var detail = await owner.GetFromJsonAsync<JsonElement>($"{root}/{id}", Ct);
            Assert.False(detail.TryGetProperty("iconEditingEnabled", out var flag) && flag.GetBoolean());
            var body = new { icon = "📋", expectedIcon = (string?)null, version = detail.GetProperty("version").GetUInt32() };
            using var response = await owner.PutAsJsonAsync($"{root}/{id}/icon", body, Ct);
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            var error = await _recorder.RecordAsync($"{title} sin cambio de emoji", "PUT", root + "/{id}/icon", response, Ct);
            Assert.Equal(code, error.GetProperty("code").GetString());
        }
    }

    private async Task RecordIconChangesAsync(HttpClient owner, string root, Guid id, string name, string kind)
    {
        var path = root + "/{id}/icon";
        var detail = await owner.GetFromJsonAsync<JsonElement>($"{root}/{id}", Ct);
        var version = detail.GetProperty("version").GetUInt32();
        var add = new { icon = "📋", expectedIcon = (string?)null, version };
        await RecordAsync("Dos emojis", id, add with { icon = "📋📋" }, HttpStatusCode.BadRequest);
        await RecordAsync("Recurso inexistente", Guid.NewGuid(), add, HttpStatusCode.NotFound);
        var saved = await RecordAsync("Agregar emoji", id, add, HttpStatusCode.OK);
        Assert.Equal(add.icon, saved.GetProperty("icon").GetString());
        await RecordAsync("Versión anterior", id, add with { icon = "📝" }, HttpStatusCode.Conflict);
        var updated = await owner.GetFromJsonAsync<JsonElement>($"{root}/{id}", Ct);
        Assert.Equal(add.icon, updated.GetProperty("icon").GetString());
        var remove = new { icon = (string?)null, expectedIcon = add.icon, version = saved.GetProperty("version").GetUInt32() };
        await RecordAsync("Quitar emoji", id, remove, HttpStatusCode.OK);
        var final = await owner.GetFromJsonAsync<JsonElement>($"{root}/{id}", Ct);
        Assert.Equal(name, final.GetProperty("name").GetString());
        Assert.False(final.TryGetProperty("icon", out _));

        async Task<JsonElement> RecordAsync(string title, Guid target, object body, HttpStatusCode status)
        {
            using var response = await owner.PutAsJsonAsync($"{root}/{target}/icon", body, Ct);
            Assert.Equal(status, response.StatusCode);
            return await _recorder.RecordAsync($"{title} ({kind})", "PUT", path, response, Ct);
        }
    }
}
