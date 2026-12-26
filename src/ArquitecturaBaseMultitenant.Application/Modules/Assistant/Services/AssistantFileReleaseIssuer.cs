using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Suelta los archivos de lo que se borra y pide, en la misma transacción, sacarlos del almacén apenas se confirme (trabajo 19): lo que una
/// persona borra no espera a la limpieza del día.
/// </summary>
internal sealed class AssistantFileReleaseIssuer(IAssistantDurableRepository durable, IAssistantAttachmentRepository attachments,
    IMessageQueue queue, ITenantContext tenant, TimeProvider clock)
{
    internal async Task ReleaseAttachmentAsync(Guid owner, Access access, AssistantAttachmentRow row, uint version, CancellationToken ct)
    {
        await StageAttachmentAsync(owner, access, row, version, ct);
        await RequestAsync(ct);
    }

    /// <summary>Los suelta sin pedir nada, y dice si había. La limpieza del día suelta los de muchas y hace un solo pedido por vuelta.</summary>
    internal Task<bool> StageConversationAsync(Guid owner, Access access, Guid conversationId, CancellationToken ct) =>
        durable.StageFileCleanupAsync(owner, access, conversationId, clock.GetUtcNow().UtcDateTime, ct);

    /// <summary>Suelta uno sin pedir nada: el pedido también es de quien lo borra.</summary>
    internal Task StageAttachmentAsync(Guid owner, Access access, AssistantAttachmentRow row, uint version, CancellationToken ct) =>
        attachments.RemoveAsync(owner, access, row, version, clock.GetUtcNow().UtcDateTime, ct);

    /// <summary>Para quien ya los soltó en esta transacción, o encontró alguno sin borrar.</summary>
    internal Task RequestAsync(CancellationToken ct) => queue.SendAsync(new DeleteReleasedAssistantFiles(tenant.TenantId), ct);
}
