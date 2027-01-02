using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;

/// <summary>
/// Dice qué pide una persona antes de llevarle el mensaje a su Asistente. Lo paga la organización, con el modelo de las conversaciones
/// de WhatsApp. No lee datos ni contesta. Ante una falla no adivina: devuelve el error y el mensaje sigue con quien atiende hoy.
/// </summary>
public interface ILinkedPersonClassifier
{
    Task<Result<LinkedPersonIntent>> ClassifyAsync(LinkedPersonClassification input, CancellationToken ct);
}
