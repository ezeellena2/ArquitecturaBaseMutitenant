namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>
/// Contador global por organización y minuto en <c>platform.FormMetaCallCounters</c> para limitar las consultas interactivas a Meta
/// entre todas las copias de la Api, sin datos personales ni de negocio (E14, §3 y §12).
/// </summary>
public sealed class FormMetaCallCounter
{
    private FormMetaCallCounter() { }

    public Guid TenantId { get; private set; }
    public DateTime MinuteUtc { get; private set; }
    public int Count { get; private set; }

    public static FormMetaCallCounter Create(Guid tenantId, DateTime minuteUtc, int count = 1)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("A tenant id is required.", nameof(tenantId));
        if (minuteUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC timestamp required.", nameof(minuteUtc));
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        return new FormMetaCallCounter { TenantId = tenantId, MinuteUtc = minuteUtc, Count = count };
    }
}
