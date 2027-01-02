namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>El lector de Soporte espera la señal de su canal local acotado, sin temporizador ni sondeo.</summary>
public sealed partial class BackgroundExecutionArchitectureTests
{
    static partial void ContributeHelpdeskHostedServices(HashSet<string> declared)
    {
        declared.Add("HelpdeskFailureWorker");
        declared.Add("HelpdeskVideoToolsBootstrap");
    }
}
