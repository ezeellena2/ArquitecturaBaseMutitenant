using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations;

/// <summary>La vista común y el catálogo de acciones no se separan: cada acción activada se puede dibujar entera, en los dos idiomas.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class McpViewContractTests(ApiFactory factory)
{
    private static readonly string[] Activated =
    [
        "assistant.agent.edit@2", "assistants.create@1", "assistants.remove@1", "catalogoptions.edit@1", "formcatalogs.discard@1",
        "formcatalogs.folders.assign@1", "formfolders.create@1", "formfolders.edit@1", "formfolders.forms.assign@1", "formfolders.move@1",
        "formfolders.remove@1", "forms.folders.assign@1", "forms.settings.edit@1", "forms.settings.edit@2", "missingforms.dismiss@1",
        "roles.create@1", "roles.edit@1", "roles.remove@1", "unansweredtopics.dismiss@1", "users.edit@1", "users.invite@1", "users.remove@1",
        "whatsappattention.edit@1", "whatsappteams.assistant.edit@1",
    ];

    [Fact]
    public void The_contract_lists_every_field_type_state_and_reason_the_server_can_send()
    {
        var types = McpViewSchema.Root.GetProperty("$defs").GetProperty("field").GetProperty("properties").GetProperty("type").GetProperty("enum");
        Assert.Equal(Enum.GetValues<AssistantActionFieldType>().Select(type => AssistantActionViewBuilder.TypeOf(type)).Order(StringComparer.Ordinal),
            types.EnumerateArray().Select(type => type.GetString()).Order(StringComparer.Ordinal));
        string[] states = [AssistantActionView.Ready, AssistantActionView.NeedsReview, AssistantActionView.Done, AssistantActionView.Blocked,
            AssistantActionView.Unconfirmed];
        Assert.All(states, state => Assert.Contains(McpViewSchema.Root.GetProperty("properties").GetProperty("state").GetProperty("enum").EnumerateArray(),
            value => value.GetString() == state));
    }

    [Fact]
    public async Task Only_the_chosen_actions_have_a_view_and_each_one_names_everything_it_draws_in_both_languages()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var actions = scope.ServiceProvider.GetServices<IAssistantActionSource>()
            .SelectMany(source => source.Definitions.Select(action => (Source: source, Action: action))).ToArray();

        // Una definición nueva no queda habilitada sola: se suma acá cuando pasó sus pruebas.
        Assert.Equal(Activated, actions.Where(entry => entry.Action.HasView).Select(entry => entry.Action.Key).Order(StringComparer.Ordinal));
        var previous = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        try
        {
            foreach (var culture in new[] { "es-AR", "en-US" })
            {
                CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
                foreach (var (source, action) in actions.Where(entry => entry.Action.HasView))
                {
                    var fields = action.DynamicItemsField is { } items
                        ? [items with { ItemKey = "code", ItemFields = [Column("code", AssistantActionFieldType.Text), Column("value", AssistantActionFieldType.DecimalNumber)] }]
                        : action.Fields;
                    var view = Draw(source, action, fields);
                    Assert.True(view is not null, $"{action.Key} no se puede dibujar en {culture}: le falta el nombre o el dibujo de un campo.");
                    McpViewSchema.AssertValid(JsonSerializer.SerializeToElement(view.View, Json));
                }
            }
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = previous;
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_field_type_without_a_drawing_stops_the_whole_view(bool insideARow)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var source = scope.ServiceProvider.GetServices<IAssistantActionSource>().Single(source => source.Definitions.Any(action => action.Id == "catalogoptions.edit"));
        var action = source.Definitions.Single(action => action.Id == "catalogoptions.edit");
        var unknown = Column("value", (AssistantActionFieldType)99);
        AssistantActionField[] fields = insideARow ? [action.DynamicItemsField! with { ItemKey = "value", ItemFields = [unknown] }] : [unknown with { Label = "Nuevo" }];

        Assert.Null(Draw(source, action, fields));
    }

    /// <summary>Una fila con fecha y decimal (VM-10), y otra con un registro al que le falta el nombre: esa no se muestra.</summary>
    [Fact]
    public async Task A_row_keeps_its_dates_and_decimals_and_never_shows_an_identifier()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var source = scope.ServiceProvider.GetServices<IAssistantActionSource>().Single(source => source.Definitions.Any(action => action.Id == "catalogoptions.edit"));
        var action = source.Definitions.Single(action => action.Id == "catalogoptions.edit");
        AssistantActionField[] fields =
        [
            action.DynamicItemsField! with
            {
                ItemKey = "code",
                ItemFields = [Column("desde", AssistantActionFieldType.Date), Column("tarifa", AssistantActionFieldType.DecimalNumber), Column("zona", AssistantActionFieldType.Record)],
            },
        ];
        var row = JsonSerializer.SerializeToElement(new { op = "change", key = Guid.NewGuid(), row = new { desde = "2027-01-02", tarifa = 1234.5m, zona = Guid.NewGuid() } });
        var value = new AssistantActionValueView("options", row, "Norte", null);

        Assert.Null(Draw(source, action, fields, value));
        var view = Draw(source, action, fields, value with { RowLabels = new Dictionary<string, string> { ["zona"] = "Zona 1" } });
        var shown = JsonSerializer.SerializeToElement(view!.View, Json);
        McpViewSchema.AssertValid(shown);
        var cells = shown.GetProperty("proposal").GetProperty("values")[0].GetProperty("value").GetProperty("row");
        Assert.Equal(("2027-01-02", 1234.5m), (cells.GetProperty("desde").GetString(), cells.GetProperty("tarifa").GetDecimal()));
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

    private static AssistantActionField Column(string name, AssistantActionFieldType type) => new() { Name = name, Type = type, Label = name };

    // Con cada campo pendiente, para que la vista los dibuje todos.
    private static AssistantActionViewResult? Draw(IAssistantActionSource source, AssistantActionDefinition action, IReadOnlyList<AssistantActionField> fields,
        params AssistantActionValueView[] values)
    {
        var target = action.Target is null ? null : new AssistantActionTargetView(Guid.NewGuid(), "Destino", 1);
        var resolution = new AssistantActionResolution(action, target?.Id, target?.Version, []);
        var issues = values.Length > 0 ? [] : fields.ToDictionary(field => field.Name, _ => AssistantActionViewIssues.Required, StringComparer.Ordinal);
        return AssistantActionViewBuilder.Build(source, new AssistantActionPrepared(resolution, new AssistantActionReview(target, values), fields, [], issues),
            new DateTime(2027, 1, 2, 12, 0, 0, DateTimeKind.Utc), "Conexión", (code, field) => $"{code} {field}");
    }
}
