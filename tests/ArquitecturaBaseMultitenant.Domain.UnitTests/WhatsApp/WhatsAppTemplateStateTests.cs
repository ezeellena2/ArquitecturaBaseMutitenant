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

        // Esa marca solo la dejaba la versión anterior: lo que llega de Meta no la saca.
        typeof(WhatsAppTemplateState).GetProperty(nameof(WhatsAppTemplateState.PendingDeletion))!.SetValue(discovered, true);
        discovered.Apply("902", WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Marketing, null, Now.AddMinutes(4));
        Assert.True(discovered.PendingDeletion);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void What_a_disconnection_stopped_resumes_on_the_number_that_connects_the_account_again(bool issued, bool removing)
    {
        var state = Requested();
        if (issued) state.RecordIssued("1", WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Utility, null, Now);
        if (removing) state.RequestRemoval(Now);
        var interrupted = state.OperationId;
        state.RequireReview(WhatsAppTemplateState.AccountDisconnected, Now);

        var number = Guid.NewGuid();
        state.ResumeAfterReconnection(number, Now.AddDays(1));

        Assert.Null(state.ReviewReason);
        Assert.Equal((Guid?)number, state.SourceChannelId);
        // Solo la que ya estaba emitida vuelve a ser propia. El alta o el retiro que se cortó pide otra operación.
        var complete = issued && !removing;
        Assert.Equal((!complete, complete), (state.IsUnowned, state.OperationId is null));
        if (!complete) Assert.NotEqual(interrupted, state.OperationId);
    }

    /// <summary>Comparar antes con lo que hay en Meta gasta parte de la reserva: al salir el pedido vuelve a empezar, y soltarla la libera.</summary>
    [Fact]
    public void Asking_meta_for_the_template_starts_its_reservation_again()
    {
        var state = Requested();
        state.Begin(Now);

        state.ConfirmSubmission(7, Now.AddMinutes(1));

        Assert.Equal(Now.AddMinutes(1), state.StartedAtUtc);
        Assert.Equal(Now.AddMinutes(1), state.SubmittedAtUtc);
        state.Release();
        Assert.Null(state.StartedAtUtc);
    }

    [Fact]
    public void Connecting_the_account_again_never_resolves_another_review()
    {
        var state = Requested();
        state.RequireReview("ownership_unconfirmed", Now);

        Assert.Throws<InvalidOperationException>(() => state.ResumeAfterReconnection(Guid.NewGuid(), Now));
        Assert.Equal("ownership_unconfirmed", state.ReviewReason);
    }

    private static WhatsAppTemplateState Requested()
    {
        var state = WhatsAppTemplateState.Create("waba-1", "promo", "es-AR", WhatsAppTemplateCategory.Utility, Now);
        state.RequestCreation(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        return state;
    }
}
