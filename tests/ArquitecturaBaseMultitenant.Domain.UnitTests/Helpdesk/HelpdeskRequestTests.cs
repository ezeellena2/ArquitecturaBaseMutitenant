using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Helpdesk;

/// <summary>S1. El pedido conserva su origen y su período. El envío y las relecturas no renuevan la conservación.</summary>
public sealed class HelpdeskRequestTests
{
    private static readonly DateTime Start = new(2026, 12, 28, 15, 32, 0, DateTimeKind.Utc);
    private readonly Guid author = Guid.CreateVersion7();
    private readonly Guid period = Guid.CreateVersion7();

    [Fact]
    public void Uncertain_creation_needs_two_empty_searches_at_least_five_minutes_apart()
    {
        var request = NewRequest();
        Assert.True(request.BeginDelivery(Start));
        Assert.False(request.BeginDelivery(Start));
        Assert.False(request.ConfirmMissing(Start.AddMinutes(1)));
        Assert.False(request.ConfirmMissing(Start.AddMinutes(5)));
        Assert.True(request.ConfirmMissing(Start.AddMinutes(6)));
        Assert.True(request.BeginDelivery(Start.AddMinutes(6)));
        request.RemoveAuthor();
        Assert.False(request.BeginDelivery(Start.AddMinutes(7)));
        Assert.False(request.ConfirmMissing(Start.AddMinutes(12)));
    }

    [Fact]
    public void Outage_does_not_spend_an_attempt_and_only_five_explicit_rejections_stop_delivery()
    {
        var request = NewRequest();
        Assert.True(request.BeginDelivery(Start));
        request.DeferDelivery(Start.AddMinutes(1), false);
        Assert.Equal(0, request.Attempts);
        for (var i = 1; i <= 5; i++)
        {
            Assert.True(request.BeginDelivery(Start.AddMinutes(i)));
            request.DeferDelivery(Start.AddMinutes(i + 1), true);
            Assert.Equal(i, request.Attempts);
        }
        Assert.Equal(HelpdeskDeliveryState.Stopped, request.DeliveryState);
        Assert.False(request.BeginDelivery(Start.AddMinutes(10)));
    }

    [Fact]
    public void Received_request_binds_the_author_to_the_period_and_keeps_the_file_reference_only()
    {
        var request = NewRequest();
        Assert.Equal(HelpdeskRequestStatus.Received, request.Status);
        Assert.Equal(Start, request.CreatedAtUtc);
        Assert.Equal(Start, request.StatusChangedAtUtc);
        Assert.Equal(Start, request.LastChangedAtUtc);
        Assert.Null(request.ClosedAtUtc);
        Assert.Equal(HelpdeskDeliveryState.Pending, request.DeliveryState);
        Assert.Equal(1, request.Revision);
        Assert.Equal(HelpdeskRequestOrigin.Web, request.Origin);
        Assert.Equal(HelpdeskRequestType.Problem, request.Type);
        Assert.Null(request.CredentialId);
        Assert.Equal(new HelpdeskRequestScope(request.TenantId, author, period,
            HelpdeskVisibility.Private, HelpdeskRequestStatus.Received), request.GetScope());
        var participant = HelpdeskParticipant.ForAuthor(request);
        Assert.Equal(request.Id, participant.RequestId);
        Assert.Equal(author, participant.UserId);
        Assert.Equal(period, participant.PeriodId);
        var fileId = Guid.CreateVersion7();
        var link = HelpdeskRequestFile.Create(request.Id, fileId, 0);
        Assert.Equal(request.Id, link.RequestId);
        Assert.Equal(fileId, link.FileId);
        Assert.Equal(0, link.Position);
        Assert.Equal("No guarda", request.Title);
        Assert.Equal("Detalle privado", request.Description);
        Assert.Equal("Pedidos", request.Screen);
        Assert.Equal("/org/soporte", request.ScreenPath);
        Assert.Equal("d474f9a1e59b457989d749017aff15cc", request.LastTraceId);
        Assert.Equal("v1", request.ApiVersion);
        foreach (var item in new object[] { request, participant, link })
        {
            Assert.False(item is IAuditable);
            Assert.Equal(Guid.Empty, Assert.IsAssignableFrom<ITenantOwned>(item).TenantId);
            Assert.DoesNotContain(request.Title, item.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain(request.Description, item.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain(request.LastTraceId!, item.ToString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_credential_can_only_create_a_shared_request_without_a_member_or_participant()
    {
        var credential = Guid.CreateVersion7();
        var request = HelpdeskRequest.CreateForIntegration(credential, HelpdeskRequestType.Improvement,
            "Una mejora", "Detalle", Start).Value;
        Assert.Equal(credential, request.CredentialId);
        Assert.Equal(HelpdeskRequestOrigin.Mcp, request.Origin);
        Assert.Equal(HelpdeskVisibility.Shared, request.Visibility);
        Assert.Null(request.AuthorId);
        Assert.Null(request.AuthorPeriodId);
        Assert.Throws<InvalidOperationException>(() => HelpdeskParticipant.ForAuthor(request));
        Assert.True(HelpdeskRequest.CreateForIntegration(Guid.Empty, HelpdeskRequestType.Improvement,
            "Una mejora", "Detalle", Start).IsFailure);
    }

    [Fact]
    public void Creation_rejects_missing_membership_unknown_classification_and_invalid_text()
    {
        bool Valid(Guid userId, Guid periodId, HelpdeskRequestOrigin origin = HelpdeskRequestOrigin.Web,
            HelpdeskRequestType type = HelpdeskRequestType.Problem, HelpdeskVisibility visibility = HelpdeskVisibility.Shared,
            string title = "Título", string description = "Detalle") =>
            HelpdeskRequest.Create(userId, periodId, origin, type, title, description, visibility, Start).IsSuccess;

        Assert.False(Valid(Guid.Empty, period));
        Assert.False(Valid(author, Guid.Empty));
        Assert.False(Valid(author, period, HelpdeskRequestOrigin.Mcp));
        Assert.False(Valid(author, period, (HelpdeskRequestOrigin)99));
        Assert.False(Valid(author, period, type: (HelpdeskRequestType)99));
        Assert.False(Valid(author, period, visibility: (HelpdeskVisibility)99));
        Assert.False(Valid(author, period, title: " "));
        Assert.False(Valid(author, period, description: " "));
        Assert.False(Valid(author, period, title: new string('a', 121)));
        Assert.False(Valid(author, period, description: new string('b', 4001)));
        Assert.True(Valid(author, period, title: new string('a', 120), description: new string('b', 4000)));
        foreach (var origin in new[] { HelpdeskRequestOrigin.Assistant, HelpdeskRequestOrigin.WhatsApp })
        {
            Assert.True(Valid(author, period, origin));
            Assert.False(Valid(author, period, origin, visibility: HelpdeskVisibility.Private));
        }
        Assert.True(Valid(author, period, visibility: HelpdeskVisibility.Private));
        Assert.False(Valid(author, period, HelpdeskRequestOrigin.Mcp, visibility: HelpdeskVisibility.Private));

        var guided = HelpdeskRequest.CreateFromPlatformChat(author, period, Guid.NewGuid(), HelpdeskRequestType.Problem,
            "Título", "Detalle", HelpdeskVisibility.Private, Start, null);
        Assert.True(guided.IsSuccess);
        Assert.Equal(HelpdeskRequestOrigin.WhatsApp, guided.Value.Origin);
        Assert.Equal(HelpdeskVisibility.Private, guided.Value.Visibility);
        Assert.True(HelpdeskRequest.CreateFromPlatformChat(author, period, Guid.Empty, HelpdeskRequestType.Problem,
            "Título", "Detalle", HelpdeskVisibility.Private, Start, null).IsFailure);
    }

    [Fact]
    public void Removing_the_author_stops_pending_work_without_erasing_the_request_or_changing_its_age()
    {
        var request = NewRequest();
        request.RemoveAuthor();
        Assert.Null(request.AuthorId);
        Assert.Null(request.AuthorPeriodId);
        Assert.Equal(HelpdeskDeliveryState.Stopped, request.DeliveryState);
        Assert.False(request.LinkTicket("123", "SOP-284", Start.AddDays(1)));
        Assert.Equal(Start, request.LastChangedAtUtc);
        Assert.Equal(HelpdeskRequestStatus.Received, request.Status);
        Assert.Equal(HelpdeskVisibility.Private, request.GetScope().Visibility);
        var revision = request.Revision;
        request.RemoveAuthor();
        Assert.Equal(revision, request.Revision);
    }

    [Fact]
    public void Duplicate_signals_and_out_of_order_status_cannot_roll_back_the_request()
    {
        var request = LinkedRequest();
        var resolved = Start.AddDays(3);
        Assert.True(request.ApplyStatus(HelpdeskRequestStatus.Resolved, resolved));
        Assert.Equal(HelpdeskRequestStatus.Resolved, request.GetScope().Status);
        Assert.Equal(resolved, request.ClosedAtUtc);
        Assert.Equal(resolved, request.StatusChangedAtUtc);
        Assert.Equal(resolved, request.LastChangedAtUtc);
        Assert.Null(request.RefreshPendingSinceUtc);
        var revision = request.Revision;
        Assert.False(request.ApplyStatus(HelpdeskRequestStatus.Received, resolved));
        Assert.False(request.ApplyStatus(HelpdeskRequestStatus.InProgress, Start.AddDays(1)));
        Assert.Equal(revision, request.Revision);
        Assert.True(request.RequestRefresh(Start.AddDays(4)));
        Assert.False(request.RequestRefresh(Start.AddDays(5)));
        Assert.Equal(Start.AddDays(4), request.RefreshPendingSinceUtc);
        Assert.False(request.ApplyStatus(HelpdeskRequestStatus.Resolved, Start.AddDays(5)));
        Assert.Null(request.RefreshPendingSinceUtc);
        Assert.Equal(resolved, request.LastChangedAtUtc);
        Assert.Equal(resolved, request.ClosedAtUtc);
        Assert.Equal(Start.AddDays(5), request.JiraUpdatedAtUtc);
        Assert.False(request.ApplyStatus(HelpdeskRequestStatus.Received, Start.AddDays(4)));
        Assert.True(request.ApplyStatus(HelpdeskRequestStatus.InProgress, Start.AddDays(6)));
        Assert.Null(request.ClosedAtUtc);
        Assert.Equal(Start.AddDays(6), request.LastChangedAtUtc);
    }

    [Fact]
    public void Loss_of_access_is_not_proof_of_deletion_and_a_confirmed_deletion_is_terminal()
    {
        var request = LinkedRequest();
        request.MarkInaccessible();
        Assert.Equal(HelpdeskDeliveryState.Stopped, request.DeliveryState);
        Assert.Equal(HelpdeskRequestStatus.Received, request.Status);
        Assert.Null(request.ClosedAtUtc);
        Assert.True(request.ApplyStatus(HelpdeskRequestStatus.InProgress, Start.AddDays(1)));
        Assert.Equal(HelpdeskDeliveryState.Delivered, request.DeliveryState);
        Assert.False(request.ApplyStatus(HelpdeskRequestStatus.Deleted, Start.AddDays(2)));
        Assert.True(request.ConfirmDeletion(Start.AddDays(2)));
        Assert.Equal(HelpdeskRequestStatus.Deleted, request.Status);
        Assert.Equal(Start.AddDays(2), request.ClosedAtUtc);
        Assert.False(request.RequestRefresh(Start.AddDays(3)));
        Assert.False(request.ApplyStatus(HelpdeskRequestStatus.InProgress, Start.AddDays(3)));
        request.RemoveAuthor();
        Assert.Equal("SOP-284", request.JiraKey);
        Assert.Equal(HelpdeskRequestStatus.Deleted, request.Status);
    }

    [Fact]
    public void A_capture_cannot_reference_an_empty_request_or_file_or_have_a_negative_position()
    {
        Assert.Throws<ArgumentException>(() => HelpdeskRequestFile.Create(Guid.Empty, Guid.CreateVersion7(), 0));
        Assert.Throws<ArgumentException>(() => HelpdeskRequestFile.Create(Guid.CreateVersion7(), Guid.Empty, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            HelpdeskRequestFile.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), -1));
    }

    [Fact]
    public void A_duplicate_refresh_is_consumed_without_moving_the_retention_date()
    {
        var request = LinkedRequest();
        var closed = Start.AddHours(2);
        Assert.True(request.ApplyStatus(HelpdeskRequestStatus.Resolved, closed));
        Assert.True(request.RequestRefresh(Start.AddDays(1)));
        Assert.False(request.ApplyStatus(HelpdeskRequestStatus.Resolved, closed));
        Assert.Null(request.RefreshPendingSinceUtc);
        Assert.Equal(closed, request.ClosedAtUtc);
        Assert.Equal(closed, request.LastChangedAtUtc);
        request.MarkInaccessible();
        Assert.Equal(HelpdeskDeliveryState.Stopped, request.DeliveryState);
        Assert.False(request.ApplyStatus(HelpdeskRequestStatus.Resolved, closed));
        Assert.Equal(HelpdeskDeliveryState.Delivered, request.DeliveryState);
        Assert.Equal(closed, request.LastChangedAtUtc);
    }

    private HelpdeskRequest LinkedRequest()
    {
        var request = NewRequest();
        Assert.False(request.RequestRefresh(Start));
        Assert.False(request.ApplyStatus(HelpdeskRequestStatus.Resolved, Start));
        Assert.True(request.LinkTicket("123", "SOP-284", Start.AddMinutes(1)));
        Assert.False(request.LinkTicket("456", "SOP-285", Start.AddMinutes(2)));
        Assert.Equal("123", request.JiraId);
        Assert.Equal(Start.AddMinutes(1), request.RefreshPendingSinceUtc);
        Assert.Equal(Start, request.LastChangedAtUtc);
        return request;
    }

    private HelpdeskRequest NewRequest() => HelpdeskRequest.Create(author, period, HelpdeskRequestOrigin.Web,
        HelpdeskRequestType.Problem, "No guarda", "Detalle privado", HelpdeskVisibility.Private, Start,
        "Pedidos", "/org/soporte", "d474f9a1e59b457989d749017aff15cc", "v1").Value;
}
