using System.Text.Json;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

public sealed class FormLogicHttpContractTests
{
    private const string Forms = "/api/organization/forms";

    [Fact]
    public void Form_logic_extends_existing_draft_and_publication_contracts()
    {
        using var document = ReadContract();
        var schemas = Schemas(document);
        Assert.Contains("Calculation", EnumValues(schemas.GetProperty("FormQuestionType")));
        Assert.Contains("Rows", EnumValues(schemas.GetProperty("FormQuestionType")));
        foreach (var name in new[] { "FormQuestionHttpInput", "FormQuestionResponse" })
        {
            var properties = Properties(schemas, name);
            foreach (var property in new[] { "visibleIf", "calculation", "rows", "rowsOf" })
            {
                Assert.True(properties.TryGetProperty(property, out _), $"{name}.{property}");
                if (schemas.GetProperty(name).TryGetProperty("required", out var required))
                    Assert.DoesNotContain(property, required.EnumerateArray().Select(value => value.GetString()));
            }
        }

        foreach (var (schema, original, alias) in new[]
                 {
                     ("FormQuestionHttpInput", "fieldId", "clientFieldId"),
                     ("FormChoiceHttpInput", "choiceId", "clientChoiceId"),
                 })
        {
            var properties = Properties(schemas, schema);
            Assert.True(properties.TryGetProperty(original, out _));
            Assert.Equal("uuid", properties.GetProperty(alias).GetProperty("format").GetString());
            Assert.False(schemas.GetProperty(schema).TryGetProperty("required", out var required)
                && required.EnumerateArray().Any(value => value.GetString() == alias));
        }
        Assert.False(Properties(schemas, "FormQuestionResponse").TryGetProperty("clientFieldId", out _));
        foreach (var name in new[] { "CreateFormHttpRequest", "UpdateFormDraftHttpRequest", "FormDetailResponse", "FormDraftUpdatedResponse" })
            Assert.Equal(41, Properties(schemas, name).GetProperty("questions").GetProperty("maxItems").GetInt32());
        Assert.Equal(7, schemas.GetProperty("FormFormulaToken").GetProperty("oneOf").GetArrayLength());
        Assert.Equal("string", Properties(schemas, "FormFormulaNumberToken").GetProperty("value").GetProperty("type").GetString());
        Assert.Equal(16_384, Properties(schemas, "FormCalculation").GetProperty("tokens").GetProperty("maxItems").GetInt32());
        Assert.Equal(FormRecordCondition.MaxValues, Properties(schemas, "FormLogicCondition").GetProperty("values").GetProperty("maxItems").GetInt32());
        Assert.Contains("movedToBlock", EnumValues(schemas.GetProperty("FormPublicationChangeKind")));
        Assert.Contains("RowsOverLimit", EnumValues(schemas.GetProperty("FormPublicationWarningCode")));
        Assert.True(Properties(schemas, "PublicationCheckResponse").TryGetProperty("componentCount", out _));
        Assert.Contains("file", EnumValues(Properties(schemas, "FormPublicationIssueResponse").GetProperty("reason")));

        var paths = document.RootElement.GetProperty("paths");
        AssertHttpError(paths, Forms, "post", 400, "Forms.Draft.ConditionInvalid");
        AssertHttpError(paths, Forms + "/{id}/draft", "put", 400, "Forms.Draft.FormulaInvalid");
        AssertHttpError(paths, Forms + "/{id}/draft", "put", 400, "Forms.Draft.RowsInvalid");
        Assert.Contains("WhatsApp.Flow.ValidationUnlocated", Properties(schemas, "FormPublicationResponse")
            .GetProperty("errorCode").GetProperty("description").GetString()!, StringComparison.Ordinal);
    }

    [Fact]
    public void Record_logic_publishes_new_discriminants_filter_and_export_without_replacing_existing_shapes()
    {
        using var document = ReadContract();
        var schemas = Schemas(document);
        var union = schemas.GetProperty("FormRecordValueResponse");
        var mapping = union.GetProperty("discriminator").GetProperty("mapping");
        foreach (var kind in new[] { "files", "hidden", "money", "rows" })
        {
            var reference = mapping.GetProperty(kind).GetString();
            Assert.Contains(union.GetProperty("anyOf").EnumerateArray(), branch => branch.GetProperty("$ref").GetString() == reference);
        }

        var rows = Properties(schemas, "FormRecordValueResponseFormRecordRowsValueResponse");
        Assert.True(rows.TryGetProperty("count", out _));
        Assert.True(rows.TryGetProperty("rows", out _));
        Assert.Contains("notShown", EnumValues(Properties(schemas, "FormRecordConditionHttpInput").GetProperty("operator")));
        var blockQuestions = Properties(schemas, "FormRecordColumnResponse").GetProperty("questions");
        Assert.Contains("activas, retiradas y sus subcolumnas", blockQuestions.GetProperty("description").GetString()!, StringComparison.Ordinal);
        Assert.True(Properties(schemas, "FormRecordVersionQuestionResponse").TryGetProperty("calculation", out _));
        Assert.True(Properties(schemas, "FormDashboardNumberCardResponse").TryGetProperty("currency", out _));
        var export = schemas.GetProperty("ExportFormRecordsHttpRequest");
        Assert.False(export.TryGetProperty("required", out var required)
            && required.EnumerateArray().Any(value => value.GetString() == "rowsPer"));
        var rowsPer = export.GetProperty("properties").GetProperty("rowsPer");
        Assert.False(rowsPer.TryGetProperty("default", out _));
        Assert.Equal(new[] { "item", "record" }, EnumValues(rowsPer));
        Assert.Contains("si se omite se usa item", rowsPer.GetProperty("description").GetString()!, StringComparison.Ordinal);
        AssertHttpError(document.RootElement.GetProperty("paths"), Forms + "/{id}/records/export", "post", 409, "Forms.RecordExport.TooManyRows");
    }

    [Fact]
    public void WhatsApp_forms_contract_exposes_the_existing_offer_and_record_card_with_logic()
    {
        using var document = ReadContract();
        var schemas = Schemas(document);
        Assert.Contains("Calculation", EnumValues(schemas.GetProperty("WhatsAppFormValueType")));
        Assert.Contains("Rows", EnumValues(schemas.GetProperty("WhatsAppFormValueType")));
        Assert.Contains("Forms.Record.RowsInvalid", Properties(schemas, "WhatsAppChatMessageFormResponse")
            .GetProperty("errorCode").GetProperty("description").GetString()!, StringComparison.Ordinal);
        var paths = document.RootElement.GetProperty("paths");
        foreach (var inbox in new[] { "customers", "internal" })
            Assert.Contains("bloque", paths.GetProperty($"/api/organization/whatsapp/{inbox}/conversations/{{id}}/forms")
                .GetProperty("get").GetProperty("description").GetString()!, StringComparison.Ordinal);
    }

    private static JsonDocument ReadContract() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(SolutionRoot.FullPath, "docs", "contracts", "openapi.json")));

    private static JsonElement Schemas(JsonDocument document) =>
        document.RootElement.GetProperty("components").GetProperty("schemas");

    private static JsonElement Properties(JsonElement schemas, string name) =>
        schemas.GetProperty(name).GetProperty("properties");

    private static IEnumerable<string?> EnumValues(JsonElement schema) =>
        schema.GetProperty("enum").EnumerateArray().Where(value => value.ValueKind == JsonValueKind.String)
            .Select(value => value.GetString());

    private static void AssertHttpError(JsonElement paths, string path, string method, int status, string code)
    {
        var error = Assert.Single(paths.GetProperty(path).GetProperty(method).GetProperty("x-error-codes").EnumerateArray(),
            entry => entry.GetProperty("status").GetInt32() == status && entry.GetProperty("code").GetString() == code);
        foreach (var language in new[] { "es", "en" })
            Assert.NotEqual(code, error.GetProperty(language).GetString());
    }
}
