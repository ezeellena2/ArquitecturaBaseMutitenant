using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Catalogs;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>
/// La vista oficial de un formulario muestra de los catálogos de contactos y de miembros solo lo que la vista previa de un catálogo
/// le muestra a la misma persona (E14, §6.5; E12, KAN-158 y KAN-159).
/// </summary>
public sealed class FormPreviewSampleAccessTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_official_preview_hides_customers_and_member_details_from_whoever_cannot_see_them_in_a_catalog_preview()
    {
        var manualId = Guid.NewGuid();
        var membersId = Guid.NewGuid();
        var contactsId = Guid.NewGuid();
        var harness = new FormOfferBuilderTests.OfferTestHarness();
        harness.AddManualCatalog(manualId, "Repuestos", totalActive: 25);
        harness.AddMembersCatalog(membersId, "Técnicos", new FormCatalogFilters(
            MembersCatalogSource.Version, [], ExcludeRecipient: false, MembersCatalogSource.Company, null, null));
        harness.AddContactsCatalog(contactsId, "Clientes", new FormCatalogFilters(
            ContactsCatalogSource.Version, [], ExcludeRecipient: false, ContactsCatalogSource.Tags, null, null));
        for (var i = 1; i <= 3; i++)
        {
            harness.Members.Add(new MemberDirectoryRow(Guid.NewGuid(), $"Técnico {i}", ["Norte"]));
            harness.Contacts.Add(new StructuredContact(Guid.NewGuid(), $"Cliente {i}", ["VIP"]));
        }

        var qManual = Guid.NewGuid();
        var qMembers = Guid.NewGuid();
        var qContacts = Guid.NewGuid();
        var version = new StructuredFormVersion(Guid.NewGuid(), Guid.NewGuid(), 1, "VIS", "Visita", StructuredFormAudience.Both, "Enviar",
            [CatalogChoice(qManual, "Repuesto", manualId), CatalogChoice(qMembers, "Técnico", membersId), CatalogChoice(qContacts, "Cliente", contactsId)],
            [], new string('a', 64));

        var viewerId = Guid.NewGuid();
        var granted = new HashSet<string>(StringComparer.Ordinal) { Permissions.Forms.Read, Permissions.Forms.CatalogsRead };
        var customersRestricted = true;
        var requests = new List<StructuredPreviewRequest>();
        var currentUser = InterfaceStub.Of<ICurrentUser>(new() { ["get_UserId"] = _ => (Guid?)viewerId });
        var policy = new FormCatalogFiltersPolicy(
            InterfaceStub.Of<IMemberDirectoryReader>([]),
            InterfaceStub.Of<IStructuredContactSource>(new()
            {
                ["IsRestrictedForCurrentUserAsync"] = _ => Task.FromResult(customersRestricted),
            }),
            InterfaceStub.Of<IPermissionService>(new()
            {
                ["HasPermissionAsync"] = args => Task.FromResult((Guid)args[0]! == viewerId && granted.Contains((string)args[1]!)),
            }),
            currentUser);
        var channel = InterfaceStub.Of<IStructuredFormChannel>(new()
        {
            ["GetPreviewAsync"] = args =>
            {
                requests.Add((StructuredPreviewRequest)args[0]!);
                return Task.FromResult(Result.Success(new StructuredPreview("https://business.facebook.com/wa/manage/flows/1/preview",
                    new DateTime(2026, 12, 4, 12, 0, 0, DateTimeKind.Utc))));
            },
        });
        var quota = InterfaceStub.Of<IFormMetaCallQuotaService>(new() { ["AdmitAsync"] = _ => Task.FromResult(Result.Success()) });
        var builder = new FormPreviewBuilder(InterfaceStub.Of<IFormReader>([]), harness.Builder, channel, policy, currentUser, quota);

        // 1. Con formcatalogs.read, sin ver clientes ni users.read ni formcatalogs.manage: el catálogo manual sí, las personas no.
        Assert.True((await builder.RequestPreviewAsync(version, Ct)).IsSuccess);
        var onlyCatalogs = requests[^1].Samples;
        Assert.Equal(20, onlyCatalogs[qManual].Count);
        Assert.Empty(onlyCatalogs[qMembers]);
        Assert.Empty(onlyCatalogs[qContacts]);

        // 2. Con formcatalogs.manage: los nombres de los miembros, sin empresas ni roles; los clientes siguen ocultos.
        granted.Add(Permissions.Forms.CatalogsManage);
        Assert.True((await builder.RequestPreviewAsync(version, Ct)).IsSuccess);
        var withManage = requests[^1].Samples;
        Assert.Equal(["Técnico 1", "Técnico 2", "Técnico 3"], withManage[qMembers].Select(option => option.Text));
        Assert.All(withManage[qMembers], option => Assert.Null(option.Detail));
        Assert.Empty(withManage[qContacts]);

        // 3. Con users.read y viendo clientes: todo, con el detalle de cada uno.
        granted.Add(Permissions.Users.Read);
        customersRestricted = false;
        Assert.True((await builder.RequestPreviewAsync(version, Ct)).IsSuccess);
        var everything = requests[^1].Samples;
        Assert.All(everything[qMembers], option => Assert.Equal("Norte", option.Detail));
        Assert.Equal(["Cliente 1", "Cliente 2", "Cliente 3"], everything[qContacts].Select(option => option.Text));
        Assert.All(everything[qContacts], option => Assert.Equal("VIP", option.Detail));

        // 4. Sin formcatalogs.read, ninguna opción de ejemplo aunque tenga lo demás.
        granted.Remove(Permissions.Forms.CatalogsRead);
        Assert.True((await builder.RequestPreviewAsync(version, Ct)).IsSuccess);
        Assert.Empty(requests[^1].Samples);
    }

    private static StructuredFormQuestion CatalogChoice(Guid fieldId, string label, Guid catalogId) =>
        new(fieldId, StructuredQuestionType.Choice, label, null, true, null, null, null, null, catalogId, null, []);
}
