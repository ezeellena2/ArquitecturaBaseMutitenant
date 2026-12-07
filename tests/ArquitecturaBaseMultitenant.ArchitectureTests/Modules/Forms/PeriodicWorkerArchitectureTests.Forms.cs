namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>Worker periódico heredado del módulo Formularios (lista cerrada hasta KAN-398).</summary>
public sealed partial class PeriodicWorkerArchitectureTests
{
    static partial void ContributeFormsWorkers(HashSet<string> declared)
    {
        declared.Add("FormPublicationWorker");
    }
}
