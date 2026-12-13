using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools.Business;
using ArquitecturaBaseMultitenant.Domain.Common;
using Microsoft.Extensions.AI;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal enum AssistantChannelAuthoringIntent { Normal, Form, Catalog, Continue, Clarify }

internal static class AssistantChannelAuthoringIntentPolicy
{
    private const string ToolKey = "classify_channel_authoring";

    internal static AITool Declare(CultureInfo culture)
    {
        const string schema = """
            {"type":"object","additionalProperties":false,"required":["intent"],"properties":{
                "intent":{"type":"string","enum":["form","catalog","continue","clarify","normal"]},
                "question":{"type":"string","description":"One plain-text question for an underspecified authoring request"}
            }}
            """;
        using var document = JsonDocument.Parse(schema);
        var description = Resources.AssistantTexts.ResourceManager.GetString("Runtime.ChannelAuthoringIntent", culture)
            ?? throw new InvalidOperationException("The channel authoring intent resource is missing.");
        return AIFunctionFactory.CreateDeclaration(ToolKey, description, document.RootElement.Clone());
    }

    internal static AssistantChannelAuthoringIntent Parse(IReadOnlyList<FunctionCallContent> calls, bool hasContinuation)
    {
        if (calls.Count != 1 || calls[0].Name != ToolKey || calls[0].Arguments is not { Count: 1 or 2 } arguments
            || !arguments.TryGetValue("intent", out var argument)) return AssistantChannelAuthoringIntent.Normal;
        var intent = ReadText(argument);
        if (arguments.Count == 2 && (intent != "clarify" || !arguments.ContainsKey("question")))
            return AssistantChannelAuthoringIntent.Normal;
        return intent switch
        {
            "form" => AssistantChannelAuthoringIntent.Form,
            "catalog" => AssistantChannelAuthoringIntent.Catalog,
            "continue" when hasContinuation => AssistantChannelAuthoringIntent.Continue,
            "clarify" => AssistantChannelAuthoringIntent.Clarify,
            _ => AssistantChannelAuthoringIntent.Normal,
        };
    }

    internal static string? Question(FunctionCallContent call)
    {
        if (call.Arguments?.TryGetValue("question", out var value) != true || ReadText(value)?.Trim() is not { } question
            || question.Length is < 2 or > ConversationAgentContractLimits.MaxReplyLength
            || question.IndexOf('?') != question.Length - 1 || question.Any(char.IsControl) || question.Any(char.IsNumber)
            || question.Contains("://", StringComparison.Ordinal) || question.Contains("www.", StringComparison.OrdinalIgnoreCase))
            return null;
        return question;
    }

    private static string? ReadText(object? value) =>
        value is JsonElement { ValueKind: JsonValueKind.String } json ? json.GetString() : value as string;

    internal static bool Offers(AssistantChannelAuthoringIntent intent, string tool) => tool switch
    {
        AssistantAuthoringTools.ProposeForm => intent == AssistantChannelAuthoringIntent.Form,
        AssistantAuthoringTools.ProposeCatalog => intent == AssistantChannelAuthoringIntent.Catalog,
        _ => true,
    };
}
