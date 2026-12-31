using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Helpdesk;

/// <summary>Consentimiento para cada motivo de aviso durante un único período de pertenencia a la organización.</summary>
public sealed class HelpdeskNoticePreference : ITenantOwned, IVersioned
{
    private HelpdeskNoticePreference() { }

    public Guid TenantId { get; private set; }
    public Guid UserId { get; private set; }
    public Guid PeriodId { get; private set; }
    public bool Reply { get; private set; }
    public bool Resolution { get; private set; }
    public bool Reopening { get; private set; }
    public uint Version { get; private set; }

    public static HelpdeskNoticePreference Create(Guid userId, Guid periodId, bool reply, bool resolution, bool reopening)
    {
        if (userId == Guid.Empty || periodId == Guid.Empty)
            throw new InvalidOperationException("A notice preference requires a membership period.");
        var preference = new HelpdeskNoticePreference { UserId = userId, PeriodId = periodId };
        preference.Change(reply, resolution, reopening);
        return preference;
    }

    public void Change(bool reply, bool resolution, bool reopening)
    {
        Reply = reply;
        Resolution = resolution;
        Reopening = reopening;
    }
}
