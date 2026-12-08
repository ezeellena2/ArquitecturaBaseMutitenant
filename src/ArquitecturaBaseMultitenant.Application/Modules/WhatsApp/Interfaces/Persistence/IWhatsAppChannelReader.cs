using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

/// <summary>Proyecciones de los números: los vigentes de la organización del claim, el de Plataforma y los datos técnicos para enviar.</summary>
public interface IWhatsAppChannelReader
{
    /// <summary>Números vigentes de la organización, con el contador del mes en la zona de cada número.</summary>
    Task<PagedResult<WhatsAppNumberResponse>> ListOrganizationAsync(WhatsAppNumberListRequest request, DateTime nowUtc, CancellationToken ct);
    Task<WhatsAppNumberResponse?> FindOrganizationAsync(Guid id, DateTime nowUtc, CancellationToken ct);
    /// <summary>Cuántos números vigentes tiene la organización; con estado, solo los de ese estado.</summary>
    Task<int> CountOrganizationAsync(WhatsAppNumberStatus? status, CancellationToken ct);
    /// <summary>Los primeros números sin medio de pago, del más viejo al más nuevo.</summary>
    Task<IReadOnlyList<WhatsAppNumberPendingRow>> ListPaymentMissingAsync(int limit, CancellationToken ct);
    /// <summary>Todos los números de la organización que requieren acción en «Para resolver» (reconexión, restricción o falta de pago).</summary>
    Task<IReadOnlyList<WhatsAppNumberPendingRow>> ListOrganizationPendingAsync(DateTime nowUtc, CancellationToken ct) =>
        ListPaymentMissingAsync(int.MaxValue, ct);
    /// <summary>Los identificadores de Meta ya activos (no desconectados) dentro del conjunto pedido.</summary>
    Task<IReadOnlyList<string>> ListActivePhoneIdsAsync(IReadOnlyCollection<string> phoneNumberIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<string>>([]);
    Task<WhatsAppPlatformNumberRow?> FindPlatformAsync(DateTime nowUtc, CancellationToken ct);
    /// <summary>El número vigente de Plataforma, sin credenciales, para el estado en memoria del canal.</summary>
    Task<WhatsAppPlatformChannelRow?> FindPlatformStateAsync(CancellationToken ct);
    Task<bool> IsActiveAsync(string phoneNumberId, CancellationToken ct);
    /// <summary>Las organizaciones con algún número vigente: las que pueden tener chats esperando.</summary>
    Task<IReadOnlyList<Guid>> ListOrganizationIdsAsync(CancellationToken ct);
    /// <summary>
    /// Las organizaciones con algún número, también desconectado: las que pueden tener Flows publicados en su WABA para deprecar (E17).
    /// </summary>
    Task<IReadOnlyList<Guid>> ListOrganizationIdsWithNumbersAsync(CancellationToken ct);
    /// <summary>Las organizaciones con un aviso «Chats esperando» vencido o por rearmar a esa hora (B14, KAN-419).</summary>
    Task<IReadOnlyList<Guid>> ListOrganizationIdsWithDueWaitingNoticesAsync(DateTime nowUtc, CancellationToken ct) =>
        ListOrganizationIdsAsync(ct);
    /// <summary>Si Plataforma tiene algún aviso «Consultas esperando» vencido o por rearmar a esa hora (B14, KAN-419).</summary>
    Task<bool> HasDuePlatformWaitingNoticesAsync(DateTime nowUtc, CancellationToken ct) =>
        Task.FromResult(true);
    /// <summary>Las organizaciones y Plataforma con avisos de espera vencidos o por rearmar, en una sola consulta (B14, KAN-419).</summary>
    async Task<WhatsAppDueWaitingNoticesRow> FindDueWaitingNoticeTargetsAsync(DateTime nowUtc, CancellationToken ct) =>
        new(await ListOrganizationIdsWithDueWaitingNoticesAsync(nowUtc, ct), await HasDuePlatformWaitingNoticesAsync(nowUtc, ct));
    /// <summary>Las organizaciones con difusiones por despachar o retirar de la cola a esa hora (B14, KAN-420).</summary>
    Task<IReadOnlyList<Guid>> ListOrganizationIdsWithDueBroadcastsAsync(DateTime nowUtc, CancellationToken ct) =>
        ListOrganizationIdsAsync(ct);
    /// <summary>Las organizaciones con Flows por marcar retirados o deprecar a esa hora (B14, KAN-421).</summary>
    Task<IReadOnlyList<Guid>> ListOrganizationIdsWithDueFlowDeprecationsAsync(DateTime nowUtc, CancellationToken ct) =>
        ListOrganizationIdsWithNumbersAsync(ct);
    /// <summary>El número que recibió una entrada (por canal o, en filas anteriores, por el identificador de Meta), en cualquier estado.</summary>
    Task<WhatsAppInboundChannel?> FindInboundAsync(Guid? channelId, string phoneNumberId, CancellationToken ct);
    /// <summary>Credenciales cifradas para enviar: por canal o, en pedidos viejos, por el identificador de Meta.</summary>
    Task<WhatsAppSendingChannelRow?> FindSendingAsync(Guid? channelId, string phoneNumberId, CancellationToken ct);
    /// <summary>Las cuentas de WhatsApp de los números vigentes de la organización del claim o de Plataforma, una vez cada una.</summary>
    Task<IReadOnlyList<WhatsAppTemplateAccountRow>> ListTemplateAccountsAsync(bool platform, CancellationToken ct);
    /// <summary>
    /// Todos los números vigentes de la organización del claim en esa cuenta de WhatsApp, los conectados primero y después los más viejos:
    /// con qué tokens se le puede pedir algo a Meta por esa cuenta, en orden (E17, deprecar un Flow).
    /// </summary>
    Task<IReadOnlyList<WhatsAppTemplateAccountRow>> ListAccountNumbersAsync(string wabaId, CancellationToken ct);
    /// <summary>Las cuentas de WhatsApp de todos los números vigentes, para sincronizar sus plantillas.</summary>
    Task<IReadOnlyList<WhatsAppTemplateAccountRow>> ListAllTemplateAccountsAsync(CancellationToken ct);
    /// <summary>Si la cuenta de WhatsApp es la de algún número vigente.</summary>
    Task<bool> HasActiveAccountAsync(string wabaId, CancellationToken ct);
    /// <summary>El dueño actual de una cuenta de WhatsApp vigente (organización o Plataforma).</summary>
    Task<WhatsAppWabaOwnerRow?> FindWabaOwnerAsync(string wabaId, CancellationToken ct);
}

/// <summary>Una cuenta de WhatsApp con el token de uno de sus números, para administrar sus plantillas.</summary>
public sealed record WhatsAppTemplateAccountRow(Guid ChannelId, string WabaId, byte[] EncryptedToken)
{
    public override string ToString() => nameof(WhatsAppTemplateAccountRow);
}

public sealed record WhatsAppNumberPendingRow(Guid Id, string DisplayNumber, DateTime SinceUtc,
    WhatsAppNumberStatus Status = WhatsAppNumberStatus.PaymentMissing, DateTime? RestrictedUntilUtc = null,
    bool IsPermanentlyRestricted = false);

public sealed record WhatsAppPlatformNumberRow(WhatsAppNumberResponse Number, bool ConsultationsEnabled, int SystemMessagesThisMonth);

public sealed record WhatsAppPlatformChannelRow(Guid Id, string PhoneNumberId, string? DisplayNumber, WhatsAppNumberStatus Status,
    bool ConsultationsEnabled, DateTime? RestrictedUntilUtc = null, bool IsPermanentlyRestricted = false);

public sealed record WhatsAppSendingChannelRow(Guid Id, string PhoneNumberId, string WabaId, Guid? OrganizationId, WhatsAppNumberStatus Status, byte[] EncryptedToken,
    DateTime? RestrictedUntilUtc = null, bool IsPermanentlyRestricted = false)
{
    public override string ToString() => nameof(WhatsAppSendingChannelRow);
}

/// <summary>Organización dueña de una cuenta de Meta vigente, o null si pertenece a Plataforma.</summary>
public sealed record WhatsAppWabaOwnerRow(Guid? OrganizationId)
{
    public bool IsOwnedBy(Guid? organizationId) => OrganizationId == organizationId;
}

/// <summary>Destinos con avisos «Chats esperando» / «Consultas esperando» vencidos o por rearmar (B14, KAN-419).</summary>
public sealed record WhatsAppDueWaitingNoticesRow(IReadOnlyList<Guid> OrganizationIds, bool PlatformDue);
