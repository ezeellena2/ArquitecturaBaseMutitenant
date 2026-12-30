using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Helpdesk;

/// <summary>Una respuesta conserva su identidad y una resolución solo admite la primera confirmación del autor.</summary>
public sealed class HelpdeskMessageTests
{
    private static readonly DateTime Start = new(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc);
    private readonly HelpdeskRequest request = HelpdeskRequest.Create(Guid.CreateVersion7(), Guid.CreateVersion7(),
        HelpdeskRequestOrigin.Web, HelpdeskRequestType.Problem, "Pago", "Falló", HelpdeskVisibility.Private, Start).Value;

    [Fact]
    public void Only_the_rejected_attempt_can_enable_delivery_again()
    {
        var message = HelpdeskMessage.Reply(request, request.AuthorId!.Value, request.AuthorPeriodId!.Value,
            "Pendiente", Start.AddMinutes(1)).Value;
        Assert.True(message.BeginPost());
        message.DeferUnsent(Guid.NewGuid());
        Assert.False(message.BeginPost());
        message.DeferUnsent(message.Id);
        Assert.True(message.BeginPost());
        Assert.True(message.Acknowledge(message.Id, "41"));
        message.DeferUnsent(message.Id);
        Assert.False(message.BeginPost());
    }

    [Fact]
    public void An_uncertain_post_needs_its_own_receipt_before_the_next_delivery()
    {
        var message = HelpdeskMessage.Reply(request, request.AuthorId!.Value, request.AuthorPeriodId!.Value,
            "#cliente Respuesta", Start.AddHours(1)).Value;
        Assert.False(message.FromSupport);
        Assert.Equal(Start.AddHours(1), request.LastChangedAtUtc);
        Assert.True(message.BeginPost());
        Assert.False(message.BeginPost());
        Assert.False(message.Acknowledge(Guid.NewGuid(), "12"));
        Assert.Equal(HelpdeskDeliveryState.Uncertain, message.DeliveryState);
        Assert.True(message.Acknowledge(message.Id, "12"));
        Assert.False(message.Acknowledge(message.Id, "13"));
        Assert.Equal("12", message.CommentId);
        Assert.False(message.BeginPost());
    }

    [Fact]
    public void A_remote_edit_does_not_create_a_notice_and_a_stale_copy_cannot_restore_withdrawn_text()
    {
        var fact = request.RecordFact(HelpdeskFactKind.Reply, "comment:16", Start);
        var row = HelpdeskMessage.Publish(fact, "16", "Primera", Start);
        Assert.True(row.SyncText("Corregida", Start.AddMinutes(2)));
        Assert.Equal("Corregida", row.Text);
        Assert.True(row.SyncText(null, Start.AddMinutes(3)));
        Assert.False(row.SyncText("Corregida", Start.AddMinutes(2)));
        Assert.Null(row.Text);
        Assert.Equal(1, request.ConversationRevision);
    }

    [Fact]
    public void Only_the_current_author_can_confirm_once_before_the_deadline()
    {
        Assert.True(request.LinkTicket("11", "SOP-1", Start));
        var now = Start.AddMinutes(1);
        Assert.True(request.ApplyStatus(HelpdeskRequestStatus.Resolved, now));
        var id = request.RecordFact(HelpdeskFactKind.Resolution, "status:1", now).Id;
        var user = request.AuthorId!.Value;
        var period = request.AuthorPeriodId!.Value;
        Assert.False(request.CanConfirm(user, Guid.NewGuid(), id, now, 7));
        Assert.False(request.CanConfirm(user, period, Guid.NewGuid(), now, 7));
        Assert.False(request.CanConfirm(user, period, id, now.AddDays(7), 7));
        Assert.True(request.CanConfirm(user, period, id, now, 7));
        Assert.True(HelpdeskMessage.Confirmation(request, user, period, id, false, "Sigue pasando: pago", now, 7).IsSuccess);
        Assert.False(request.CanConfirm(user, period, id, now, 7));
        Assert.True(HelpdeskMessage.Confirmation(request, user, period, id, true, "Sí", now, 7).IsFailure);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(91)]
    public void Invalid_confirmation_days_preserve_the_previous_settings(int days)
    {
        var settings = HelpdeskSettings.Create();
        Assert.Equal(7, settings.ConfirmationDays);
        Assert.True(settings.Update(10, 5, 5, 90, 365, 30).IsSuccess);
        Assert.True(settings.Update(10, 5, 5, 90, 365, days).IsFailure);
        Assert.True(settings.Update(10, 5, 5, 90, 365).IsSuccess);
        Assert.Equal(30, settings.ConfirmationDays);
    }
}
