using System.Text.Json;

namespace ArquitecturaBaseMultitenant.Application.Models.StructuredData;

public sealed record StructuredRuleRequest(string Text, IReadOnlyList<StructuredOfferQuestion> Questions)
{
    public override string ToString() => nameof(StructuredRuleRequest);
}

/// <summary>Propuesta del agente que el módulo dueño interpreta y valida con su catálogo de reglas.</summary>
public sealed record StructuredRuleDraft(JsonElement Rule)
{
    public override string ToString() => nameof(StructuredRuleDraft);
}
