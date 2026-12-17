using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>Consultas constantes de las rutas de opciones, reglas, sugerencias y catálogos de Formularios (KAN-721).</summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class FormLookupQueryCountTests(ApiFactory factory)
{
    private const int Volume = FormQueryCountStage.Volume;

    [Fact]
    [ConstantQueryRoute("GET /api/organization/forms/catalogs/sample-contacts")]
    [ConstantQueryRoute("GET /api/organization/forms/catalogs/sample-members")]
    [ConstantQueryRoute("GET /api/organization/forms/catalogs/sources/contacts/tags")]
    [ConstantQueryRoute("GET /api/organization/forms/catalogs/sources/members/companies")]
    [ConstantQueryRoute("GET /api/organization/forms/catalogs/sources/members/roles")]
    [ConstantQueryRoute("GET /api/organization/forms/catalogs/{id}/items")]
    [ConstantQueryRoute("GET /api/organization/forms/catalogs/{id}/used-by")]
    public async Task Catalog_routes_make_the_same_queries_for_ten_or_one_hundred_rows()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var stage = await FormQueryCountStage.OpenAsync(factory, "Consultas de catálogos");
        await WhatsAppAttentionJourney.EnableAsync(stage.Host, stage.TenantId, ct);
        var members = await stage.MembersAsync(Volume, "Persona", ct);
        await SeedDirectoryAsync(stage, members, ct);
        var catalogId = await SeedTypedCatalogAsync(stage, ct);
        // Cada publicación inserta cuatro entidades. Preparar las 110 juntas agotó el tiempo
        // de escritura en CI. La medición HTTP empieza después de confirmar todos los lotes.
        foreach (var batch in Enumerable.Range(0, Volume).Chunk(10))
        {
            await stage.SaveAsync((db, _, _) =>
            {
                foreach (var index in batch)
                    FormQueryCountStage.Publish(db, $"Usa {index:D3}", $"U{index:D3}", stage.OwnerId,
                        FormQueryCountStage.ChoiceQuestion(catalogId));
                return Task.CompletedTask;
            }, ct);
        }

        const string catalogs = FormsTestData.Catalogs;
        await stage.AssertGetAsync("GET /api/organization/forms/catalogs/sample-contacts", $"{catalogs}/sample-contacts", ct);
        await stage.AssertGetAsync("GET /api/organization/forms/catalogs/sample-members", $"{catalogs}/sample-members", ct);
        await stage.AssertGetAsync("GET /api/organization/forms/catalogs/sources/contacts/tags",
            $"{catalogs}/sources/contacts/tags", ct);
        await stage.AssertGetAsync("GET /api/organization/forms/catalogs/sources/members/companies",
            $"{catalogs}/sources/members/companies", ct);
        await stage.AssertGetAsync("GET /api/organization/forms/catalogs/sources/members/roles",
            $"{catalogs}/sources/members/roles", ct);
        await stage.AssertGetAsync("GET /api/organization/forms/catalogs/{id}/items", $"{catalogs}/{catalogId:D}/items", ct);
        await stage.AssertGetAsync("GET /api/organization/forms/catalogs/{id}/used-by", $"{catalogs}/{catalogId:D}/used-by", ct);
    }

    // Cada persona con su rol y su empresa, y un contacto con nombre y etiqueta propia por fila.
    private static Task SeedDirectoryAsync(FormQueryCountStage stage, (Guid MemberId, Guid UserId)[] members, CancellationToken ct) =>
        stage.SaveAsync((db, _, _) =>
        {
            for (var index = 0; index < members.Length; index++)
            {
                var role = Role.Create($"Rol {index:D3}", null, RoleScope.Organization, null, [Permissions.Forms.Read]).Value;
                var company = Company.Create($"Empresa {index:D3}", null, "America/Argentina/Buenos_Aires").Value;
                db.Add(role);
                db.Add(company);
                db.Add(RoleAssignment.Assign(members[index].MemberId, role.Id, role.Scope, null, null).Value);
                db.Add(CompanyMembership.Create(company.Id, members[index].MemberId).Value);

                var customer = WhatsAppCustomer.Create(PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value,
                    FormQueryCountStage.StartUtc);
                customer.Rename($"Contacto {index:D3}");
                customer.ReplaceTags([$"etiqueta-{index:D3}"]);
                db.Add(customer);
            }

            return Task.CompletedTask;
        }, ct);

    // Un catálogo con un campo que apunta a otro, y cada opción con su valor: lo que la presentación tiene que resolver por fila.
    private async Task<Guid> SeedTypedCatalogAsync(FormQueryCountStage stage, CancellationToken ct)
    {
        (string Code, string Text)[] options = [.. Enumerable.Range(0, Volume).Select(index => ($"C{index:D3}", $"Opción {index:D3}"))];
        var source = await FormsTestData.CreateManualAsync(factory, stage.TenantId, "Zonas", options);
        FormCatalogFieldInput zone = new(null, "zona", "zona", "Zona", FormCatalogFieldType.Catalog, source.Id,
            false, false, null, null, null);
        var catalog = await FormsTestData.CreateManualAsync(factory, stage.TenantId, "Proveedores", [zone], options);
        await stage.SaveAsync(async (db, _, token) =>
        {
            var row = await db.Set<FormCatalog>().SingleAsync(item => item.Id == catalog.Id, token);
            var items = await db.Set<FormCatalogItem>().Where(item => item.CatalogId == catalog.Id)
                .OrderBy(item => item.Position).ToArrayAsync(token);
            var sourceIds = await db.Set<FormCatalogItem>().Where(item => item.CatalogId == source.Id)
                .OrderBy(item => item.Position).Select(item => item.Id).ToArrayAsync(token);
            var field = Assert.Single(FormCatalogField.ListFromJson(row.FieldsJson));
            for (var index = 0; index < items.Length; index++)
                Assert.True(items[index].SetFieldValues(row, index, new Dictionary<Guid, JsonElement?>
                {
                    [field.Id] = JsonSerializer.SerializeToElement(sourceIds[index]),
                }).IsSuccess);
            Assert.True(row.ChangePresentation(new FormCatalogPresentation([FormCatalogPresentation.Field(field.Id)], [])).IsSuccess);
        }, ct);
        return catalog.Id;
    }
}
