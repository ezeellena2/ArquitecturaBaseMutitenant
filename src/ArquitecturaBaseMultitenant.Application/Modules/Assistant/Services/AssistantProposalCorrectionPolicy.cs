using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Decide si dos propuestas apuntan al mismo destino resuelto, sin fiarse de una instrucción del modelo.</summary>
internal static class AssistantProposalCorrectionPolicy
{
    internal static bool Corrects(AssistantProposalBase previous, AssistantActionResolution next)
    {
        if (previous.ActionKey != next.Action.Key || previous.TargetId != next.TargetId) return false;
        var stored = AssistantTurnJson.Restore<AssistantProposalValues>(previous.Values);
        if (next.Action.Requirement.CompanyField is { } company && !SameReference(company)) return false;
        if (next.TargetId is not null) return true;
        if (next.Action.Target is not null) return false;

        // Una invitación sigue siendo para la misma dirección aunque se corrijan los roles.
        var emails = next.Action.Fields.Where(field => field.Required && field.Type == AssistantActionFieldType.Email).ToArray();
        if (emails.Length == 1) return SameReference(emails[0].Name);
        // Sin destino inequívoco solo reconocemos la misma propuesta completa, nunca un parecido.
        return next.Values.Count != 0 && next.Values.Count == stored.Values.Count && next.Values.Zip(stored.Values).All(pair =>
            pair.First.Field == pair.Second.Field && pair.First.Doubt is null && pair.Second.Doubt is null &&
            JsonElement.DeepEquals(pair.First.Written, pair.Second.Written) &&
            JsonElement.DeepEquals(pair.First.Resolved ?? pair.First.Written, pair.Second.Resolved ?? pair.Second.Written));

        bool SameReference(string field)
        {
            var old = stored.Values.Where(item => item.Field == field).ToArray();
            var current = next.Values.Where(item => item.Field == field).ToArray();
            return old is [{ Doubt: null, Resolved: { ValueKind: JsonValueKind.String } before }]
                && current is [{ Doubt: null, Resolved: { ValueKind: JsonValueKind.String } after }]
                && !string.IsNullOrWhiteSpace(before.GetString()) && before.GetString() == after.GetString();
        }
    }
}
