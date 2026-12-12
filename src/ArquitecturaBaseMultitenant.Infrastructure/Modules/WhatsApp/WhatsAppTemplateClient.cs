using System.Text.Json;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>
/// Las plantillas de una cuenta de WhatsApp en la Graph API (<c>/&lt;WABA_ID&gt;/message_templates</c>): crear con datos
/// posicionales y sus ejemplos, borrar por nombre y listar con su estado. De Meta se conserva solo el código del error.
/// </summary>
internal sealed class WhatsAppTemplateClient(HttpClient client, IOptions<WhatsAppOptions> options) : IWhatsAppTemplateClient
{
    /// <summary>Meta ya tiene ese nombre en ese idioma (código 100, subcódigo 2388024).</summary>
    private const int AlreadyExists = 2388024;
    private const int MaxPages = 50;

    public async Task<Result<WhatsAppMetaTemplate>> CreateAsync(string wabaId, string token, WhatsAppTemplateSubmission submission, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(submission);
        var body = new JsonObject { ["type"] = "BODY", ["text"] = submission.Body };
        if (submission.Examples.Count > 0)
            body["example"] = new JsonObject { ["body_text"] = new JsonArray(new JsonArray([.. submission.Examples.Select(value => (JsonNode)JsonValue.Create(value))])) };
        var components = new JsonArray();
        if (submission.HeaderFormat == WhatsAppTemplateHeaderFormat.Document)
        {
            var sample = await WhatsAppTemplateDocumentUpload.UploadAsync(client, options.Value, token, ct);
            if (sample.IsFailure) return sample.Error;
            components.Add(new JsonObject
            {
                ["type"] = "HEADER",
                ["format"] = "DOCUMENT",
                ["example"] = new JsonObject { ["header_handle"] = new JsonArray(JsonValue.Create(sample.Value)) },
            });
        }
        components.Add(body);
        if (submission.UnsubscribeButton is { } unsubscribe)
            components.Add(new JsonObject { ["type"] = "BUTTONS", ["buttons"] = new JsonArray(new JsonObject { ["type"] = "QUICK_REPLY", ["text"] = unsubscribe }) });
        var payload = new JsonObject
        {
            ["name"] = submission.MetaName,
            ["language"] = submission.MetaLanguage,
            ["category"] = submission.Category.ToString().ToUpperInvariant(),
            ["parameter_format"] = "positional",
            ["components"] = components,
        };
        var created = await WhatsAppMetaGraphClient.SendAsync(client, options.Value.GraphApiVersion, HttpMethod.Post,
            Uri.EscapeDataString(wabaId) + "/message_templates", token, payload, MapError, ct);
        if (created.IsFailure) return created.Error;
        using var document = created.Value;
        var root = document.RootElement;
        return new WhatsAppMetaTemplate(Identifier(root), submission.MetaName, submission.MetaLanguage,
            WhatsAppMetaTemplateValues.Status(WhatsAppMetaJson.Text(root, "status")) ?? WhatsAppTemplateStatus.Pending,
            WhatsAppMetaTemplateValues.Category(WhatsAppMetaJson.Text(root, "category")) ?? submission.Category, null)
        {
            HeaderFormat = submission.HeaderFormat,
            HeaderRead = true,
        };
    }

    public async Task<Result> DeleteAsync(string wabaId, string token, string metaName, CancellationToken ct)
    {
        var deleted = await WhatsAppMetaGraphClient.SendAsync(client, options.Value.GraphApiVersion, HttpMethod.Delete,
            Uri.EscapeDataString(wabaId) + "/message_templates?name=" + Uri.EscapeDataString(metaName), token, null, MapError, ct);
        if (deleted.IsFailure) return deleted.Error;
        deleted.Value.Dispose();
        return Result.Success();
    }

    public async Task<Result<IReadOnlyList<WhatsAppMetaTemplate>>> ListAsync(string wabaId, string token, CancellationToken ct)
    {
        var templates = new List<WhatsAppMetaTemplate>();
        string? after = null;
        for (var page = 0; page < MaxPages; page++)
        {
            var listed = await WhatsAppMetaGraphClient.SendAsync(client, options.Value.GraphApiVersion, HttpMethod.Get,
                Uri.EscapeDataString(wabaId) + "/message_templates?fields=id,name,language,status,category,rejected_reason,components&limit=100"
                + (after is null ? string.Empty : "&after=" + Uri.EscapeDataString(after)), token, null, MapError, ct);
            if (listed.IsFailure) return listed.Error;
            using var document = listed.Value;
            var root = document.RootElement;
            if (WhatsAppMetaJson.TryArray(root, "data", out var data))
                foreach (var item in data.EnumerateArray())
                    if (WhatsAppMetaJson.Text(item, "name") is { Length: > 0 and <= TextLimits.ShortName } name
                        && WhatsAppMetaJson.Text(item, "language") is { Length: > 0 and <= TextLimits.ShortCode } language)
                    {
                        var headerRead = WhatsAppMetaJson.TryArray(item, "components", out var templateComponents);
                        templates.Add(new WhatsAppMetaTemplate(Identifier(item), name, language,
                            WhatsAppMetaTemplateValues.Status(WhatsAppMetaJson.Text(item, "status")),
                            WhatsAppMetaTemplateValues.Category(WhatsAppMetaJson.Text(item, "category")),
                            WhatsAppMetaTemplateValues.Reason(WhatsAppMetaJson.Text(item, "rejected_reason")))
                        {
                            HeaderRead = headerRead,
                            HeaderFormat = headerRead ? ReadHeader(templateComponents) : null,
                        });
                    }
            after = WhatsAppMetaJson.TryProperty(root, "paging", out var paging) && paging.ValueKind == JsonValueKind.Object
                && WhatsAppMetaJson.TryProperty(paging, "next", out _)
                && WhatsAppMetaJson.TryProperty(paging, "cursors", out var cursors)
                ? WhatsAppMetaJson.Text(cursors, "after") : null;
            if (after is null) return templates;
        }
        return templates;
    }

    public async Task<Result<int?>> GetMessagingLimitAsync(string phoneNumberId, string token, CancellationToken ct)
    {
        var read = await WhatsAppMetaGraphClient.SendAsync(client, options.Value.GraphApiVersion, HttpMethod.Get,
            Uri.EscapeDataString(phoneNumberId) + "?fields=whatsapp_business_manager_messaging_limit", token, null, MapError, ct);
        if (read.IsFailure) return read.Error;
        using var document = read.Value;
        return WhatsAppMetaJson.Text(document.RootElement, "whatsapp_business_manager_messaging_limit") switch
        {
            "TIER_UNLIMITED" => (int?)null,
            "TIER_100K" => 100_000,
            "TIER_10K" => 10_000,
            "TIER_2K" => 2_000,
            "TIER_1K" => 1_000,
            // TIER_250 o lo que Meta agregue: el tope más bajo, para no pasarse.
            _ => 250,
        };
    }

    private static Error? MapError(WhatsAppMetaError error) =>
        error.Subcode == AlreadyExists ? WhatsAppErrors.TemplateNameTaken : null;

    private static WhatsAppTemplateHeaderFormat? ReadHeader(JsonElement components)
    {
        foreach (var component in components.EnumerateArray())
            if (WhatsAppMetaJson.Text(component, "type") == "HEADER" && WhatsAppMetaJson.Text(component, "format") == "DOCUMENT")
                return WhatsAppTemplateHeaderFormat.Document;
        return null;
    }

    private static string? Identifier(JsonElement element) =>
        WhatsAppMetaJson.Text(element, "id") is { Length: > 0 and <= WhatsAppTextLimits.MetaIdentifier } id && id.All(char.IsAsciiDigit)
            ? id : null;
}
