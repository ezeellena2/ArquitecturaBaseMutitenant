using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools.Business;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.AI;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantChannelAuthoringToolInvoker(AssistantAuthoringTools authoring, IStructuredAuthoring forms,
    IExecutionActorContext actors)
{
    internal async Task<Result<AssistantChannelAuthoringTools>> BuildAsync(CancellationToken ct)
    {
        var keys = await authoring.ChannelOfferedAsync(ct);
        if (keys.Count == 0 || actors.Actor is not { } actor) return ConversationAgentErrors.Unavailable;
        var culture = CultureInfo.GetCultureInfo(actor.Culture);
        var definitions = keys.Order(StringComparer.Ordinal).Select(key => (AITool)AIFunctionFactory.CreateDeclaration(key,
            Resources.AssistantToolTexts.ResourceManager.GetString("Tool." + key, culture)
                ?? throw new InvalidOperationException("The authoring tool resource is missing."), AssistantAuthoringTools.Schema(key))).ToArray();
        return new AssistantChannelAuthoringTools(keys, definitions, culture);
    }

    internal async Task<Result<AssistantToolExecution>> ExecuteAsync(FunctionCallContent function, IReadOnlySet<string> offered,
        StructuredAuthoringSpreadsheetInput? spreadsheet, CancellationToken ct)
    {
        if (!offered.Contains(function.Name) || !(await authoring.ChannelOfferedAsync(ct)).Contains(function.Name))
            return AssistantErrors.QuickQueryNotAvailable;
        var arguments = function.Arguments is null ? JsonSerializer.SerializeToElement(new { })
            : JsonSerializer.SerializeToElement(function.Arguments);
        return await AssistantAuthoringTools.ExecuteInScopeAsync(forms, function.Name, arguments, offered, alreadyProposed: false, spreadsheet, ct);
    }
}

internal sealed record AssistantChannelAuthoringTools(IReadOnlySet<string> Keys, IReadOnlyList<AITool> Definitions, CultureInfo Culture)
{
    internal AssistantChannelAuthoringTools Restrict(AssistantChannelAuthoringIntent intent) => this with
    {
        Keys = Keys.Where(key => AssistantChannelAuthoringIntentPolicy.Offers(intent, key)).ToHashSet(StringComparer.Ordinal),
        Definitions = [.. Definitions.OfType<AIFunctionDeclaration>().Where(tool => AssistantChannelAuthoringIntentPolicy.Offers(intent, tool.Name))],
    };
}
