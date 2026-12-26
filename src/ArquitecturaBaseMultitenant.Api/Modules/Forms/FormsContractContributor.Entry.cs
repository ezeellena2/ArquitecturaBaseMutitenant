using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.OpenApi;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms;

internal sealed partial class FormsContractContributor
{
    private const string EntryListPath = FormsPrefix + "/entry";
    private const string EntryPath = FormsPrefix + "/{id}/entry";
    private const string EntryOptionsPath = EntryPath + "/questions/{fieldId}/options";
    private const string EntrySubmitPath = FormsPrefix + "/{id}/records";
    private const string OwnRecordsSegment = "/own-records/";
    private const string LocationCode = "Forms.Record.LocationInvalid";
    private const string FilePartPattern = @"^file\.[a-fA-F0-9]{8}(?:-[a-fA-F0-9]{4}){3}-[a-fA-F0-9]{12}$";

    private static bool IsEntryPath(string path) => path is EntryListPath or EntryPath or EntryOptionsPath or EntrySubmitPath
        || path.Contains(OwnRecordsSegment, StringComparison.Ordinal);

    private static string SharedRecordPath(string path) => path.Replace(OwnRecordsSegment, "/records/", StringComparison.Ordinal);

    private static void DescribeEntrySchemas(OpenApiDocument document, IDictionary<string, IOpenApiSchema> schemas)
    {
        foreach (var name in new[] { "FormSummaryResponse", "FormOverviewResponse" })
        {
            AddEntryProperty(schemas, name, "canLoad", EntryBoolean("La persona puede cargar una respuesta desde la app."));
            AddEntryProperty(schemas, name, "appOnly", EntryBoolean("Se completa solo en la app (versión activa o borrador sin versión)."));
        }
        foreach (var name in new[] { "FormSummaryResponse", "FormOverviewResponse", "FormDetailResponse", "FormDraftUpdatedResponse" })
            AddEntryProperty(schemas, name, "whatsAppConnected", EntryBoolean("Hay un número de WhatsApp conectado."));
        foreach (var name in new[] { "FormDetailResponse", "FormDraftUpdatedResponse" })
            AddEntryProperty(schemas, name, "appOnly", EntryBoolean("El borrador se completa solo en la app. Se omite para false."));
        AddEntryProperty(schemas, "UpdateFormDraftHttpRequest", "appOnly",
            EntryBoolean("true publica solo en la app; false vuelve a habilitar WhatsApp. Si se omite, conserva el ajuste del borrador."));
        AddEntryProperty(schemas, "FormLifecycleResponse", "appOnly", EntryBoolean("La versión activa se completa solo en la app."));
        AddEntryProperty(schemas, "FormActiveVersionResponse", "appOnly", EntryBoolean("La versión activa se completa solo en la app."));
        AddEntryProperty(schemas, "FormLifecycleResponse", "loadsInApp", EntryBoolean("La versión activa admite respuestas de empleados en la app."));
        AddEntryProperty(schemas, "PublicationCheckResponse", "appOnly", EntryBoolean("La publicación comprobada se completa solo en la app."));
        AddEntryProperty(schemas, "FormPublicationIssueResponse", "whatsApp", EntryBoolean("El problema solo se aplica al publicar en WhatsApp."));
        if (Property(schemas, nameof(FormPublicationWarningResponse), "fieldId") is { } warningField)
            warningField.Type = JsonSchemaType.String;
        AddEntryProperty(schemas, nameof(FormAppPublicationResponse), "state", LogicEnum("Published"));

        if (LogicSchema(schemas, "FormQuestionType") is { } questionType)
            ExtendLogicEnum(questionType, "Location");
        if (LogicSchema(schemas, "FormRecipientFilterMode") is { } filterMode)
            ExtendLogicEnum(filterMode, "answer");
        foreach (var name in new[] { "FormRecipientFilterHttpInput", "FormRecipientFilterResponse" })
            AddEntryProperty(schemas, name, "sourceFieldId", LogicFieldId("Pregunta anterior que determina la opción del filtro de modo answer."));

        var channels = LogicEnum("whatsapp", "web");
        var channelFilter = LogicArray(channels, 2);
        channelFilter.Description = "Canales a incluir: whatsapp o web (App). Omitido, incluye ambos.";
        AddEntryProperty(schemas, "FormRecordFiltersHttpRequest", "channel", channelFilter);
        if (Property(schemas, "FormRecordConditionHttpInput", "operator") is { } condition)
            condition.Description += " En una pregunta de ubicación solo se admiten answered, unanswered y notAsked.";
        if (Property(schemas, "FormRecordFacetsHttpRequest", "dimensions") is { } dimensions)
            dimensions.Description += " channel pide los conteos de WhatsApp y App.";
        if (Property(schemas, "FormRecordFacetDimensionResponse", "key") is { } dimensionKey)
            dimensionKey.Description += " La dimensión channel devuelve las claves whatsapp y web en options.";
        if (Property(schemas, "FormRecordFacetOptionsHttpRequest", "dimension") is { } dimension)
            dimension.Description += " channel selecciona las opciones de canal.";
        if (Property(schemas, "FormPublicationIssueResponse", "code") is { } issueCode)
            issueCode.Description += " WhatsApp.Flow.DependentListNotSupported y WhatsApp.Flow.TooManyLocations indican problemas del canal.";
        if (LogicSchema(schemas, nameof(FormRecordEnteredByResponse)) is { } enteredBy)
        {
            enteredBy.Required ??= new HashSet<string>(StringComparer.Ordinal);
            enteredBy.Required.Add("name");
            AddEntryProperty(schemas, "FormRecordDetailResponse", "enteredBy",
                new OpenApiSchemaReference(nameof(FormRecordEnteredByResponse), document));
        }
        foreach (var name in new[] { "locationRequested", "locationReceived", "locationSkipped" })
            AddEntryProperty(schemas, "FormRecordDetailResponse", name, EntryUtc());

        DescribeEntryQuestionSchemas(schemas);
        DescribeEntryValueSchemas(document, schemas);
        if (Property(schemas, nameof(FormEntrySubmittedResponse), "calculations") is { } calculations)
            calculations.MaxItems = FormDraft.MaxQuestions * FormDraftLogic.MaxRows;
        if (Property(schemas, nameof(FormEntryCalculationResponse), "rowIndex") is { } rowIndex)
        {
            rowIndex.Type = JsonSchemaType.Integer;
            rowIndex.Minimum = "0";
            rowIndex.Maximum = FormCatalogValueText.Number(FormDraftLogic.MaxRows - 1);
            rowIndex.Description = "Índice del ítem desde cero. Ausente para un cálculo de la raíz.";
        }
        if (LogicSchema(schemas, nameof(FormEntryCalculationResponse)) is { } calculation)
        {
            calculation.Required ??= new HashSet<string>(StringComparer.Ordinal);
            calculation.Required.Add("value");
        }
        if (Property(schemas, nameof(FormEntryCalculationResponse), "value") is not null)
            AddEntryProperty(schemas, nameof(FormEntryCalculationResponse), "value", new OpenApiSchema
            {
                AnyOf =
                [
                    new OpenApiSchema { Type = JsonSchemaType.Null },
                    new OpenApiSchemaReference(RecordValueName + "FormRecordNumberValueResponse", document),
                    new OpenApiSchemaReference(RecordValueName + "FormRecordMoneyValueResponse", document),
                ],
            });
    }

    private static void DescribeEntryQuestionSchemas(IDictionary<string, IOpenApiSchema> schemas)
    {
        if (Property(schemas, nameof(FormEntryResponse), "questions") is { } questions)
            questions.MaxItems = FormDraft.MaxQuestions + 1;
        if (Property(schemas, nameof(FormEntryResponse), "titles") is { } titles)
            titles.MaxItems = FormDraft.MaxTitles;

        if (Property(schemas, nameof(FormEntryQuestionResponse), "choices") is { } choices)
            choices.MaxItems = FormDraft.MaxChoiceOptions;
        if (Property(schemas, nameof(FormEntryOptionResponse), "fields") is { } fields)
        {
            fields.MaxProperties = FormCatalogLimits.MaxFields;
            fields.AdditionalProperties = new OpenApiSchema { Type = JsonSchemaType.String | JsonSchemaType.Null };
            fields.Description = "Valores decimales canónicos de campos de catálogo (clave: identificador) usados por una fórmula; null si el dato falta.";
        }
    }

    private static void DescribeEntryValueSchemas(OpenApiDocument document, IDictionary<string, IOpenApiSchema> schemas)
    {
        const string location = "FormEntryLocation";
        const string answer = "FormEntryAnswer";
        const string rowAnswer = "FormEntryRowAnswer";
        const string rowBlock = "FormEntryBlockAnswer";
        const string answers = "FormEntryAnswers";
        schemas[location] = EntryLocation(withKind: false);
        var scalar = new OpenApiSchema
        {
            Description = "Texto, fecha ISO, decimal con punto o identificador de opción como texto; booleano para Sí o No; identificadores para selección múltiple.",
            AnyOf =
            [
                new OpenApiSchema { Type = JsonSchemaType.String | JsonSchemaType.Boolean | JsonSchemaType.Null },
                LogicArray(LogicFieldId(), FormDraft.MaxMultiChoiceOptions),
            ],
        };
        schemas[rowAnswer] = EntryAnswer(scalar);
        schemas[answer] = EntryAnswer(new OpenApiSchema
        {
            AnyOf = [.. scalar.AnyOf, new OpenApiSchemaReference(location, document)],
        });
        schemas[rowBlock] = LogicObject(new Dictionary<string, IOpenApiSchema>
        {
            ["fieldId"] = LogicFieldId(),
            ["rows"] = LogicArray(LogicArray(new OpenApiSchemaReference(rowAnswer, document), FormDraft.MaxQuestions), FormDraftLogic.MaxRows),
        }, "fieldId", "rows");
        ((OpenApiSchema)schemas[rowBlock]).AdditionalPropertiesAllowed = false;
        schemas[answers] = LogicArray(new OpenApiSchema
        {
            OneOf = [new OpenApiSchemaReference(answer, document), new OpenApiSchemaReference(rowBlock, document)],
        }, FormDraft.MaxQuestions + 1);

        if (LogicSchema(schemas, RecordValueName) is not { AnyOf: { } variants, Discriminator.Mapping: { } mapping }) return;
        var recordLocation = RecordValueName + "FormRecordLocationValueResponse";
        schemas[recordLocation] = EntryLocation(withKind: true);
        var reference = new OpenApiSchemaReference(recordLocation, document);
        if (!mapping.ContainsKey("location")) variants.Add(reference);
        mapping["location"] = reference;
    }

    private static OpenApiSchema EntryAnswer(IOpenApiSchema value)
    {
        var answer = LogicObject(new Dictionary<string, IOpenApiSchema>
        {
            ["fieldId"] = LogicFieldId(),
            ["value"] = value,
        }, "fieldId", "value");
        answer.AdditionalPropertiesAllowed = false;
        return answer;
    }

    private static OpenApiSchema EntryLocation(bool withKind)
    {
        var location = LogicObject(new Dictionary<string, IOpenApiSchema>
        {
            ["latitude"] = new OpenApiSchema { Type = JsonSchemaType.Number, Minimum = "-90", Maximum = "90" },
            ["longitude"] = new OpenApiSchema { Type = JsonSchemaType.Number, Minimum = "-180", Maximum = "180" },
            ["accuracyMeters"] = new OpenApiSchema { Type = JsonSchemaType.Number, Minimum = "0", Maximum = "100000" },
        }, "latitude", "longitude");
        location.AdditionalPropertiesAllowed = false;
        if (withKind)
        {
            location.Properties!["kind"] = LogicEnum("location");
            location.Required!.Add("kind");
        }
        return location;
    }

    private static void DescribeEntryOperation(OpenApiDocument document, string path, HttpMethod method, OpenApiOperation operation)
    {
        if (path is EntryListPath or EntryOptionsPath)
        {
            DescribeEntryQuery(operation, "page", LogicInteger("1", "1000000"));
            DescribeEntryQuery(operation, "search", new OpenApiSchema { Type = JsonSchemaType.String, MaxLength = PagedRequest.MaxSearchLength });
        }
        if (path == EntryListPath)
        {
            DescribeEntryQuery(operation, "status", LogicEnum("active", "deactivated"));
            DescribeEntryQuery(operation, "sort", LogicEnum("name", "-name", "ownCount", "-ownCount",
                "lastOwnNumber", "-lastOwnNumber", "lastOwnAtUtc", "-lastOwnAtUtc"));
            DescribeEntryQuery(operation, "folderId", LogicFieldId("Carpeta de formularios; si es raíz incluye sus subcarpetas."));
            DescribeEntryQuery(operation, "withoutFolder", EntryBoolean("Solo formularios sin carpeta asignada."));
            DescribeEntryQuery(operation, "pageSize", new OpenApiSchema
            {
                Type = JsonSchemaType.Integer,
                Default = JsonValue.Create(PagedRequest.DefaultPageSize),
                Enum = [.. PagedRequest.AllowedPageSizes.Select(size => (JsonNode)JsonValue.Create(size)!)],
            });
        }
        if (path == EntryOptionsPath)
        {
            DescribeEntryQuery(operation, "pageSize", new OpenApiSchema
            {
                Type = JsonSchemaType.Integer,
                Default = JsonValue.Create(FormEntryOptionsRequest.Size),
                Enum = [JsonValue.Create(FormEntryOptionsRequest.SummarySize)!, JsonValue.Create(FormEntryOptionsRequest.Size)!],
                Description = "50 para paginar. 1 para consultar el total y la primera opción de una lista dependiente: requiere dependsOn, página 1 y sin búsqueda.",
            });
            DescribeEntryQuery(operation, "dependsOn", LogicFieldId("Opción de catálogo elegida en la pregunta de la que depende."));
        }
        if (path == EntrySubmitPath)
        {
            DescribeEntryUpload(document, operation);
            DescribeEntryConflict(document, operation);
        }
        if (method == HttpMethod.Get && (path == FormsPrefix || path == FormsPrefix + "/overview"))
        {
            if (operation.Parameters?.OfType<OpenApiParameter>().FirstOrDefault(item => string.Equals(item.Name, "sort", StringComparison.OrdinalIgnoreCase)) is { } sort)
                sort.Description += " E20 suma appOnly y -appOnly (Dónde se completa).";
        }
    }

    private static void DescribeEntryConflict(OpenApiDocument document, OpenApiOperation operation) =>
        DescribeConflictProperty(document, operation, "fieldLabel", new OpenApiSchema
        {
            Type = JsonSchemaType.String,
            Description = "Etiqueta de la pregunta cuya opción fue retirada, si está disponible.",
        });

    private static void DescribeConflictProperty(OpenApiDocument document, OpenApiOperation operation, string name, OpenApiSchema property)
    {
        if (document.Components?.Schemas is not { } schemas || LogicSchema(schemas, "ProblemDetails") is not { Properties: { } properties } problem
            || operation.Responses?["409"].Content?.TryGetValue("application/problem+json", out var media) != true || media is null) return;

        media.Schema = new OpenApiSchema
        {
            Type = problem.Type,
            Required = problem.Required,
            Properties = new Dictionary<string, IOpenApiSchema>(properties, StringComparer.Ordinal) { [name] = property },
            AdditionalPropertiesAllowed = problem.AdditionalPropertiesAllowed,
        };
    }

    private static void DescribeEntryUpload(OpenApiDocument document, OpenApiOperation operation, bool correction = false)
    {
        // En multipart el campo answers contiene texto JSON. Los binarios usan partes con el mismo nombre por pregunta.
        var answers = new OpenApiSchema
        {
            Type = JsonSchemaType.String,
            ContentMediaType = "application/json",
            ContentSchema = new OpenApiSchemaReference("FormEntryAnswers", document),
            Examples =
            [
                JsonValue.Create(
                    """[{"fieldId":"10000000-0000-4000-8000-000000000001","value":"12.5"},{"fieldId":"10000000-0000-4000-8000-000000000002","rows":[[{"fieldId":"10000000-0000-4000-8000-000000000003","value":true}],[]]},{"fieldId":"10000000-0000-4000-8000-000000000004","value":{"latitude":-34.603722,"longitude":-58.381592,"accuracyMeters":15}}]""")!,
            ],
            Description = "JSON serializado de respuestas visibles: valores, ubicación o bloque de ítems ([] para un ítem vacío). No incluye cálculos.",
        };
        var body = LogicObject(new Dictionary<string, IOpenApiSchema>
        {
            ["versionId"] = LogicFieldId("Versión que se leyó para cargar."),
            ["answers"] = answers,
        }, "versionId", "answers");
        if (correction)
        {
            body.Properties!["version"] = LogicInteger("0", "4294967295");
            body.Properties["reason"] = new OpenApiSchema { Type = JsonSchemaType.String, MaxLength = ReasonLength };
            body.Properties["keepFileIds[]"] = LogicArray(LogicFieldId(), FormFileLimits.MaxFilesPerResponse);
            body.Required!.Add("version");
            body.Required.Add("reason");
        }
        body.AdditionalPropertiesAllowed = false;
        body.PatternProperties = new Dictionary<string, IOpenApiSchema>
        {
            [FilePartPattern] = LogicArray(new OpenApiSchema { Type = JsonSchemaType.String, Format = "binary" }, FormFileLimits.MaxFilesPerResponse),
        };
        body.Description = "Cada archivo es una parte binaria file.<fieldId>. Se repite un nombre para adjuntar varios archivos de la misma pregunta.";
        operation.RequestBody = new OpenApiRequestBody
        {
            Required = true,
            Description = "El transporte multipart admite 101 MiB; los archivos sumados admiten hasta 100 MiB.",
            Content = new Dictionary<string, OpenApiMediaType> { ["multipart/form-data"] = new() { Schema = body } },
        };
        if (operation.Responses?.TryGetValue("201", out var response) == true && response is OpenApiResponse created)
        {
            created.Headers ??= new Dictionary<string, IOpenApiHeader>();
            created.Headers["Location"] = new OpenApiHeader
            {
                Required = true,
                Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uri-reference" },
                Description = "Dirección de la respuesta propia: /api/organization/forms/{id}/own-records/{recordId}.",
            };
        }
    }

    private static void DescribeEntryQuery(OpenApiOperation operation, string name, OpenApiSchema schema)
    {
        if (operation.Parameters?.OfType<OpenApiParameter>().FirstOrDefault(parameter =>
            parameter.In == ParameterLocation.Query && string.Equals(parameter.Name, name, StringComparison.OrdinalIgnoreCase)) is { } parameter)
        {
            parameter.Name = name;
            parameter.Schema = schema;
        }
    }

    private static void AddEntryProperty(IDictionary<string, IOpenApiSchema> schemas, string schema, string property, IOpenApiSchema value)
    {
        if (LogicSchema(schemas, schema)?.Properties is { } properties)
            properties[property] = value;
    }

    private static OpenApiSchema EntryBoolean(string description) =>
        new() { Type = JsonSchemaType.Boolean, Description = description };

    private static OpenApiSchema EntryUtc() => new() { Type = JsonSchemaType.String, Format = "date-time" };

    private static string EntryDescription(string path) => path switch
    {
        EntryListPath => "Formularios disponibles y conteos de mis respuestas. El estado de baja solo incluye formularios en los que ya cargué.",
        EntryPath => "Versión activa y preguntas visibles para cargar en la app, con el tope por archivo en bytes.",
        EntryOptionsPath => "Opciones elegibles de un catálogo, incluidas las preguntas de un bloque y sus filtros dependientes.",
        EntrySubmitPath => "Envía una respuesta web de la versión activa. La misma clave y la misma entrada recuperan su referencia durable. UploadBusy y UploadQueueFull devuelven Retry-After.",
        _ => string.Empty,
    };

    private static void AddEntryErrors(string path, HttpMethod method, List<HttpContractError> errors)
    {
        void Add(int status, string code, string? field = null) => errors.Add(FormTextError(status, code, field));

        if (path == EntryListPath || path == EntryOptionsPath)
            errors.Add(HttpContractDocumentation.CoreError(400, "Validation.Failed"));
        if (path == EntryListPath || path.Contains(OwnRecordsSegment, StringComparison.Ordinal) && !IsRecordFilePath(SharedRecordPath(path)))
            Add(403, FormRecordErrors.NotAllowedCode);
        if (path is EntryPath or EntryOptionsPath or EntrySubmitPath)
        {
            Add(403, FormRecordErrors.NotAllowedCode);
            Add(409, FormDefinitionErrors.NotPublishedCode);
            Add(409, FormEntryErrors.Deactivated.Code);
            Add(409, FormEntryErrors.NotForEmployees.Code);
        }
        if (path == EntryOptionsPath)
        {
            Add(404, FormEntryErrors.QuestionNotFound.Code);
            Add(409, FormOfferErrors.CatalogUnavailableCode);
            Add(409, FormOfferErrors.PresentationInvalidCode);
            Add(409, FormOfferErrors.FilterUnavailableCode);
            Add(409, FormOfferErrors.RecipientDataMissingCode);
        }
        if (path == EntrySubmitPath)
        {
            errors.Add(HttpContractDocumentation.CoreError(400, ApiErrorCodes.InvalidRequest));
            Add(409, "Forms.Entry.VersionChanged");
            Add(409, FormRecordErrors.ReplayConflictCode);
            Add(404, FormRecordErrors.NotFoundCode);
            Add(409, FormRecordErrors.OptionWithdrawnCode, "questions.{id}");
            Add(409, FormOfferErrors.RecipientDataMissingCode, "questions.{id}");
            Add(413, "Forms.Entry.TooLarge");
            Add(429, "Forms.Entry.UploadBusy");
            Add(429, "Forms.Entry.UploadQueueFull");
            Add(400, "Forms.Entry.UploadTimedOut");
            Add(400, "Forms.Entry.AnswersInvalid", "questions.{id}");
            Add(400, LocationCode, "questions.{id}");
            errors.Add(HttpContractDocumentation.CoreError(400, EmailErrors.InvalidCode, "questions.{id}"));
        }
        if (path.EndsWith("/draft", StringComparison.Ordinal) && method == HttpMethod.Put)
        {
            Add(400, "Forms.Draft.DependentListInvalid", "questions.{i}.recipientFilters.{j}");
            Add(400, "Forms.Draft.DependentListForCustomers", "questions.{i}");
            Add(400, "Forms.Draft.AppOnlyForCustomers", "appOnly");
        }
    }
}
