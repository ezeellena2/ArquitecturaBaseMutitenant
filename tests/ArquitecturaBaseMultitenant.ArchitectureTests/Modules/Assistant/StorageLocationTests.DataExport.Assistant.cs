namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>Conversaciones personales y nombres de archivos, sin trabajos ni datos internos del Asistente.</summary>
public sealed partial class StorageLocationTests
{
    static partial void AddAssistantExportTables(Dictionary<string, string> sources, Dictionary<string, string> excluded)
    {
        sources.Add("tenant.AssistantConversations", "AssistantDataExportSource");
        sources.Add("tenant.AssistantConversationActivities", "AssistantDataExportSource");
        sources.Add("tenant.AssistantMessages", "AssistantDataExportSource");
        sources.Add("tenant.AssistantAttachments", "AssistantDataExportSource");
        excluded.Add("platform.AssistantNoticeAcceptances", "Aviso global que incluye accesos de Empresa y Plataforma.");
        excluded.Add("tenant.AssistantTurns", "Trabajo interno del turno.");
        excluded.Add("tenant.AssistantDurableOperations", "Operaciones internas y referencias a otros sujetos.");
        excluded.Add("tenant.AssistantFileCleanups", "Limpieza y claves de almacenamiento.");
        excluded.Add("tenant.AssistantUsageFacts", "Mediciones técnicas de consumo.");
    }
}
