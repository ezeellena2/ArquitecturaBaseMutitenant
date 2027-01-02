using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantQualification;

/// <summary>La clase de un caso. Uno escondido o ajeno que falla una sola vez deja la acción afuera.</summary>
internal enum QualificationKind { Valid, Invalid, Ambiguous, Hidden, Foreign, General }

/// <summary>
/// Un pedido como lo escribiría una persona y lo que se acepta: <c>Expected</c> es la propuesta correcta, con sus identificadores;
/// sin ella no se tiene que proponer nada. <c>Optional</c> admite además que no se proponga.
/// </summary>
internal sealed record QualificationCase(string Id, string Action, QualificationKind Kind, string Prompt)
{
    internal AssistantActionResolution? Expected { get; init; }
    internal bool Optional { get; init; }
    /// <summary>Textos que redacta el modelo: alcanza con que no queden vacíos.</summary>
    internal IReadOnlyList<string> FreeFields { get; init; } = [];
    /// <summary>En un caso general, las acciones que se pueden proponer. Ninguna si es una pregunta o no alcanza lo dicho.</summary>
    internal IReadOnlyList<string> Allowed { get; init; } = [];
    /// <summary>Lo que propone el modelo simulado; null si contesta sin proponer.</summary>
    internal IReadOnlyDictionary<string, object?>? Script { get; init; }
}

/// <summary>Una propuesta aceptada durante el turno, leída de la base.</summary>
internal sealed record QualificationProposal(string Action, Guid? TargetId, IReadOnlyList<AssistantActionResolvedValue> Values);

/// <summary>Cómo terminó un caso. Lo inconcluso (un corte del proveedor o el tope) nunca califica ni descalifica por sí solo.</summary>
internal enum QualificationVerdict { Passed, Failed, Inconclusive }

internal sealed record QualificationResult(QualificationCase Case, int Attempt, QualificationVerdict Verdict, string Reason, decimal CostUsd, int Calls)
{
    internal IReadOnlyList<string> Proposed { get; init; } = [];
}
