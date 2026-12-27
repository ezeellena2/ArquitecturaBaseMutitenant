using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;

/// <summary>Arma el archivo de una conversación exportada, en Markdown o en PDF, sin nombrar a quien ya no corresponde.</summary>
public interface IAssistantExportRenderer
{
    AssistantFileResponse Render(AssistantConversationSummaryResponse conversation, IReadOnlyList<AssistantMessageResponse> messages, AssistantExportFormat format, AssistantExportRedaction? redaction = null, IReadOnlyDictionary<string, string>? screenNames = null);
}
