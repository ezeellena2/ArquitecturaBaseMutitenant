using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Domain.Assistant;

/// <summary>Control técnico de entrega: no guarda destinatarios ni contenido de conversaciones.</summary>
public sealed class AssistantBudgetAlert : Entity
{
    public const int NearThreshold = 80;
    public const int ReachedThreshold = 100;
    private AssistantBudgetAlert() { }
    public AssistantBudgetScope Scope { get; private set; } = AssistantBudgetScope.Business;
    public Guid OrganizationId { get; private set; }
    public Guid MonthId { get; private set; }
    public AssistantKeyFunding Funding { get; private set; }
    public int Threshold { get; private set; }
    public Money Used { get; private set; } = null!;
    public Money Budget { get; private set; } = null!;
    public DateTime? ExpiredAtUtc { get; private set; }

    public void Close(DateTime endUtc)
    {
        if (EnqueuedAtUtc is null) ExpiredAtUtc ??= endUtc;
    }

    public DateTime? EnqueuedAtUtc { get; private set; }
    public static AssistantBudgetAlert Create(Guid organizationId, Guid monthId, AssistantKeyFunding funding,
        int threshold, Money used, Money budget)
    {
        if (organizationId == Guid.Empty) throw new ArgumentException("A reached monthly threshold is required.");
        Validate(monthId, funding, threshold, used, budget);
        return new() { Scope = AssistantBudgetScope.Business, OrganizationId = organizationId, MonthId = monthId, Funding = funding, Threshold = threshold, Used = Own(used), Budget = Own(budget) };
    }
    public static AssistantBudgetAlert CreatePersonal(Guid monthId, int threshold, Money used, Money budget)
    {
        Validate(monthId, AssistantKeyFunding.PlatformKey, threshold, used, budget);
        return new() { Scope = AssistantBudgetScope.Personal, OrganizationId = Guid.Empty, MonthId = monthId, Funding = AssistantKeyFunding.PlatformKey, Threshold = threshold, Used = Own(used), Budget = Own(budget) };
    }

    // Cada aviso guarda sus propios montos: dos umbrales cruzados por la misma consulta no comparten el objeto.
    private static Money Own(Money value) => new(value.Amount, value.Currency);
    private static void Validate(Guid monthId, AssistantKeyFunding funding, int threshold, Money used, Money budget)
    {
        if (monthId == Guid.Empty || threshold is not (NearThreshold or ReachedThreshold)
            || !Enum.IsDefined(funding) || budget.Amount <= 0 || used.Amount < 0 || !used.Currency.Equals(budget.Currency))
            throw new ArgumentException("A reached monthly threshold is required.");
    }
    public void MarkEnqueued(DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC is required.", nameof(nowUtc));
        EnqueuedAtUtc ??= nowUtc;
    }
}
