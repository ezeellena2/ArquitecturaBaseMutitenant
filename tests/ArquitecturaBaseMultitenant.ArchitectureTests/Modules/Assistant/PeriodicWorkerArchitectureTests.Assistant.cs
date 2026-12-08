namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>Workers periódicos heredados del módulo Asistente (lista cerrada hasta KAN-398).</summary>
public sealed partial class PeriodicWorkerArchitectureTests
{
    static partial void ContributeAssistantWorkers(HashSet<string> declared)
    {
        declared.Add("AssistantTurnWorker");
    }
}
