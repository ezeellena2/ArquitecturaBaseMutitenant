namespace ArquitecturaBaseMultitenant.Domain.Assistant;

public enum AssistantHomeAuthoringKind { Form, Catalog, Continue }

/// <summary>Una continuación calificada del mismo turno del Inicio. Sin texto del usuario ni datos de la propuesta.</summary>
public sealed record AssistantHomeAuthoringHandoff(AssistantHomeAuthoringKind Kind, Guid? PreviousProposalId, Guid ModelId,
    string ProviderModelId, string Effort);
