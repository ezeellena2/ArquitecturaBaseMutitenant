using ArquitecturaBaseMultitenant.Application.Models.Notifications;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;

/// <summary>Registra dentro de la unidad de trabajo una invalidación que se publica al confirmar la transacción.</summary>
public interface ILiveNoticeOutbox
{
    void Add(LiveNoticeAddress address, LiveNotice notice);
}
