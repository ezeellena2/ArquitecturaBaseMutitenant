using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using MvcJsonOptions = Microsoft.AspNetCore.Mvc.JsonOptions;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp;

/// <summary>Arma la respuesta de cualquier herramienta MCP con el JSON, los códigos y los textos de la ruta HTTP.</summary>
internal sealed class McpToolResults(IHttpContextAccessor accessor, IOptions<MvcJsonOptions> jsonOptions, ProblemDetailsFactory problems)
{
    private readonly JsonSerializerOptions _viewJson = new(jsonOptions.Value.JsonSerializerOptions) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    internal CallToolResult Success(object? value) => Pack(value, false);

    /// <summary>Una vista: el texto es lo único que lee la IA, y <paramref name="meta"/>, lo que necesita la vista para seguir.</summary>
    internal CallToolResult View(object view, string text, JsonObject? meta = null) => new()
    {
        StructuredContent = ToViewJson(view),
        Content = [new TextContentBlock { Text = text }],
        Meta = meta,
    };

    /// <summary>El JSON del contrato de la vista: lo que falta se omite, nunca va nulo.</summary>
    internal JsonElement ToViewJson(object value) => JsonSerializer.SerializeToElement(value, _viewJson);

    private JsonElement ToJson(object? value) => JsonSerializer.SerializeToElement(value, jsonOptions.Value.JsonSerializerOptions);

    /// <summary>El texto de un código, del núcleo o de un módulo, en el idioma del pedido.</summary>
    internal string TextOf(string code) => ProblemDetailsMapper.FindText(code, accessor.HttpContext!) ?? McpTexts.Get("Unexpected");

    internal CallToolResult Error(Error error)
    {
        // Con el texto del módulo y los errores de cada campo, como en la ruta HTTP: así quien llama sabe qué corregir.
        var details = ProblemDetailsMapper.FromError(error, problems, accessor.HttpContext!);
        if (error.Code == CapabilityErrors.CompanyRequiredCode && error.Metadata?["choices"] is IReadOnlyList<CapabilityCompanyChoice> choices)
            return Pack(new
            {
                Code = CapabilityData.CompanyRequired,
                details.Detail,
                Choices = choices,
                TraceId = details.Extensions[ProblemDetailsMapper.TraceIdExtension]
            }, true);
        details.Extensions.TryGetValue(ProblemDetailsMapper.ErrorsExtension, out var errors);
        return Pack(new ToolError(error.Code, details.Detail, errors, details.Extensions[ProblemDetailsMapper.TraceIdExtension]), true);
    }

    private CallToolResult Pack(object? value, bool failed)
    {
        var structured = ToJson(value);
        return new CallToolResult
        {
            IsError = failed,
            StructuredContent = structured,
            Content = [new TextContentBlock { Text = structured.GetRawText() }],
        };
    }

    /// <summary>Un rechazo para quien llama por MCP: el mismo código, texto y campos que da la ruta HTTP.</summary>
    private sealed record ToolError(string Code, string? Detail,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] object? Errors, object? TraceId);
}
