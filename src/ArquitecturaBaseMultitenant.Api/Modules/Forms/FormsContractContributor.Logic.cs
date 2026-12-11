using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using Microsoft.OpenApi;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms;

internal sealed partial class FormsContractContributor
{
    private const string LogicConditionName = "FormLogicCondition";
    private const string CalculationName = "FormCalculation";
    private const string FormulaTokenName = "FormFormulaToken";
    private const string RowsRangeName = "FormRowsRange";
    private const string RecordValueName = "FormRecordValueResponse";
    private const string RowItemName = "FormRecordRowItem";
    // La pieza JSON más corta es {"kind":"open"}. Con su separador ocupa 16 bytes en UTF-8.
    private const int MinimumFormulaTokenBytes = 16;

    // El wire reutiliza los nombres y formas del contrato publicado, incluidas las variantes estrictas de fórmula.
    private static void DescribeLogicSchemas(OpenApiDocument document, IDictionary<string, IOpenApiSchema> schemas)
    {
        if (LogicSchema(schemas, "FormQuestionType") is not { } questionType) return;
        ExtendLogicEnum(questionType, "Calculation", "Rows");
        DescribeLogicDefinition(document, schemas);
        // Las rutas ya reciben estos modelos, y conservan el contrato estricto de variantes publicado en K1.
        schemas.Remove(nameof(FormLogicConditionInput));
        schemas.Remove(nameof(FormCalculationInput));
        schemas.Remove(nameof(FormFormulaTokenInput));
        schemas.Remove(nameof(FormRowsInput));
        DescribeLogicPublication(schemas);
        DescribeLogicRecords(document, schemas);
        if (Property(schemas, "WhatsAppChatMessageFormResponse", "errorCode") is { } captureCode)
            captureCode.Description += $" {FormRecordErrors.RowsInvalidCode} indica que un bloque recibido no se pudo guardar.";
    }

    private static void DescribeLogicDefinition(OpenApiDocument document, IDictionary<string, IOpenApiSchema> schemas)
    {
        schemas[LogicConditionName] = LogicObject(new Dictionary<string, IOpenApiSchema>
        {
            ["fieldId"] = LogicFieldId(),
            ["operator"] = LogicEnum(FormConditionOperators.In, FormConditionOperators.AnyOf, FormConditionOperators.EqualTo,
                FormConditionOperators.GreaterOrEqual, FormConditionOperators.LessOrEqual,
                FormConditionOperators.Answered, FormConditionOperators.Unanswered),
            ["values"] = LogicArray(new OpenApiSchema { Type = JsonSchemaType.String }, FormRecordCondition.MaxValues),
        }, "fieldId", "operator", "values");
        schemas[RowsRangeName] = LogicObject(new Dictionary<string, IOpenApiSchema>
        {
            ["minRows"] = LogicInteger("0", "100"),
            ["maxRows"] = LogicInteger("1", "100"),
        }, "minRows", "maxRows");
        DescribeFormulaTokens(document, schemas);
        var tokens = LogicArray(new OpenApiSchemaReference(FormulaTokenName, document),
            (int)(FormLimits.MaxSaveRequestBytes / MinimumFormulaTokenBytes));
        tokens.Description = "Piezas de la fórmula. El máximo se deriva del tamaño permitido al guardar el borrador.";
        schemas[CalculationName] = LogicObject(new Dictionary<string, IOpenApiSchema>
        {
            ["tokens"] = tokens,
            ["currency"] = LogicCurrency(schemas),
            ["decimals"] = LogicInteger("0"),
        }, "tokens", "decimals");

        foreach (var name in new[] { "FormQuestionHttpInput", "FormQuestionResponse", "FormEntryQuestionResponse" })
        {
            if (LogicSchema(schemas, name) is not { Properties: { } properties }) continue;
            properties["visibleIf"] = LogicArray(new OpenApiSchemaReference(LogicConditionName, document), FormDraftLogic.MaxConditions);
            properties["calculation"] = new OpenApiSchemaReference(CalculationName, document);
            properties["rows"] = new OpenApiSchemaReference(RowsRangeName, document);
            properties["rowsOf"] = LogicFieldId("Identificador del bloque al que pertenece la pregunta.");
        }
        if (LogicSchema(schemas, "FormQuestionHttpInput") is { Properties: { } questionInput })
            questionInput["clientFieldId"] = LogicFieldId("Alias de una pregunta nueva con fieldId nulo u omitido. Dentro del pedido, rowsOf, visibleIf[].fieldId y los tokens de fórmula pueden usarlo. El servidor lo reemplaza por el fieldId definitivo antes de guardar.");
        if (LogicSchema(schemas, "FormChoiceHttpInput") is { Properties: { } choiceInput })
            choiceInput["clientChoiceId"] = LogicFieldId("Alias de una opción propia nueva con choiceId nulo u omitido. visibleIf[].values puede usarlo para esa pregunta en el mismo pedido. El servidor lo reemplaza por el choiceId definitivo antes de guardar.");
    }

    private static void DescribeFormulaTokens(OpenApiDocument document, IDictionary<string, IOpenApiSchema> schemas)
    {
        var variants = new List<IOpenApiSchema>();
        void Add(string kind, string name, Dictionary<string, IOpenApiSchema> properties)
        {
            properties["kind"] = LogicEnum(kind);
            schemas[name] = LogicObject(properties, [.. properties.Keys]);
            variants.Add(new OpenApiSchemaReference(name, document));
        }

        Add("number", "FormFormulaNumberToken", new Dictionary<string, IOpenApiSchema>
        {
            ["value"] = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Description = "Número decimal canónico, con punto decimal y sin separador de miles.",
            },
        });
        Add("question", "FormFormulaQuestionToken", new Dictionary<string, IOpenApiSchema> { ["fieldId"] = LogicFieldId() });
        Add("catalogField", "FormFormulaCatalogFieldToken", new Dictionary<string, IOpenApiSchema>
        {
            ["fieldId"] = LogicFieldId(),
            ["catalogFieldId"] = LogicFieldId("Identificador del campo de catálogo de la E13."),
        });
        Add("rowSum", "FormFormulaRowSumToken", new Dictionary<string, IOpenApiSchema> { ["fieldId"] = LogicFieldId() });
        Add("op", "FormFormulaOperatorToken", new Dictionary<string, IOpenApiSchema> { ["op"] = LogicEnum("+", "-", "*", "/") });
        Add("open", "FormFormulaOpenToken", []);
        Add("close", "FormFormulaCloseToken", []);
        schemas[FormulaTokenName] = new OpenApiSchema { OneOf = variants };
    }

    private static void DescribeLogicPublication(IDictionary<string, IOpenApiSchema> schemas)
    {
        if (LogicSchema(schemas, "PublicationCheckResponse") is { Properties: { } check })
        {
            var count = LogicInteger("0");
            count.Description = "Cantidad de componentes (incluido cada If) en la pantalla más cargada de WhatsApp.";
            check["componentCount"] = count;
        }
        if (LogicSchema(schemas, "FormPublicationChangeKind") is { } change)
            ExtendLogicEnum(change, "movedToBlock");
        if (LogicSchema(schemas, "FormPublicationWarningCode") is { } warning)
            ExtendLogicEnum(warning, "RowsOverLimit");
        if (Property(schemas, "FormPublicationIssueResponse", "code") is { } issueCode)
            issueCode.Description = $"{FormDraftErrors.RowsEmptyCode} indica un bloque que se intenta publicar sin preguntas.";
    }

    private static void DescribeLogicRecords(OpenApiDocument document, IDictionary<string, IOpenApiSchema> schemas)
    {
        if (LogicSchema(schemas, "FormRecordColumnResponse") is { Properties: { } column })
        {
            column["currency"] = LogicCurrency(schemas);
            var questions = LogicArray(new OpenApiSchemaReference("FormRecordColumnResponse", document));
            questions.Description = "Columnas del bloque de ítems de este formulario. Incluye preguntas activas, retiradas y sus subcolumnas selladas hasta la versión activa.";
            column["questions"] = questions;
        }
        if (LogicSchema(schemas, "FormRecordVersionQuestionResponse") is { Properties: { } question })
        {
            question["calculation"] = new OpenApiSchemaReference(CalculationName, document);
            question["rowsOf"] = LogicFieldId();
        }
        if (LogicSchema(schemas, "FormDashboardNumberCardResponse") is { Properties: { } card })
            card["currency"] = LogicCurrency(schemas);
        if (Property(schemas, "FormRecordConditionHttpInput", "operator") is { } conditionOperator)
        {
            conditionOperator.Enum =
            [
                .. LogicEnum(FormConditionOperators.Contains, FormConditionOperators.EqualTo,
                    FormConditionOperators.GreaterOrEqual, FormConditionOperators.LessOrEqual, FormConditionOperators.In,
                    FormConditionOperators.AnyOf, FormConditionOperators.Answered, FormConditionOperators.Unanswered,
                    FormConditionOperators.NotAsked, FormConditionOperators.NotShown).Enum!,
                null!,
            ];
            conditionOperator.Description = "notShown encuentra preguntas de esa versión que quedaron ocultas por una condición.";
        }
        if (LogicSchema(schemas, "FormRecordFiltersHttpRequest") is { } filters)
            filters.Description += " Las condiciones de un mismo bloque se cumplen en un mismo ítem. answered, unanswered, notAsked y notShown miran la respuesta entera.";
        if (LogicSchema(schemas, "ExportFormRecordsHttpRequest") is { Properties: { } export })
        {
            var rowsPer = LogicEnum("item", "record");
            rowsPer.Description = "En la exportación, si se omite se usa item (una fila por ítem del bloque). Con record hay una fila por respuesta.";
            export["rowsPer"] = rowsPer;
        }
        DescribeLogicRecordValues(document, schemas);
    }

    private static void DescribeLogicRecordValues(OpenApiDocument document, IDictionary<string, IOpenApiSchema> schemas)
    {
        if (LogicSchema(schemas, RecordValueName) is not { AnyOf: { } branches, Discriminator.Mapping: { } mapping }) return;

        void Add(string kind, string suffix, Dictionary<string, IOpenApiSchema> properties)
        {
            var name = RecordValueName + suffix;
            properties["kind"] = LogicEnum(kind);
            var required = properties.Keys.Where(key => key != "rows").ToArray();
            schemas[name] = LogicObject(properties, required);
            var reference = new OpenApiSchemaReference(name, document);
            if (!mapping.ContainsKey(kind)) branches.Add(reference);
            mapping[kind] = reference;
        }

        Add("hidden", "FormRecordHiddenValueResponse", []);
        Add("money", "FormRecordMoneyValueResponse", new Dictionary<string, IOpenApiSchema>
        {
            ["amount"] = Property(schemas, "Money", "amount")!,
            ["currency"] = LogicCurrency(schemas),
        });
        schemas[RowItemName] = LogicObject(new Dictionary<string, IOpenApiSchema>
        {
            ["position"] = LogicInteger("0", "99"),
            ["values"] = new OpenApiSchema
            {
                Type = JsonSchemaType.Object,
                Description = "Valores por identificador de pregunta del bloque, incluidas las preguntas vacías con null.",
                AdditionalProperties = new OpenApiSchema
                {
                    AnyOf =
                    [
                        new OpenApiSchema { Type = JsonSchemaType.Null },
                        .. mapping.Where(entry => entry.Key is not ("files" or "rows" or "location")).Select(entry => entry.Value),
                    ],
                },
            },
        }, "position", "values");
        Add("rows", "FormRecordRowsValueResponse", new Dictionary<string, IOpenApiSchema>
        {
            ["count"] = LogicInteger("1", "100"),
            ["rows"] = LogicArray(new OpenApiSchemaReference(RowItemName, document), 100),
        });
        schemas.Remove("FormRecordItemResponse");
    }

    private static string FormLogicDescription(string path, HttpMethod method)
    {
        if (method == HttpMethod.Post && path == FormsPrefix || path.EndsWith("/draft", StringComparison.Ordinal))
            return " Los borradores admiten condiciones, cálculos y bloques. Las referencias temporales de preguntas y opciones se resuelven a los identificadores definitivos al guardar.";
        if (path.EndsWith("/publication-checks", StringComparison.Ordinal))
            return " E19 suma componentCount de la pantalla más cargada, el cambio movedToBlock, el aviso RowsOverLimit con limit y max y los avisos de catálogo por destinatario también dentro del bloque.";
        if (path.EndsWith("/records/search", StringComparison.Ordinal))
            return " E19 admite ordenar por field:<id> de un cálculo de nivel respuesta. El bloque y sus preguntas quedan fuera del ordenamiento. El valor de un bloque muestra su cantidad de ítems.";
        if (path.EndsWith("/records/{recordId}", StringComparison.Ordinal))
            return " E19 suma la fórmula sellada de cada cálculo y los ítems del bloque con las preguntas de su versión. hidden identifica preguntas que quedaron ocultas.";
        if (path.EndsWith("/records/export", StringComparison.Ordinal))
            return " E19 suma rowsPer (una fila por ítem o por respuesta) en una sola hoja. Se cuentan hasta 100.000 filas antes de escribir, se indica «No se mostró» en su celda y la moneda va en el encabezado de su columna.";
        return string.Empty;
    }

    private static OpenApiSchema LogicObject(Dictionary<string, IOpenApiSchema> properties, params string[] required) =>
        new() { Type = JsonSchemaType.Object, Properties = properties, Required = required.ToHashSet(StringComparer.Ordinal) };

    private static OpenApiSchema LogicEnum(params string[] values) =>
        new() { Type = JsonSchemaType.String, Enum = [.. values.Select(value => (JsonNode)JsonValue.Create(value)!)] };

    private static void ExtendLogicEnum(OpenApiSchema schema, params string[] values)
    {
        var previous = schema.Enum ?? [];
        var previousNames = previous.OfType<JsonValue>().Select(value => value.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
        schema.Enum = [.. previous, .. values.Where(value => !previousNames.Contains(value)).Select(value => (JsonNode)JsonValue.Create(value)!)];
    }

    private static OpenApiSchema LogicFieldId(string? description = null) =>
        new() { Type = JsonSchemaType.String, Format = "uuid", Description = description };

    private static OpenApiSchema LogicInteger(string minimum, string? maximum = null) =>
        new() { Type = JsonSchemaType.Integer, Format = "int32", Minimum = minimum, Maximum = maximum };

    private static OpenApiSchema LogicArray(IOpenApiSchema items, int? maxItems = null) =>
        new() { Type = JsonSchemaType.Array, Items = items, MaxItems = maxItems };

    private static OpenApiSchema LogicCurrency(IDictionary<string, IOpenApiSchema> schemas) =>
        Property(schemas, "Money", "currency")!;

    private static OpenApiSchema? LogicSchema(IDictionary<string, IOpenApiSchema> schemas, string name) =>
        schemas.TryGetValue(name, out var schema) ? schema as OpenApiSchema : null;
}
