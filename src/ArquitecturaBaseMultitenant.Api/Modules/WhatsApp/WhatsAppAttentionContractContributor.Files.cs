using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.OpenApi;

namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp;

internal sealed partial class WhatsAppAttentionContractContributor
{
    private const string AttachmentPath = "/conversations/{id}/attachments";
    private const string ChatFilePath = "/conversations/{id}/files/{fileId}/";

    // Personal proyecta estos mismos mensajes sin archivos. Publica únicamente la vista que realmente recibe.
    private static void DescribePersonalMessagesWithoutFiles(OpenApiDocument document, IDictionary<string, IOpenApiSchema> schemas)
    {
        const string personalForm = "PersonalWhatsAppChatMessageFormResponse";
        const string personalMessage = "PersonalWhatsAppChatMessageResponse";
        const string personalPage = "PagedResultOfPersonalWhatsAppChatMessageResponse";
        if (!schemas.TryGetValue("PersonalWhatsAppConversationDetailResponse", out var detailSchema)
            || detailSchema is not OpenApiSchema { Properties: { } detail }
            || !schemas.TryGetValue("WhatsAppChatMessageResponse", out var messageSchema) || messageSchema is not OpenApiSchema message
            || !schemas.TryGetValue("WhatsAppChatMessageFormResponse", out var formSchema) || formSchema is not OpenApiSchema form
            || !schemas.TryGetValue("PagedResultOfWhatsAppChatMessageResponse", out var pageSchema) || pageSchema is not OpenApiSchema page)
            return;

        schemas[personalForm] = WithoutFileProperties(form, "formId", "recordId", "files", "fileCount", "retrying", "documentPrefill");
        var personalMessageSchema = WithoutFileProperties(message, "file", "location", "locationRequest", "formNotice", "sharedContact",
            "assistantActionId", "transcript", "transcriptionFailed", "documentAction");
        personalMessageSchema.Properties!["form"] = new OpenApiSchema
        {
            OneOf =
            [
                new OpenApiSchema { Type = JsonSchemaType.Null },
                new OpenApiSchemaReference(personalForm, document),
            ],
        };
        schemas[personalMessage] = personalMessageSchema;
        var personalPageSchema = WithoutFileProperties(page);
        personalPageSchema.Properties!["items"] = new OpenApiSchema
        {
            Type = JsonSchemaType.Array,
            Items = new OpenApiSchemaReference(personalMessage, document),
        };
        schemas[personalPage] = personalPageSchema;
        detail["messages"] = new OpenApiSchemaReference(personalPage, document);
    }

    private static OpenApiSchema WithoutFileProperties(OpenApiSchema schema, params string[] names) => new()
    {
        Type = schema.Type,
        Required = schema.Required,
        Properties = schema.Properties?.Where(property => !names.Contains(property.Key, StringComparer.Ordinal))
            .ToDictionary(property => property.Key, property => property.Value, StringComparer.Ordinal),
        Description = schema.Description,
    };

    private static void DescribeChatFiles(OpenApiOperation operation, string path, HttpMethod method)
    {
        if (method == HttpMethod.Post && path.EndsWith(AttachmentPath, StringComparison.Ordinal))
        {
            operation.Parameters ??= [];
            if (!operation.Parameters.Any(parameter => parameter.In == ParameterLocation.Path && parameter.Name == "id"))
                operation.Parameters.Add(new OpenApiParameter
                {
                    Name = "id",
                    In = ParameterLocation.Path,
                    Required = true,
                    Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uuid" },
                });
            operation.RequestBody = new OpenApiRequestBody
            {
                Required = true,
                Content = new Dictionary<string, OpenApiMediaType>
                {
                    ["multipart/form-data"] = new()
                    {
                        Schema = new OpenApiSchema
                        {
                            Type = JsonSchemaType.Object,
                            Required = new HashSet<string>(StringComparer.Ordinal) { "file" },
                            Properties = new Dictionary<string, IOpenApiSchema>
                            {
                                ["file"] = new OpenApiSchema { Type = JsonSchemaType.String, Format = "binary" },
                                ["text"] = new OpenApiSchema { Type = JsonSchemaType.String, MaxLength = WhatsAppTextLimits.ChatFileCaption },
                            },
                        },
                    },
                },
            };
            operation.Extensions!["x-idempotency-mode"] = new JsonNodeExtension(JsonValue.Create(nameof(IdempotencyMode.DurableReference))!);
            Append(operation, "Acepta un archivo de la conversación y un texto opcional. Devuelve el identificador del mensaje aceptado.");
        }
        if (method != HttpMethod.Get || !path.Contains(ChatFilePath, StringComparison.Ordinal)) return;

        var thumbnail = path.EndsWith("/thumbnail", StringComparison.Ordinal);
        HttpFileContractDocumentation.Describe(operation, thumbnail, ranges: !thumbnail);
        if (thumbnail)
        {
            Append(operation, "Miniatura JPEG en línea del archivo del mensaje.");
            return;
        }

        operation.Parameters ??= [];
        operation.Parameters.Add(new OpenApiParameter
        {
            Name = "Range",
            In = ParameterLocation.Header,
            Description = "Rango de bytes para audio o video.",
            Schema = new OpenApiSchema { Type = JsonSchemaType.String },
        });
        Append(operation, "Original del archivo: foto, audio y video en línea, otros documentos como adjunto.");
    }

    private static void AddChatFileErrors(string path, List<HttpContractError> errors, Action<int, string, string?> add)
    {
        if (path.Contains(ChatFilePath, StringComparison.Ordinal))
            add(404, WhatsAppErrors.ChatFileNotFoundCode, null);
        if (!path.EndsWith(AttachmentPath, StringComparison.Ordinal)) return;

        errors.Add(HttpContractDocumentation.CoreError(400, "Validation.Failed"));
        errors.Add(HttpContractDocumentation.CoreError(400, "Request.IdempotencyKeyRequired"));
        errors.Add(HttpContractDocumentation.CoreError(409, "Request.InProgress"));
        errors.Add(HttpContractDocumentation.CoreError(422, "Request.IdempotencyKeyReused"));
        add(400, WhatsAppErrors.ChatFileTooLargeCode, "file");
        add(413, WhatsAppErrors.ChatFileTooLargeCode, "file");
        add(400, WhatsAppErrors.ChatFileUnsupportedCode, "file");
        add(400, WhatsAppErrors.ChatUploadTimedOutCode, null);
        add(409, WhatsAppErrors.ConversationTakenByOtherCode, null);
        add(409, WhatsAppErrors.ConversationReadOnlyCode, null);
        add(409, WhatsAppErrors.ConversationWindowClosedCode, null);
        add(409, WhatsAppErrors.ConversationReconnectRequiredCode, null);
        add(409, WhatsAppErrors.ConversationPaymentRequiredCode, null);
        add(429, WhatsAppErrors.ChatUploadBusyCode, null);
        add(429, WhatsAppErrors.ChatUploadQueueFullCode, null);
    }
}
