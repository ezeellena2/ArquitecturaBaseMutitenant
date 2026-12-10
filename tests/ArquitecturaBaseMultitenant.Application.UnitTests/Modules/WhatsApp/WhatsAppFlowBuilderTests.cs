using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed class WhatsAppFlowBuilderTests
{
    [Theory]
    [InlineData(StructuredQuestionType.Photo)]
    [InlineData(StructuredQuestionType.Document)]
    public async Task Channel_does_not_publish_ready_pickers_before_file_capture_is_connected(StructuredQuestionType type)
    {
        var field = Guid.CreateVersion7();
        var question = new StructuredFormQuestion(field, type, "Archivo", null, false, null, null, null, null, null, null, [],
            PhotoSource: type == StructuredQuestionType.Photo ? StructuredPhotoSource.CameraOrGallery : null, MinFiles: 0, MaxFiles: 1);
        var version = new StructuredFormVersion(Guid.NewGuid(), Guid.NewGuid(), 1, "VIS", "Visita", StructuredFormAudience.Both,
            "Enviar", [question], [], new string('a', 64));
        var channel = new WhatsAppStructuredFormChannel(null!, null!, null!, null!, null!, null!, TimeProvider.System);

        Assert.True(WhatsAppFlowBuilder.Check(version).IsValid);
        var issue = Assert.Single(channel.Check(version).Issues);
        Assert.Equal(field, issue.FieldId);
        Assert.Equal(WhatsAppErrors.FlowAccountUnavailableCode, issue.Code);

        var publication = await channel.PublishAsync(new StructuredPublicationRequest(Guid.NewGuid(), version), TestContext.Current.CancellationToken);
        Assert.Equal(StructuredPublicationState.Failed, publication.State);
        Assert.Equal(issue, Assert.Single(publication.Issues));
    }

    [Fact]
    public void Build_emits_profile_7_3_r10_preserving_non_file_components_numeric_limits_and_wire_shape()
    {
        var qShort = Guid.Parse("11111111-1111-4111-8111-111111111111");
        var qLong = Guid.Parse("22222222-2222-4222-8222-222222222222");
        var qNumber = Guid.Parse("33333333-3333-4333-8333-333333333333");
        var qDate = Guid.Parse("44444444-4444-4444-8444-444444444444");
        var qYesNo = Guid.Parse("55555555-5555-4555-8555-555555555555");
        var qChoice = Guid.Parse("66666666-6666-4666-8666-666666666666");
        var qMulti = Guid.Parse("77777777-7777-4777-8777-777777777777");
        var qCatChoice = Guid.Parse("88888888-8888-4888-8888-888888888888");
        var qCatMulti = Guid.Parse("99999999-9999-4999-8999-999999999999");
        var opt1 = Guid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa");
        var opt2 = Guid.Parse("bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb");
        var titleId = Guid.Parse("cccccccc-cccc-4ccc-8ccc-cccccccccccc");
        var cat1 = Guid.Parse("dddddddd-dddd-4ddd-8ddd-dddddddddddd");
        var cat2 = Guid.Parse("eeeeeeee-eeee-4eee-8eee-eeeeeeeeeeee");

        var version = new StructuredFormVersion(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Number: 3,
            Prefix: "VIS",
            Name: "Visita técnica",
            Audience: StructuredFormAudience.Both,
            SubmitLabel: "Confirmar visita",
            Questions:
            [
                new StructuredFormQuestion(qShort, StructuredQuestionType.ShortText, "Cliente", "Nombre comercial", true, 100, null, null, null, null, null, []),
                new StructuredFormQuestion(qLong, StructuredQuestionType.LongText, "Notas", null, false, 500, null, null, null, null, null, []),
                new StructuredFormQuestion(qNumber, StructuredQuestionType.Number, "Litros", null, true, null, 2, null, null, null, null, []),
                new StructuredFormQuestion(qDate, StructuredQuestionType.Date, "Fecha de la próxima visita", "En días hábiles", false, null, null, null, null, null, null, []),
                new StructuredFormQuestion(qYesNo, StructuredQuestionType.YesNo, "¿Quedó operativo el equipo?", "Confirmar en el lugar", true, null, null, null, null, null, null, []),
                new StructuredFormQuestion(qChoice, StructuredQuestionType.Choice, "Turno", null, true, null, null, null, null, null, null,
                    [new StructuredQuestionChoice(opt1, "Mañana"), new StructuredQuestionChoice(opt2, "Tarde")]),
                new StructuredFormQuestion(qMulti, StructuredQuestionType.MultiChoice, "Fallas detectadas", null, true, null, null, 1, 2, null, null,
                    [new StructuredQuestionChoice(opt1, "Frío"), new StructuredQuestionChoice(opt2, "Ruido")]),
                new StructuredFormQuestion(qCatChoice, StructuredQuestionType.Choice, "Proveedor", null, false, null, null, null, null, cat1, null, []),
                new StructuredFormQuestion(qCatMulti, StructuredQuestionType.MultiChoice, " Técnicos", null, false, null, null, 0, 3, cat2, null, []),
            ],
            Titles: [new StructuredSectionTitle(titleId, "Relevamiento en planta", Start: 2)],
            ContentHash: new string('a', 64));

        Assert.True(WhatsAppFlowBuilder.Check(version).IsValid);
        var built = WhatsAppFlowBuilder.Build(version);

        Assert.Equal(WhatsAppFlowLimits.Profile, built.Profile);
        Assert.Equal(64, built.FlowJsonHash.Length);
        Assert.DoesNotContain(",]", built.FlowJson, StringComparison.Ordinal);
        Assert.DoesNotContain(",}", built.FlowJson, StringComparison.Ordinal);

        using var doc = JsonDocument.Parse(built.FlowJson);
        AssertNoCommaBeforeClosingDelimiter(doc.RootElement);

        var root = doc.RootElement;
        Assert.Equal("7.3", root.GetProperty("version").GetString());
        var screen = Assert.Single(root.GetProperty("screens").EnumerateArray());
        Assert.Equal("FORM", screen.GetProperty("id").GetString());
        Assert.True(screen.GetProperty("terminal").GetBoolean());

        var form = screen.GetProperty("layout").GetProperty("children")[0];
        Assert.Equal("Form", form.GetProperty("type").GetString());
        var children = form.GetProperty("children");
        // 9 preguntas + 1 título + 1 Footer = 11 elementos.
        Assert.Equal(11, children.GetArrayLength());

        // max-chars y max-length son números JSON, nunca texto.
        Assert.Equal(JsonValueKind.Number, children[0].GetProperty("max-chars").ValueKind);
        Assert.Equal(100, children[0].GetProperty("max-chars").GetInt32());
        Assert.Equal(JsonValueKind.Number, children[1].GetProperty("max-length").ValueKind);
        Assert.Equal(500, children[1].GetProperty("max-length").GetInt32());

        // Título de sección ubicado antes de la pregunta 2 (índice 2 en children).
        Assert.Equal("TextSubheading", children[2].GetProperty("type").GetString());
        Assert.Equal("Relevamiento en planta", children[2].GetProperty("text").GetString());

        // Número en children[3] con la coma antes que el punto en la clase de caracteres (O29).
        var numberControl = children[3];
        Assert.Equal("TextInput", numberControl.GetProperty("type").GetString());
        Assert.Equal("^-?(0|[1-9][0-9]*)([,.][0-9]+)?$", numberControl.GetProperty("pattern").GetString());
        Assert.Equal(60, numberControl.GetProperty("max-chars").GetInt32());

        // CheckboxGroup estático sin ayuda usa descripción dinámica del sistema y rango sellado.
        var multiStatic = children[7];
        Assert.Equal("CheckboxGroup", multiStatic.GetProperty("type").GetString());
        Assert.Equal(1, multiStatic.GetProperty("min-selected-items").GetInt32());
        Assert.Equal(2, multiStatic.GetProperty("max-selected-items").GetInt32());
        Assert.StartsWith("${data.", multiStatic.GetProperty("description").GetString(), StringComparison.Ordinal);

        // Catálogo en Dropdown y CheckboxGroup apuntan a ${data.field_<N>} con __example__ en screen.data.
        var catDropdown = children[8];
        Assert.Equal("Dropdown", catDropdown.GetProperty("type").GetString());
        Assert.Equal($"${{data.field_{qCatChoice:N}}}", catDropdown.GetProperty("data-source").GetString());

        var catCheckbox = children[9];
        Assert.Equal("CheckboxGroup", catCheckbox.GetProperty("type").GetString());
        Assert.Equal($"${{data.field_{qCatMulti:N}}}", catCheckbox.GetProperty("data-source").GetString());

        var screenData = screen.GetProperty("data");
        Assert.True(screenData.TryGetProperty($"field_{qCatChoice:N}", out var catChoiceSchema));
        Assert.True(catChoiceSchema.TryGetProperty("__example__", out _));

        // Footer terminal completa con field_<N>: ${form.field_<N>}.
        var footer = children[10];
        Assert.Equal("Footer", footer.GetProperty("type").GetString());
        Assert.Equal("Confirmar visita", footer.GetProperty("label").GetString());
        var payload = footer.GetProperty("on-click-action").GetProperty("payload");
        Assert.Equal($"${{form.field_{qShort:N}}}", payload.GetProperty($"field_{qShort:N}").GetString());

        // Textos del sistema en runtime según el idioma del destinatario.
        var esData = WhatsAppFlowBuilder.BuildRuntimeData(version, "es-AR", new Dictionary<Guid, IReadOnlyList<WhatsAppFlowRuntimeOption>>
        {
            [qCatChoice] = [new("o1", "Acme", "Zona Norte")],
            [qCatMulti] = [new("o1", "Ana")],
        });
        var enData = WhatsAppFlowBuilder.BuildRuntimeData(version, "en-US", new Dictionary<Guid, IReadOnlyList<WhatsAppFlowRuntimeOption>>
        {
            [qCatChoice] = [new("o1", "Acme", "North")],
            [qCatMulti] = [new("o1", "Ana")],
        });
        Assert.NotNull(esData);
        Assert.NotNull(enData);
        Assert.Equal("Elegí hasta 2", esData!["sys_multi_2"]!.GetValue<string>());
        Assert.Contains("coma", esData["sys_num_2"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal("Choose up to 2", enData!["sys_multi_2"]!.GetValue<string>());
        Assert.Contains("dot", enData["sys_num_2"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public void Build_and_BuildRuntimeData_omit_data_completely_when_no_dynamic_properties_are_used()
    {
        var qText = Guid.NewGuid();
        var qDate = Guid.NewGuid();
        var qMultiWithOwnHelp = Guid.NewGuid();
        var version = new StructuredFormVersion(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Number: 1,
            Prefix: "PED",
            Name: "Pedido rápido",
            Audience: StructuredFormAudience.Customers,
            SubmitLabel: "Enviar",
            Questions:
            [
                new StructuredFormQuestion(qText, StructuredQuestionType.ShortText, "Referencia", null, true, 40, null, null, null, null, null, []),
                new StructuredFormQuestion(qDate, StructuredQuestionType.Date, "Fecha deseada", null, false, null, null, null, null, null, null, []),
                new StructuredFormQuestion(qMultiWithOwnHelp, StructuredQuestionType.MultiChoice, "Días posibles", "Marcá los días", false, null, null, 0, 2, null, null,
                    [new StructuredQuestionChoice(Guid.NewGuid(), "Lunes"), new StructuredQuestionChoice(Guid.NewGuid(), "Martes")]),
            ],
            Titles: [],
            ContentHash: new string('b', 64));

        var built = WhatsAppFlowBuilder.Build(version);
        using var doc = JsonDocument.Parse(built.FlowJson);
        var screen = doc.RootElement.GetProperty("screens")[0];
        Assert.False(screen.TryGetProperty("data", out _));
        Assert.Null(WhatsAppFlowBuilder.BuildRuntimeData(version, "es-AR"));
    }

    [Fact]
    public void Check_measures_utf16_limits_rejects_choice_with_help_too_many_components_and_response_budget_overflow()
    {
        var qNumber = Guid.NewGuid();
        var qYesNo = Guid.NewGuid();
        var qDate = Guid.NewGuid();
        var qChoiceWithHelp = Guid.NewGuid();
        var optLong = Guid.NewGuid();
        var titleLong = Guid.NewGuid();

        // Emoji astral 🚚 ocupa 2 code units en UTF-16: 19 ASCII + 🚚 = 21 code units > 20.
        var label21Utf16 = new string('a', 19) + "\U0001F69A";
        Assert.Equal(21, label21Utf16.Length);

        var version = new StructuredFormVersion(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Number: 1,
            Prefix: "PRU",
            Name: "Prueba de límites",
            Audience: StructuredFormAudience.Employees,
            SubmitLabel: new string('b', 36),
            Questions:
            [
                new StructuredFormQuestion(qNumber, StructuredQuestionType.Number, label21Utf16, new string('h', 81), true, null, 0, null, null, null, null, []),
                new StructuredFormQuestion(qYesNo, StructuredQuestionType.YesNo, new string('y', 31), new string('d', 301), true, null, null, null, null, null, null, []),
                new StructuredFormQuestion(qDate, StructuredQuestionType.Date, new string('f', 41), null, false, null, null, null, null, null, null, []),
                new StructuredFormQuestion(qChoiceWithHelp, StructuredQuestionType.Choice, "Turno", "No permitido en Dropdown", true, null, null, null, null, null, null,
                    [new StructuredQuestionChoice(optLong, new string('o', 31))]),
            ],
            Titles: [new StructuredSectionTitle(titleLong, new string('t', 81), Start: 0)],
            ContentHash: new string('c', 64));

        var check = WhatsAppFlowBuilder.Check(version);
        Assert.False(check.IsValid);
        Assert.Contains(check.Issues, i => i.Path == "submitLabel" && i.Code == WhatsAppErrors.FlowTextTooLongCode && i.Limit == 35 && i.Length == 36);
        Assert.Contains(check.Issues, i => i.FieldId == qNumber && i.Path == "questions.0.label" && i.Limit == 20 && i.Length == 21);
        Assert.Contains(check.Issues, i => i.FieldId == qNumber && i.Path == "questions.0.help" && i.Limit == 80 && i.Length == 81);
        Assert.Contains(check.Issues, i => i.FieldId == qYesNo && i.Path == "questions.1.label" && i.Limit == 30 && i.Length == 31);
        Assert.Contains(check.Issues, i => i.FieldId == qYesNo && i.Path == "questions.1.help" && i.Limit == 300 && i.Length == 301);
        Assert.Contains(check.Issues, i => i.FieldId == qDate && i.Path == "questions.2.label" && i.Limit == 40 && i.Length == 41);
        Assert.Contains(check.Issues, i => i.FieldId == qChoiceWithHelp && i.Path == "questions.3.help" && i.Code == WhatsAppErrors.FlowUnsupportedConfigurationCode);
        Assert.Contains(check.Issues, i => i.FieldId == qChoiceWithHelp && i.ChoiceId == optLong && i.Limit == 30 && i.Length == 31);
        Assert.Contains(check.Issues, i => i.TitleId == titleLong && i.Path == "titles.0.text" && i.Limit == 80 && i.Length == 81);

        // Más de 50 componentes en la pantalla (30 preguntas + 20 títulos + 1 Footer = 51 > 50).
        var thirtyQuestions = Enumerable.Range(0, 30)
            .Select(i => new StructuredFormQuestion(Guid.NewGuid(), StructuredQuestionType.Date, $"Fecha {i}", null, false, null, null, null, null, null, null, []))
            .ToArray();
        var twentyTitles = Enumerable.Range(0, 20)
            .Select(i => new StructuredSectionTitle(Guid.NewGuid(), $"Sección {i}", Start: i))
            .ToArray();
        var tooManyComponents = WhatsAppFlowBuilder.Check(new StructuredFormVersion(Guid.NewGuid(), Guid.NewGuid(), 1, "CMP", "Componentes",
            StructuredFormAudience.Both, "Enviar", thirtyQuestions, twentyTitles, new string('d', 64)));
        Assert.Contains(tooManyComponents.Issues, i => i.Code == WhatsAppErrors.FlowTooManyComponentsCode && i.Limit == 50);

        // Presupuesto de respuesta > 16 KiB (tres textos largos de 1.000 caracteres: 785 + 3 * (42 + 2 + 6000) > 16384).
        var hugeQuestions = Enumerable.Range(0, 3)
            .Select(i => new StructuredFormQuestion(Guid.NewGuid(), StructuredQuestionType.LongText, $"Detalle {i}", null, false, 1000, null, null, null, null, null, []))
            .ToArray();
        var budgetOverflow = WhatsAppFlowBuilder.Check(new StructuredFormVersion(Guid.NewGuid(), Guid.NewGuid(), 1, "BGT", "Presupuesto",
            StructuredFormAudience.Both, "Enviar", hugeQuestions, [], new string('e', 64)));
        Assert.Contains(budgetOverflow.Issues, i => i.Code == WhatsAppErrors.FlowResponseTooLargeCode);
    }

    [Fact]
    public void BuildFlowName_normalizes_to_nfc_filters_disallowed_chars_truncates_at_80_with_ellipsis_and_excludes_from_hash()
    {
        var pubId1 = Guid.Parse("00000000-0000-0000-0000-0000ab63a1f9");
        var pubId2 = Guid.Parse("00000000-0000-0000-0000-000099999999");

        // Entrada en NFD ("Camio\u0301n") -> sale en NFC ("Camión · v4 · ab63a1f9").
        var decomposed = "Camio\u0301n\t\n\u2603";
        var shortName = WhatsAppFlowBuilder.BuildFlowName(decomposed, 4, pubId1);
        Assert.True(shortName.IsNormalized(NormalizationForm.FormC));
        Assert.Equal("Camión · v4 · ab63a1f9", shortName);

        var veryLongFormName = new string('Á', 90);
        var truncated = WhatsAppFlowBuilder.BuildFlowName(veryLongFormName, 12, pubId1);
        Assert.True(truncated.Length <= WhatsAppFlowLimits.FlowName);
        Assert.EndsWith("… · v12 · ab63a1f9", truncated, StringComparison.Ordinal);

        // El nombre del Flow depende del publicationId y la versión, pero FlowJsonHash es idéntico.
        var qId = Guid.NewGuid();
        var v1 = new StructuredFormVersion(Guid.NewGuid(), Guid.NewGuid(), 1, "VIS", "Visita", StructuredFormAudience.Both, "Enviar",
            [new StructuredFormQuestion(qId, StructuredQuestionType.ShortText, "Dato", null, true, 40, null, null, null, null, null, [])],
            [], new string('f', 64));
        var v2 = v1 with { Number = 2 };
        Assert.NotEqual(WhatsAppFlowBuilder.BuildFlowName(v1.Name, v1.Number, pubId1), WhatsAppFlowBuilder.BuildFlowName(v2.Name, v2.Number, pubId2));
        Assert.Equal(WhatsAppFlowBuilder.Build(v1).FlowJsonHash, WhatsAppFlowBuilder.Build(v2).FlowJsonHash);
    }

    [Fact]
    public void MapValidationPointers_maps_children_indices_to_question_title_or_footer_and_discards_meta_text()
    {
        var q0 = Guid.NewGuid();
        var q1 = Guid.NewGuid();
        var t0 = Guid.NewGuid();
        var version = new StructuredFormVersion(
            Guid.NewGuid(),
            Guid.NewGuid(),
            1,
            "PTR",
            "Punteros",
            StructuredFormAudience.Both,
            "Enviar",
            [
                new StructuredFormQuestion(q0, StructuredQuestionType.ShortText, "Uno", null, true, 50, null, null, null, null, null, []),
                new StructuredFormQuestion(q1, StructuredQuestionType.ShortText, "Dos", null, false, 50, null, null, null, null, null, []),
            ],
            [new StructuredSectionTitle(t0, "Sección", Start: 1)],
            new string('1', 64));

        var built = WhatsAppFlowBuilder.Build(version);
        // children[0]=q0, children[1]=t0, children[2]=q1, children[3]=Footer
        var issues = WhatsAppFlowBuilder.MapValidationPointers(built.ChildTargets,
        [
            "screens[0].layout.children[0].children[0].label",
            "/screens/0/layout/children/0/children/1/text",
            "screens.0.layout.children.0.children.2.max-chars",
            "screens[0].layout.children[0].children[3].label",
        ]);

        Assert.Equal(4, issues.Count);
        Assert.Contains(issues, i => i.FieldId == q0 && i.Path == "questions.0" && i.Code == WhatsAppErrors.FlowValidationFailedCode);
        Assert.Contains(issues, i => i.TitleId == t0 && i.Path == "titles.0" && i.Code == WhatsAppErrors.FlowValidationFailedCode);
        Assert.Contains(issues, i => i.FieldId == q1 && i.Path == "questions.1" && i.Code == WhatsAppErrors.FlowValidationFailedCode);
        Assert.Contains(issues, i => i.FieldId is null && i.TitleId is null && i.Path == "submitLabel");
    }

    private static void AssertNoCommaBeforeClosingDelimiter(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var prop in element.EnumerateObject())
                {
                    Assert.DoesNotContain(",]", prop.Name, StringComparison.Ordinal);
                    Assert.DoesNotContain(",}", prop.Name, StringComparison.Ordinal);
                    AssertNoCommaBeforeClosingDelimiter(prop.Value);
                }
                break;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    AssertNoCommaBeforeClosingDelimiter(item);
                }
                break;
            case JsonValueKind.String:
                var text = element.GetString()!;
                Assert.DoesNotContain(",]", text, StringComparison.Ordinal);
                Assert.DoesNotContain(",}", text, StringComparison.Ordinal);
                break;
        }
    }
}
