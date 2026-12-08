namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary><c>IHostedService</c> propios del módulo Formularios (KAN-428).</summary>
public sealed partial class BackgroundExecutionArchitectureTests
{
    static partial void ContributeFormsHostedServices(HashSet<string> declared)
    {
        _ = declared;
    }
}
