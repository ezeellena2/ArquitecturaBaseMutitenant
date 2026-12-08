namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary><c>IHostedService</c> propios de un solo paso en el arranque del módulo WhatsApp (KAN-428).</summary>
public sealed partial class BackgroundExecutionArchitectureTests
{
    static partial void ContributeWhatsAppHostedServices(HashSet<string> declared)
    {
        declared.Add("WhatsAppWebhookOffNotice");
        declared.Add("WhatsAppPlatformChannelBootstrap");
    }
}
