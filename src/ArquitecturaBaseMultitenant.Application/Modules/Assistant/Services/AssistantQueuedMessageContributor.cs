using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Declara en el catálogo cerrado de mensajería el mensaje <see cref="ExecuteAssistantTurn"/> sobre la cola dedicada
/// <c>assistant</c> (KAN-426, ADR 0076 §4). El turno gobierna su plazo (<see cref="AssistantOptions.TurnTimeout"/>) y después se
/// cierra con el suyo (<see cref="AssistantOptions.FinalizationTimeout"/>): la cola no le corta el token antes.
/// </summary>
internal sealed class AssistantQueuedMessageContributor(IOptions<AssistantOptions> options) : IQueuedMessageContributor
{
    public const string QueueName = "assistant";
    public const string ExecuteTurnIdentity = "assistant.execute-turn";
    public const string TranscribeAudioIdentity = "assistant.transcribe-audio";

    public IEnumerable<QueuedMessageDefinition> Messages
    {
        get
        {
            yield return QueuedMessageDefinition.For<TranscribeAssistantAudio>(
                TranscribeAudioIdentity, [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)],
                requiresKeyRing: true, runsAsPlatform: false, queue: QueueName,
                executionTimeout: ExecutionTimeout(options.Value),
                fairness: QueuedMessageFairness.Bounded("Un audio por pregunta de una persona, con el cupo diario del Asistente por organización y por persona.")) with
            { ResolvesTenantKind = true, OnInterruption = QueuedMessageInterruption.RetryThenClose };
            yield return QueuedMessageDefinition.For<ExecuteAssistantTurn>(
                ExecuteTurnIdentity,
                [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)],
                requiresKeyRing: true,
                runsAsPlatform: true,
                queue: QueueName,
                executionTimeout: ExecutionTimeout(options.Value),
                fairness: QueuedMessageFairness.Bounded("Un turno por pregunta de una persona, con el cupo diario del Asistente por organización y por persona, y hasta las consultas a la vez de cada organización y de la clave de Plataforma (KAN-708): la que no tiene lugar espera fuera de la cola."));
        }
    }

    /// <summary>El plazo del turno y dos cierres (el del turno y, si falla, el de rescate), sin pasar el tope de la cola.</summary>
    internal static TimeSpan ExecutionTimeout(AssistantOptions options)
    {
        // El catálogo se construye al arrancar; el plazo real del turno se captura desde Plataforma.
        // La envoltura admite el máximo operativo de 15 minutos sin reconstruir el catálogo.
        var turn = TimeSpan.FromSeconds(AssistantOperationPolicy.MaxTurnTimeoutSeconds) + options.FinalizationTimeout + options.FinalizationTimeout;
        return turn < QueuedMessageDefinition.MaxExecutionTimeout ? turn : QueuedMessageDefinition.MaxExecutionTimeout;
    }
}
