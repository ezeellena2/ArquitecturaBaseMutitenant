using System.Text.Json;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Reconstruye la consulta ofrecida en el mensaje de esta conversación. Se usa bajo el bloqueo de admisión y otra
/// vez al tomar el turno. El cliente solo elige entre identificadores, nunca decide la consulta ni sus parámetros.
/// </summary>
internal static class AssistantCompanyChoicePolicy
{
    internal static async Task<Result<AssistantSelectedQuery>> ResolveAsync(AssistantConversationPolicy policy,
        AssistantMessageResponse? offer, AssistantMessageChoiceInput selection, CancellationToken ct)
    {
        if (offer is not
            {
                Role: AssistantMessageRole.Assistant, Status: AssistantMessageStatus.Complete,
                ChoiceQuery: { } query, ChoiceOrigin: { Arguments.ValueKind: JsonValueKind.Object } origin
            }
            || offer.Id != selection.MessageId) return AssistantErrors.QuickQueryNotAvailable;

        // La misma comprobación de versión, permisos y empresas activas que al reabrir los botones.
        var visible = await policy.FilterHistoryLinksAsync([offer], ct);
        if (visible.IsFailure) return visible.Error;
        var selected = visible.Value.Single().Choices?.FirstOrDefault(row => row.Id == selection.ChoiceId.ToString("D"));
        if (selected is null) return AssistantErrors.QuickQueryNotAvailable;
        var arguments = JsonObject.Create(origin.Arguments)!;
        if (arguments.ContainsKey("companyId")) return AssistantErrors.QuickQueryNotAvailable;
        arguments.Add("companyId", selection.ChoiceId);
        return new AssistantSelectedQuery(query, selection.ChoiceId, selected.Label, JsonSerializer.SerializeToElement(arguments));
    }
}
