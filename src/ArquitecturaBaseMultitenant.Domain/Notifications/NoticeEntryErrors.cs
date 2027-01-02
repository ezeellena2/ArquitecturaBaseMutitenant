using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Notifications;

/// <summary>Una novedad ajena, vencida, de otro período o de un módulo apagado se ve igual que una que no existe.</summary>
public static class NoticeEntryErrors
{
    public const string NotFoundCode = "Notifications.Entry.NotFound";

    public static readonly Error NotFound = Error.NotFound(NotFoundCode, "The notice was not found.");
}
