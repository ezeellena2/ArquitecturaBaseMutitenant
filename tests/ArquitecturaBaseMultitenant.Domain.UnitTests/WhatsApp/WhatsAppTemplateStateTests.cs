using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.WhatsApp;

public sealed class WhatsAppTemplateStateTests
{
    private static readonly DateTime Now = new(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Discovered_states_stay_unowned_until_issued_and_pending_deletions_preserve_their_flag()
    {
        var discovered = WhatsAppTemplateState.Create("waba-1", "promo", "es-AR", WhatsAppTemplateCategory.Utility, Now);
        discovered.Apply("901", WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Utility, null, Now.AddMinutes(1));
        Assert.True(discovered.IsUnowned);
        Assert.False(discovered.PendingDeletion);

        discovered.RecordIssued("902", WhatsAppTemplateStatus.Pending, WhatsAppTemplateCategory.Marketing, null, Now.AddMinutes(2));
        Assert.False(discovered.IsUnowned);
        Assert.False(discovered.PendingDeletion);
        Assert.Equal(("902", WhatsAppTemplateStatus.Pending, WhatsAppTemplateCategory.Marketing),
            (discovered.MetaTemplateId, discovered.Status, discovered.Category));

        discovered.MarkPendingDeletion(Now.AddMinutes(3));
        discovered.Apply("902", WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Marketing, null, Now.AddMinutes(4));
        Assert.True(discovered.IsUnowned);
        Assert.True(discovered.PendingDeletion);
    }
}
