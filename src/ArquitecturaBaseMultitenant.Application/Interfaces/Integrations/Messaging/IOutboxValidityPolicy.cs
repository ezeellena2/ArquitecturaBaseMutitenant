using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Models.Platform;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

/// <summary>
/// Categorías de vigencia máxima en la cola de salida gobernadas por Configuración de Plataforma (ADR 0066, enmienda 2026-12-08,
/// KAN-471 y KAN-475; regla 270). Los códigos de ingreso, las invitaciones y las sesiones de Flows usan su propio vencimiento.
/// </summary>
public enum OutboxValidityCategory
{
    BotAutoReply,
    ChatAndTemplates,
    Broadcasts,
    AccountNoticesAndAlerts,
    MandatoryLegalNotices,
}

/// <summary>
/// Plazos efectivos de vigencia en la cola de salida. Siempre se cuentan desde <c>NotBeforeUtc ?? CreatedAtUtc</c> (sin acortar
/// si <c>NotBeforeUtc</c> quedó en el pasado) y se recortan a <c>capAtUtc</c> cuando una ventana externa cierra antes (por ejemplo,
/// la ventana de 24 h de atención de Meta).
/// </summary>
public sealed record OutboxValidityPeriods(
    TimeSpan BotAutoReply,
    TimeSpan ChatAndTemplates,
    TimeSpan Broadcasts,
    TimeSpan AccountNoticesAndAlerts,
    TimeSpan MandatoryLegalNotices)
{
    public static OutboxValidityPeriods Default { get; } = From(OutboxValidityResponse.Default);

    public static OutboxValidityPeriods From(OutboxValidityResponse settings) =>
        new(TimeSpan.FromMinutes(settings.BotAutoReplyMinutes), TimeSpan.FromHours(settings.ChatAndTemplatesHours),
            TimeSpan.FromHours(settings.BroadcastsHours), TimeSpan.FromHours(settings.AccountNoticesAndAlertsHours),
            TimeSpan.FromHours(settings.MandatoryLegalNoticesHours));

    public TimeSpan For(OutboxValidityCategory category) => category switch
    {
        OutboxValidityCategory.BotAutoReply => BotAutoReply,
        OutboxValidityCategory.ChatAndTemplates => ChatAndTemplates,
        OutboxValidityCategory.Broadcasts => Broadcasts,
        OutboxValidityCategory.AccountNoticesAndAlerts => AccountNoticesAndAlerts,
        OutboxValidityCategory.MandatoryLegalNotices => MandatoryLegalNotices,
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, "Unknown outbox validity category."),
    };

    public DateTime ResolveDeadlineUtc(
        OutboxValidityCategory category,
        DateTime createdAtUtc,
        DateTime? notBeforeUtc = null,
        DateTime? capAtUtc = null) =>
        ComputeDeadlineUtc(createdAtUtc, For(category), notBeforeUtc, capAtUtc);

    public static DateTime ComputeDeadlineUtc(
        DateTime createdAtUtc,
        TimeSpan validity,
        DateTime? notBeforeUtc = null,
        DateTime? capAtUtc = null)
    {
        if (createdAtUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("CreatedAtUtc must be in UTC.", nameof(createdAtUtc));
        }

        if (validity <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(validity), "Validity must be positive.");
        }

        if (notBeforeUtc is { Kind: not DateTimeKind.Utc })
        {
            throw new ArgumentException("NotBeforeUtc must be in UTC.", nameof(notBeforeUtc));
        }

        if (capAtUtc is { Kind: not DateTimeKind.Utc })
        {
            throw new ArgumentException("CapAtUtc must be in UTC.", nameof(capAtUtc));
        }

        var anchorUtc = notBeforeUtc ?? createdAtUtc;
        if (anchorUtc < createdAtUtc)
        {
            anchorUtc = createdAtUtc;
        }

        var deadlineUtc = anchorUtc.Add(validity);
        return capAtUtc is { } cap && cap < deadlineUtc ? cap : deadlineUtc;
    }
}

/// <summary>
/// Resuelve los plazos vigentes de la cola de salida para los canales que no traen vencimiento propio en su entidad.
/// </summary>
public interface IOutboxValidityPolicy
{
    ValueTask<OutboxValidityPeriods> GetPeriodsAsync(CancellationToken cancellationToken);

    async ValueTask<TimeSpan> ForAsync(OutboxValidityCategory category, CancellationToken cancellationToken) =>
        (await GetPeriodsAsync(cancellationToken)).For(category);

    async ValueTask<DateTime> ResolveDeadlineUtcAsync(
        OutboxValidityCategory category,
        DateTime createdAtUtc,
        CancellationToken cancellationToken,
        DateTime? notBeforeUtc = null,
        DateTime? capAtUtc = null) =>
        (await GetPeriodsAsync(cancellationToken)).ResolveDeadlineUtc(category, createdAtUtc, notBeforeUtc, capAtUtc);

    async ValueTask<DateTime> ResolveNoticeDeadlineUtcAsync(
        AccountNotice notice,
        DateTime createdAtUtc,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notice);
        if (createdAtUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("CreatedAtUtc must be in UTC.", nameof(createdAtUtc));
        }

        var ownDeadline = notice switch
        {
            AccountNotice.OperatorInvited invited => invited.ExpiresAtUtc,
            AccountNotice.DataExportReady ready => ready.ExpiresAtUtc,
            _ => (DateTime?)null,
        };
        if (ownDeadline is { } expiresAtUtc)
        {
            if (expiresAtUtc.Kind != DateTimeKind.Utc)
            {
                throw new ArgumentException("ExpiresAtUtc must be in UTC.", nameof(notice));
            }

            return expiresAtUtc;
        }

        var category = notice is AccountNotice.DeletionRequested or AccountNotice.AccountDeleted
            ? OutboxValidityCategory.MandatoryLegalNotices
            : OutboxValidityCategory.AccountNoticesAndAlerts;

        return await ResolveDeadlineUtcAsync(category, createdAtUtc, cancellationToken);
    }
}
