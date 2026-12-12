using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// El papel de un campo (E16, B6): se guarda y se lee en el detalle del catálogo, y un campo que usa un filtro por destinatario del
/// borrador no se quita ni cambia de papel, tipo o fuente (lección 1), con el motivo de la pregunta del filtro. Los filtros se
/// escriben a mano en el jsonb, como los deja la B7.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormCatalogFieldRoleTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_field_used_by_a_filter_is_not_removed_nor_changes_its_role_type_or_source_but_keeps_its_name_open()
    {
        var (ownerClient, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Papel en uso");
        using var owner = ownerClient;
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("N", "Norte"));
        var other = await FormsTestData.CreateManualAsync(factory, tenantId, "Rubros", ("F", "Frío"));
        var clients = await FormsTestData.CreateManualAsync(factory, tenantId, "Clientes",
        [
            new FormCatalogFieldInput(null, "f1", "cuit", "CUIT", FormCatalogFieldType.Text, null, false, false, null, null, null),
            new FormCatalogFieldInput(null, "f2", "zona", "Zona", FormCatalogFieldType.Catalog, zones.Id, false, false, null, null, null,
                FormCatalogFieldRole.Filter),
        ], [("C1", "Acme")]);
        var cuitId = clients.Fields[0].Id;
        var zoneId = clients.Fields[1].Id;
        Assert.Equal(FormCatalogFieldRole.Filter, clients.Fields[1].Role);

        using var created = await PostIdempotentAsync(owner, FormsTestData.Forms, new
        {
            name = "Visitas",
            audience = "Employees",
            submitLabel = "Enviar",
            questions = new object[] { new { type = "Choice", label = "Cliente", required = true, catalogId = clients.Id } },
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var form = await created.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var formId = form.GetProperty("id").GetGuid();
        var questionId = form.GetProperty("questions")[0].GetProperty("fieldId").GetGuid();
        await AdminExecuteAsync(tenantId, """
            UPDATE tenant."FormDefinitions" SET "Draft" = jsonb_set("Draft", '{questions,0,recipientFilters}', @filters::jsonb)
            WHERE "Id" = @form
            """, ("filters", $$"""[{"fieldId": "{{zoneId:D}}", "mode": "recipient", "personDataId": "{{Guid.NewGuid():D}}"}]"""),
            ("form", formId));

        // El detalle dice el papel y que lo usa la pregunta del filtro.
        var detail = await owner.GetFromJsonAsync<JsonElement>($"{FormsTestData.Catalogs}/{clients.Id}", Ct);
        var zoneDetail = detail.GetProperty("fields")[1];
        Assert.Equal("Filter", zoneDetail.GetProperty("role").GetString());
        Assert.True(zoneDetail.GetProperty("inUse").GetBoolean());
        Assert.Equal(questionId, Assert.Single(zoneDetail.GetProperty("usedIn").EnumerateArray()).GetProperty("fieldId").GetGuid());
        Assert.False(detail.GetProperty("fields")[0].GetProperty("inUse").GetBoolean());

        object Zone(string name = "Zona", string type = "Catalog", Guid? source = null, string role = "Filter") =>
            new
            {
                id = zoneId,
                key = "zona",
                name,
                type,
                sourceCatalogId = type == "Catalog" ? source ?? zones.Id : (Guid?)null,
                required = false,
                unique = false,
                role
            };
        object Cuit() => new { id = cuitId, key = "cuit", name = "CUIT", type = "Text", required = false, unique = false };
        Task<HttpResponseMessage> SaveAsync(params object[] fields) => owner.PutAsJsonAsync($"{FormsTestData.Catalogs}/{clients.Id}",
            new { name = "Clientes", isActive = true, version = clients.Version, fields }, Ct);

        // Cambiarle el papel, el tipo o la fuente, o quitarlo, lo frena el filtro, con el motivo de su pregunta.
        foreach (var fields in new object[][]
        {
            [Cuit(), Zone(role: "Data")],
            [Cuit(), Zone(type: "Text")],
            [Cuit(), Zone(source: other.Id)],
            [Cuit()],
        })
        {
            using var rejected = await SaveAsync(fields);
            Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
            var problem = await rejected.Content.ReadFromJsonAsync<JsonElement>(Ct);
            Assert.Equal(FormCatalogErrors.FieldInUseCode, problem.GetProperty("code").GetString());
            Assert.True(problem.GetProperty("errors").TryGetProperty("fields.1", out _));
            Assert.Equal(new[] { FormCatalogErrors.FieldUsedByFilters },
                problem.GetProperty("uses").EnumerateArray().Select(use => use.GetString()!));
            var usage = problem.GetProperty("forms")[0];
            Assert.Equal((formId, "Visitas", questionId, "Cliente", "Draft"), (usage.GetProperty("formId").GetGuid(),
                usage.GetProperty("formName").GetString(), usage.GetProperty("fieldId").GetGuid(),
                usage.GetProperty("questionLabel").GetString(), usage.GetProperty("version").GetString()));
        }

        // El nombre sí cambia, y el campo sigue siendo un filtro; el que no usa un filtro cambia de papel.
        using var renamed = await SaveAsync(new
        {
            id = cuitId,
            key = "cuit",
            name = "CUIT",
            type = "Text",
            required = false,
            unique = false,
            role = "Filter"
        }, Zone(name: "Zona de venta"));
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        var saved = await owner.GetFromJsonAsync<JsonElement>($"{FormsTestData.Catalogs}/{clients.Id}", Ct);
        Assert.Equal(new[] { ("CUIT", "Filter"), ("Zona de venta", "Filter") }, saved.GetProperty("fields").EnumerateArray()
            .Select(field => (field.GetProperty("name").GetString()!, field.GetProperty("role").GetString()!)));
    }

    private static async Task<HttpResponseMessage> PostIdempotentAsync(HttpClient client, string url, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        return await client.SendAsync(request, Ct);
    }

    private async Task AdminExecuteAsync(Guid tenantId, string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, false);" + sql, connection);
        command.Parameters.AddWithValue("tenant", tenantId.ToString());
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        Assert.True(await command.ExecuteNonQueryAsync(Ct) > 0, "La prueba no encontró la pregunta que filtra.");
    }
}
