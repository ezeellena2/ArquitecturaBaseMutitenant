using System.Globalization;
using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Capabilities;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

/// <summary>
/// Verifica el emparejamiento de <see cref="AssistantScreenCatalog"/> por acceso, segmentos literales frente a parámetros,
/// rutas con parámetro de consulta y extracción de <c>id</c> y <c>parentId</c>.
/// </summary>
public sealed class AssistantScreenCatalogTests
{
    private static readonly AssistantScreenCatalog Catalog = new([new SampleScreenSource()]);

    [Fact]
    public void Exact_literal_route_wins_over_parameterized_route()
    {
        var created = Catalog.Match(Access.Business, "/org/roles/nuevo");
        Assert.NotNull(created);
        Assert.Equal("business.roles.new", created.Screen.Key);
        Assert.Null(created.Id);

        var detail = Catalog.Match(Access.Business, "/org/roles/11111111-1111-1111-1111-111111111111");
        Assert.NotNull(detail);
        Assert.Equal("business.roles.detail", detail.Screen.Key);
        Assert.Equal("11111111-1111-1111-1111-111111111111", detail.Id);
    }

    [Fact]
    public void Shared_route_matches_screen_of_the_active_access()
    {
        var personal = Catalog.Match(Access.Consumer, "/cuenta");
        var business = Catalog.Match(Access.Business, "/cuenta");
        var platform = Catalog.Match(Access.Platform, "/cuenta");

        Assert.Equal("personal.account", personal?.Screen.Key);
        Assert.Equal("business.account", business?.Screen.Key);
        Assert.Null(platform);
    }

    [Fact]
    public void Route_with_query_parameter_wins_when_present_and_extracts_id()
    {
        var list = Catalog.Match(Access.Business, "/org/formularios");
        var folder = Catalog.Match(Access.Business, "/org/formularios?folder=abc-123");

        Assert.Equal("business.forms", list?.Screen.Key);
        Assert.Null(list?.Id);
        Assert.Equal("business.forms.folders", folder?.Screen.Key);
        Assert.Equal("abc-123", folder?.Id);
    }

    [Fact]
    public void Nested_route_extracts_parent_id_and_record_id()
    {
        var match = Catalog.Match(Access.Business, "/org/formularios/form-1/respuestas/rec-2/completa");

        Assert.NotNull(match);
        Assert.Equal("business.forms.records.detail", match.Screen.Key);
        Assert.Equal("form-1", match.ParentId);
        Assert.Equal("rec-2", match.Id);
    }

    [Fact]
    public void Unknown_route_returns_null_and_texts_load_in_both_languages()
    {
        Assert.Null(Catalog.Match(Access.Business, "/org/no-existe"));
        var entry = Assert.IsType<AssistantScreenCatalog.AssistantScreenEntry>(Catalog.FindByKey("business.roles"));
        Assert.Equal("Roles", AssistantScreenCatalog.DisplayName(entry, CultureInfo.InvariantCulture));
        Assert.NotEmpty(AssistantScreenCatalog.SuggestedQuestions(entry, CultureInfo.GetCultureInfo("en")));
    }

    private sealed class SampleScreenSource : IAssistantScreenSource
    {
        public ResourceManager Texts => CapabilityTexts.ResourceManager;

        public IReadOnlyList<AssistantScreen> Screens { get; } =
        [
            new("personal.account", Access.Consumer, "/cuenta"),
            new("business.account", Access.Business, "/cuenta"),
            new("business.roles", Access.Business, "/org/roles"),
            new("business.roles.new", Access.Business, "/org/roles/nuevo"),
            new("business.roles.detail", Access.Business, "/org/roles/{id}"),
            new("business.forms", Access.Business, "/org/formularios"),
            new("business.forms.folders", Access.Business, "/org/formularios?folder={id}"),
            new("business.forms.records.detail", Access.Business, "/org/formularios/{parentId}/respuestas/{id}/completa"),
        ];
    }
}
