using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed class WhatsAppFlowLogicTests
{
    [Fact]
    public void Static_conditions_use_R11_and_keep_R10_without_visibility_rules()
    {
        var controller = Question(StructuredQuestionType.YesNo, "¿Se muestra?");
        var dependent = Question(StructuredQuestionType.Date, "Fecha") with
        {
            VisibleIf = [new(controller.FieldId, "in", ["true"])],
        };

        var withoutLogic = WhatsAppFlowBuilder.Build(Version(controller, dependent with { VisibleIf = null }));
        var withLogic = WhatsAppFlowBuilder.Build(Version(controller, dependent));

        Assert.Equal("flow-static-7.3-r10", withoutLogic.Profile);
        Assert.Equal("flow-static-7.3-r11", withLogic.Profile);
        Assert.DoesNotContain(Screens(withoutLogic).SelectMany(screen => Children(screen!)), IsIf);
        var conditional = Assert.Single(Children(Screens(withLogic)[0]!), IsIf);
        Assert.Equal("${form." + WhatsAppFlowBuilder.FieldKey(controller.FieldId) + "} == 'true'", (string?)conditional!["condition"]);
        Assert.Equal("CalendarPicker", (string?)conditional["then"]![0]!["type"]);
        Assert.Null(conditional["else"]);
    }

    [Fact]
    public void File_question_is_skipped_from_the_previous_screen_and_completes_only_on_the_final_screen()
    {
        var controller = Question(StructuredQuestionType.YesNo, "¿Agregás una foto?");
        var photo = Question(StructuredQuestionType.Photo, "Foto") with
        {
            VisibleIf = [new(controller.FieldId, "in", ["true"])],
            PhotoSource = StructuredPhotoSource.CameraOrGallery,
            MinFiles = 0,
            MaxFiles = 1,
        };

        var built = WhatsAppFlowBuilder.Build(Version(controller, photo));
        var root = JsonNode.Parse(built.FlowJson)!;
        var screens = root["screens"]!.AsArray();

        Assert.Equal(3, screens.Count);
        Assert.Equal(2, root["routing_model"]!["FORM"]!.AsArray().Count);
        var branch = Assert.Single(Children(screens[0]!), IsIf)!;
        Assert.Equal("navigate", (string?)branch["then"]![0]!["on-click-action"]!["name"]);
        Assert.Equal("navigate", (string?)branch["else"]![0]!["on-click-action"]!["name"]);
        Assert.Contains(Children(screens[1]!), control => (string?)control!["type"] == "PhotoPicker");
        Assert.Equal(true, (bool?)screens[2]!["terminal"]);
        Assert.Equal("complete", (string?)Children(screens[2]!)[^1]!["on-click-action"]!["name"]);
    }

    [Fact]
    public void Section_title_shared_with_an_unconditional_question_remains_visible_when_the_photo_is_skipped()
    {
        var gate = Question(StructuredQuestionType.YesNo, "¿Querés adjuntar?");
        var photo = Question(StructuredQuestionType.Photo, "Foto") with
        {
            VisibleIf = [new(gate.FieldId, "in", ["true"])],
            PhotoSource = StructuredPhotoSource.CameraOrGallery,
            MinFiles = 0,
            MaxFiles = 1,
        };
        var comment = Question(StructuredQuestionType.ShortText, "Comentario");
        var version = Version(gate, photo, comment) with { Titles = [new(Guid.NewGuid(), "Detalles", 1)] };

        var screens = Screens(WhatsAppFlowBuilder.Build(version));

        Assert.Contains(Children(screens[0]!), control => (string?)control?["text"] == "Detalles");
        Assert.DoesNotContain(Children(screens[1]!), control => (string?)control?["text"] == "Detalles");
    }

    [Fact]
    public void Block_at_end_routes_both_branches_and_sends_suffixed_fields_from_the_closing_screen()
    {
        var block = Question(StructuredQuestionType.Rows, "Productos") with { Rows = new(0, 2) };
        var item = Question(StructuredQuestionType.ShortText, "Producto") with { RowsOf = block.FieldId };
        var root = JsonNode.Parse(WhatsAppFlowBuilder.Build(Version(block, item)).FlowJson)!;
        var screens = root["screens"]!.AsArray();

        Assert.Equal(4, screens.Count);
        Assert.Equal(2, root["routing_model"]!["FORM"]!.AsArray().Count);
        Assert.All(screens.SkipLast(1), screen => Assert.Null(screen!["terminal"]));
        var itemKey = WhatsAppFlowBuilder.FieldKey(item.FieldId);
        Assert.Contains(Children(screens[1]!), control => (string?)control!["name"] == itemKey);
        Assert.Contains(Children(screens[2]!), control => (string?)control!["name"] == itemKey);
        var payload = Children(screens[3]!)[^1]!["on-click-action"]!["payload"]!.AsObject();
        Assert.Contains(itemKey + "_r1", payload);
        Assert.Contains(itemKey + "_r2", payload);
        Assert.Contains(WhatsAppFlowBuilder.FieldKey(block.FieldId) + "_r0", payload);
        Assert.Equal("complete", (string?)Children(screens[3]!)[^1]!["on-click-action"]!["name"]);
    }

    [Fact]
    public void Optional_block_names_itself_on_the_screen_that_asks_for_the_first_item()
    {
        const string label = "Productos";
        var block = Question(StructuredQuestionType.Rows, label) with { Rows = new(0, 2) };
        var item = Question(StructuredQuestionType.ShortText, "Producto") with { RowsOf = block.FieldId };
        var screens = JsonNode.Parse(WhatsAppFlowBuilder.Build(Version(block, item)).FlowJson)!["screens"]!.AsArray();

        var heading = Children(screens[0]!)[0]!;
        Assert.Equal(("TextSubheading", label), ((string?)heading["type"], (string?)heading["text"]));
        Assert.DoesNotContain(Children(screens[1]!), control => (string?)control?["text"] == label);
    }

    [Fact]
    public void Section_title_after_a_block_and_a_location_stays_with_its_question()
    {
        // Start cuenta solo las preguntas de primer nivel: [Bloque, Ubicación, Comentario] pone «Cierre» antes de Comentario.
        var block = Question(StructuredQuestionType.Rows, "Productos") with { Rows = new(1, 1) };
        var item = Question(StructuredQuestionType.ShortText, "Producto") with { RowsOf = block.FieldId };
        var other = Question(StructuredQuestionType.ShortText, "Detalle") with { RowsOf = block.FieldId };
        var location = Question(StructuredQuestionType.Location, "Dónde");
        var comment = Question(StructuredQuestionType.ShortText, "Comentario");
        var version = Version(block, item, other, location, comment) with { Titles = [new(Guid.NewGuid(), "Cierre", 2)] };

        var screens = JsonNode.Parse(WhatsAppFlowBuilder.Build(version).FlowJson)!["screens"]!.AsArray();

        var withTitle = Assert.Single(screens, screen => screen!.ToJsonString().Contains("\"Cierre\"", StringComparison.Ordinal));
        var json = withTitle!.ToJsonString();
        Assert.InRange(json.IndexOf("\"Cierre\"", StringComparison.Ordinal), 0, json.IndexOf("\"Comentario\"", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(StructuredQuestionType.Number, "equals", "number")]
    [InlineData(StructuredQuestionType.Date, "gte", "date")]
    [InlineData(StructuredQuestionType.MultiChoice, "anyOf", "multiple")]
    [InlineData(StructuredQuestionType.Photo, "answered", "file")]
    public void Check_reports_a_condition_that_the_channel_cannot_render(StructuredQuestionType type, string conditionOperator, string reason)
    {
        var controller = Question(type, "Origen");
        var dependent = Question(StructuredQuestionType.ShortText, "Condicional") with
        {
            VisibleIf = [new(controller.FieldId, conditionOperator, ["1"])],
        };

        var issues = WhatsAppFlowBuilder.Check(Version(controller, dependent)).Issues;

        Assert.Contains(issues, issue => issue.FieldId == dependent.FieldId
            && issue.Code == WhatsAppErrors.FlowConditionNotSupportedCode && issue.Reason == reason
            && issue.Path == "questions.1.visibleIf.0");
    }

    [Fact]
    public void Own_multi_value_condition_updates_src_flag_and_passes_it_to_the_next_screen()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var c = Guid.NewGuid();
        var controller = Question(StructuredQuestionType.Choice, "Origen") with { Options = [new(a, "A"), new(b, "B"), new(c, "C")] };
        var dependent = Question(StructuredQuestionType.ShortText, "Dato condicional") with
        {
            VisibleIf = [new(controller.FieldId, "in", [a.ToString(), b.ToString()])],
        };
        var photo = Question(StructuredQuestionType.Photo, "Foto") with { PhotoSource = StructuredPhotoSource.CameraOrGallery, MinFiles = 0, MaxFiles = 1 };
        var form = Version(controller, photo, dependent);
        var root = Screens(WhatsAppFlowBuilder.Build(form));
        var options = Children(root[0]!)[0]!["data-source"]!.AsArray();
        var flag = Assert.Single(options[0]!["on-select-action"]!["payload"]!.AsObject()).Key;
        var destination = Children(root[0]!)[^1]!["on-click-action"]!["payload"]!.AsObject();
        var child = Assert.Single(Children(root[1]!), IsIf)!;

        Assert.EndsWith("_shown", flag, StringComparison.Ordinal);
        Assert.Equal(true, (bool?)options[0]!["on-select-action"]!["payload"]![flag]);
        Assert.Equal(false, (bool?)options[2]!["on-select-action"]!["payload"]![flag]);
        Assert.Equal("${data." + flag + "}", (string?)destination[flag]);
        Assert.Equal("${data." + flag + "}", (string?)child["condition"]);
        Assert.Equal(false, (bool?)WhatsAppFlowBuilder.BuildRuntimeData(form, "en-US")![flag]);
    }

    [Fact]
    public void Catalog_condition_uses_the_same_offer_id_as_the_picker_or_an_unmatchable_default()
    {
        var itemId = Guid.NewGuid();
        var controller = Question(StructuredQuestionType.Choice, "Catálogo") with { CatalogId = Guid.NewGuid() };
        var dependent = Question(StructuredQuestionType.ShortText, "Dato condicional") with
        {
            VisibleIf = [new(controller.FieldId, "in", [itemId.ToString()])],
        };
        var form = Version(controller, dependent);
        var screen = Screens(WhatsAppFlowBuilder.Build(form))[0]!;
        var condition = (string?)Assert.Single(Children(screen), IsIf)!["condition"];
        var key = Assert.Single(screen["data"]!.AsObject(), property => property.Key.EndsWith("_option", StringComparison.Ordinal)).Key;

        Assert.EndsWith("${data." + key + "}", condition, StringComparison.Ordinal);
        Assert.Equal("-", (string?)WhatsAppFlowBuilder.BuildRuntimeData(form, "es-AR")![key]);
        Assert.Equal("o2", (string?)WhatsAppFlowBuilder.BuildRuntimeData(form, "es-AR",
            new Dictionary<Guid, IReadOnlyList<WhatsAppFlowRuntimeOption>>
            {
                [controller.FieldId] = [new("o1", "Otro", ItemId: Guid.NewGuid()), new("o2", "El elegido", ItemId: itemId)],
            })![key]);
    }

    [Fact]
    public void Component_count_includes_shared_conditional_titles_and_each_If()
    {
        var controller = Question(StructuredQuestionType.YesNo, "Origen");
        var sections = Enumerable.Range(1, 24).Select(i => Question(StructuredQuestionType.ShortText, $"Dato {i}") with
        {
            MaxLength = 10,
            VisibleIf = [new(controller.FieldId, "in", ["true"])],
        }).Prepend(controller).ToArray();
        var version = Version(sections) with { Titles = [new(Guid.NewGuid(), "Datos", 1)] };

        var check = WhatsAppFlowBuilder.Check(version);

        Assert.Equal(52, check.ComponentCount);
        Assert.Contains(check.Issues, issue => issue.Code == WhatsAppErrors.FlowTooManyComponentsCode && issue.Limit == 50 && issue.Length == 52);
        var children = Children(Screens(WhatsAppFlowBuilder.Build(version))[0]!);
        Assert.Equal("TextSubheading", (string?)children[1]!["then"]![0]!["type"]);
    }

    [Fact]
    public void Row_limit_warns_for_the_maximum_and_blocks_an_unreachable_minimum()
    {
        var block = Question(StructuredQuestionType.Rows, "Productos") with { Rows = new(1, 20) };
        var item = Question(StructuredQuestionType.ShortText, "Producto") with { RowsOf = block.FieldId, MaxLength = 100 };
        var valid = WhatsAppFlowBuilder.Check(Version(block, item));
        var overflow = WhatsAppFlowBuilder.Check(Version(block with { Rows = new(11, 20) }, item));

        Assert.True(valid.IsValid);
        Assert.Equal(new StructuredFormRowsWarning(block.FieldId, 10, 20), valid.RowsWarning);
        Assert.Contains(overflow.Issues, issue => issue.Code == WhatsAppErrors.FlowRowsMinimumOverLimitCode
            && issue.Minimum == 11 && issue.Limit == 10);
    }

    [Fact]
    public void Validation_without_a_locatable_question_uses_the_channel_issue()
    {
        var issues = WhatsAppFlowBuilder.MapValidationPointers([], ["screens"], reportUnlocated: true);

        var issue = Assert.Single(issues);
        Assert.Equal("channel", issue.Path);
        Assert.Null(issue.FieldId);
        Assert.Equal(WhatsAppErrors.FlowValidationUnlocatedCode, issue.Code);
    }

    private static StructuredFormQuestion Question(StructuredQuestionType type, string label) =>
        new(Guid.NewGuid(), type, label, null, false, null, null, null, null, null, null, []);

    private static StructuredFormVersion Version(params StructuredFormQuestion[] questions) =>
        new(Guid.NewGuid(), Guid.NewGuid(), 1, "PED", "Pedido", StructuredFormAudience.Both, "Enviar", questions, [], "hash");

    private static JsonArray Screens(WhatsAppBuiltFlow flow) =>
        JsonNode.Parse(flow.FlowJson)!["screens"]!.AsArray();

    private static JsonArray Children(JsonNode screen) => screen["layout"]!["children"]![0]!["children"]!.AsArray();

    private static bool IsIf(JsonNode? control) => (string?)control?["type"] == "If";
}
