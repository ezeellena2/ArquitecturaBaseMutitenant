using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Declara en el catálogo cerrado de mensajería el mensaje <see cref="ExecuteAssistantTurn"/> sobre la cola dedicada
/// <c>assistant</c> (KAN-426, ADR 0076 §4). El turno gobierna su plazo (<see cref="AssistantOptions.TurnTimeout"/>) y después se
/// cierra con el suyo (<see cref="AssistantOptions.FinalizationTimeout"/>): la cola no le corta el token antes. La señal de los avisos
/// del tope (<see cref="RecheckAssistantBudgetAlerts"/>) va en la cola común.
/// </summary>
internal sealed class AssistantQueuedMessageContributor(IOptions<AssistantOptions> options) : IQueuedMessageContributor, IWorkFunctionContributor
{
    public IEnumerable<WorkFunction> Functions { get; } =
    [
        new("assistant.conversations", true, AssistantTexts.ResourceManager),
        new("assistant.budget", false, AssistantTexts.ResourceManager),
    ];

    public const string QueueName = "assistant";
    public const string ExecuteTurnIdentity = "assistant.execute-turn";
    public const string TranscribeAudioIdentity = "assistant.transcribe-audio";
    public const string RecheckBudgetAlertsIdentity = "assistant.recheck-budget-alerts";
    public const string DeleteReleasedFilesIdentity = "assistant.delete-released-files";

    public IEnumerable<QueuedMessageDefinition> Messages
    {
        get
        {
            yield return QueuedMessageDefinition.For<TranscribeAssistantAudio>(
                TranscribeAudioIdentity, [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)],
                requiresKeyRing: true, runsAsPlatform: false, queue: QueueName,
                executionTimeout: ExecutionTimeout(options.Value),
                fairness: QueuedMessageFairness.Bounded("Un audio por pregunta de una persona, con el cupo diario del Asistente por organización y por persona.")) with
            { Function = "assistant.conversations", ResolvesTenantKind = true, OnInterruption = QueuedMessageInterruption.RetryThenClose };
            yield return QueuedMessageDefinition.For<ExecuteAssistantTurn>(
                ExecuteTurnIdentity,
                [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)],
                requiresKeyRing: true,
                runsAsPlatform: true,
                queue: QueueName,
                executionTimeout: ExecutionTimeout(options.Value),
                fairness: QueuedMessageFairness.Bounded("Un turno por pregunta de una persona, con el cupo diario del Asistente por organización y por persona, y hasta las consultas a la vez de cada organización y de la clave de Plataforma (KAN-708): la que no tiene lugar espera fuera de la cola.")) with
            { Function = "assistant.conversations", ResolvedBy = QueuedMessageResolution.SameWork };
            // Va en la cola común: solo lee y escribe en la base. Repetirla no manda otro correo, porque el aviso y sus correos se confirman
            // juntos bajo su bloqueo. Los reintentos cubren un día, el plazo de un aviso; agotados, queda en la cola de fallidos.
            yield return QueuedMessageDefinition.For<RecheckAssistantBudgetAlerts>(
                RecheckBudgetAlertsIdentity,
                QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
                requiresKeyRing: true,
                runsAsPlatform: true,
                fairness: QueuedMessageFairness.Bounded("Una señal por cambio que puede darle destinatario a un aviso, y una por aviso: hasta cuatro por organización y mes.")) with
            { Function = "assistant.budget", OnInterruption = QueuedMessageInterruption.Retry };
            // Espera al almacén, como el borrado del núcleo: va en su cola. Borrar un archivo es repetible y no usa las claves. Agotados los
            // reintentos, lo pide otra vez la limpieza diaria.
            yield return QueuedMessageDefinition.For<DeleteReleasedAssistantFiles>(
                DeleteReleasedFilesIdentity,
                QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
                requiresKeyRing: false,
                runsAsPlatform: false,
                queue: CoreQueueNames.Files,
                executionTimeout: TimeSpan.FromMinutes(2),
                fairness: QueuedMessageFairness.Bounded("Una por conversación o adjunto con archivos que borra una persona, una por baja de cuenta y una por organización en cada vuelta de la limpieza diaria. Cada una borra hasta cien y, si queda más, deja otra: las que llegan juntas no repiten nada.")) with
            { Function = "files", OnInterruption = QueuedMessageInterruption.Retry };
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
