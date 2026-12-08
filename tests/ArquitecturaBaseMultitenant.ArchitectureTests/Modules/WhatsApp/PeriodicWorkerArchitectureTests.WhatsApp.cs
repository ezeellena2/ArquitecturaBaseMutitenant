namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>Workers periódicos heredados del módulo WhatsApp (lista cerrada hasta KAN-398).</summary>
public sealed partial class PeriodicWorkerArchitectureTests
{
    static partial void ContributeWhatsAppWorkers(HashSet<string> declared)
    {
        declared.Add("WhatsAppBroadcastWorker");
        declared.Add("WhatsAppFlowDeprecationWorker");
        declared.Add("WhatsAppInboundProcessor");
        declared.Add("WhatsAppPlatformChannelWorker");
        declared.Add("WhatsAppWaitingNoticeWorker");
    }
}
