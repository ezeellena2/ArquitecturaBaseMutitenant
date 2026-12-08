namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary><c>IHostedService</c> propios del módulo Asistente (KAN-428).</summary>
public sealed partial class BackgroundExecutionArchitectureTests
{
    static partial void ContributeAssistantHostedServices(HashSet<string> declared)
    {
        _ = declared;
    }
}
