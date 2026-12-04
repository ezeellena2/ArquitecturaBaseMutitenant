using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;

/// <summary>
/// Cliente HTTP hacia la Graph API de Meta para publicar y verificar WhatsApp Flows sin exponer mensajes crudos de Meta (E14, §14 y B6).
/// </summary>
public interface IWhatsAppFlowClient
{
    Task<WhatsAppFlowAccountCheckResult> CheckWabaPhonesAsync(string wabaId, string token, CancellationToken ct);

    Task<WhatsAppFlowCreateResult> CreateAsync(string wabaId, string token, string flowName, CancellationToken ct);

    Task<WhatsAppFlowUploadResult> UploadFlowJsonAsync(string metaFlowId, string token, byte[] flowJsonUtf8, CancellationToken ct);

    Task<WhatsAppFlowPublishResult> PublishAsync(string metaFlowId, string token, CancellationToken ct);

    Task<WhatsAppFlowVerifyResult> VerifyAsync(string wabaId, string metaFlowId, string token, CancellationToken ct);

    Task<WhatsAppFlowPreviewResult> GetPreviewAsync(string metaFlowId, string token, CancellationToken ct);
}
