using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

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

    /// <summary>
    /// Depreca en Meta el Flow publicado (E17, B10). Un 2xx con <c>success</c> es definitivo; todo 4xx se consulta con
    /// <see cref="CheckDeprecationAsync"/> antes de clasificarse, y nunca se repite a ciegas; 5xx, 429, tiempo agotado y cuerpo
    /// ilegible quedan sin confirmar.
    /// </summary>
    Task<WhatsAppFlowDeprecationOutcome> DeprecateAsync(string wabaId, string metaFlowId, string flowName, string token, CancellationToken ct);

    /// <summary>
    /// Consulta el Flow por id, nombre técnico y WABA (E17, B10): solo cuenta si los tres son los del binding. Uno que Meta no encuentra
    /// se busca en el listado completo de su cuenta, porque Meta responde igual por uno que no existe y por uno que el token no puede ver.
    /// </summary>
    Task<WhatsAppFlowDeprecationCheck> CheckDeprecationAsync(string wabaId, string metaFlowId, string flowName, string token, CancellationToken ct);
}
