using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using Microsoft.OpenApi;

namespace ArquitecturaBaseMultitenant.Api.Modules.Assistant;

internal sealed partial class AssistantContractContributor
{
    private const string AudioPath = "/api/organization/assistant/audio";
    private static readonly string[] AudioTypes = ["audio/webm", "audio/mp4"];

    private static bool IsAudio(string path) => path == AudioPath || path.StartsWith(AudioPath + "/", StringComparison.Ordinal);

    private static bool AppliesToAudio(string code, HttpMethod method) => method == HttpMethod.Get
        ? code == "Assistant.Audio.NotFound"
        : code is "Assistant.Audio.NotFound" or "Assistant.Audio.Unreadable" or "Assistant.Settings.NotConfigured"
            or "Assistant.Notice.AcceptanceRequired" or "Assistant.Attachment.UploadBusy" or "Assistant.Attachment.UploadQueueFull"
            or "Assistant.Attachment.UploadTimedOut" or "Assistant.Audio.RequestConflict"
            or "Assistant.Limit.DailyReached" or "Assistant.Limit.MonthlyReached";

    private static void DescribeAudio(OpenApiOperation operation, string path, HttpMethod method)
    {
        if (!IsAudio(path)) return;
        if (method == HttpMethod.Post)
        {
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
                            Required = new HashSet<string>(StringComparer.Ordinal) { "file", "requestId" },
                            Properties = new Dictionary<string, IOpenApiSchema>
                            {
                                ["requestId"] = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uuid" },
                                ["file"] = new OpenApiSchema
                                {
                                    Type = JsonSchemaType.String,
                                    Format = "binary",
                                    Description = $"Grabación WebM o MP4 comprobada por sus bytes. Hasta {AssistantTechnicalLimits.MaxAudioBytes} bytes."
                                },
                            },
                        },
                    },
                },
            };
            HttpContractDocumentation.AddJsonResponseExample(operation, "202", "pending", """{"state":"Pending"}""");
            return;
        }

        if (operation.Responses?["200"] is not OpenApiResponse response) return;
        response.Headers ??= new Dictionary<string, IOpenApiHeader>();
        response.Headers["Cache-Control"] = ExpectedAudioHeader("no-store");
        if (path.EndsWith("/file", StringComparison.Ordinal))
        {
            response.Headers["X-Content-Type-Options"] = ExpectedAudioHeader("nosniff");
            response.Content = AudioTypes.ToDictionary(type => type, _ => new OpenApiMediaType
            {
                Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "binary" },
            }, StringComparer.Ordinal);
            return;
        }

        HttpContractDocumentation.AddJsonResponseExample(operation, "200", "pending", """{"state":"Pending"}""");
        HttpContractDocumentation.AddJsonResponseExample(operation, "200", "ready", """{"state":"Ready","transcript":"Quiero revisar las reparaciones de hoy."}""");
        HttpContractDocumentation.AddJsonResponseExample(operation, "200", "failed", """{"state":"Failed","error":"No pudimos usar ese audio. Grabalo de nuevo."}""");
    }

    private static OpenApiHeader ExpectedAudioHeader(string value) => new()
    {
        Schema = new OpenApiSchema { Type = JsonSchemaType.String, Enum = [JsonValue.Create(value)!] },
    };
}
