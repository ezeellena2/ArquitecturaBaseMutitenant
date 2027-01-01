using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Helpdesk;

/// <summary>La gestión no se deriva de leer la bandeja y nunca convierte un acuse perdido en un alta directa.</summary>
public sealed class HelpdeskInterventionTests
{
    [Fact]
    public void Intervention_has_its_own_permission_including_read_and_requires_recent_proof()
    {
        const string manage = "platform.helpdesk.manage";
        Assert.Contains(manage, PlatformPermissions.All);
        Assert.Contains(manage, PlatformPermissions.RequiringRecentProof);
        Assert.Contains(PlatformPermissions.Helpdesk.Read, PlatformPermissions.Includes[manage]);
        Assert.False(PlatformPermissions.Includes.ContainsKey(PlatformPermissions.Helpdesk.Read));
    }

    private static readonly DateTime Now = new(2026, 12, 31, 10, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Link_preserves_the_choice_and_schedules_just_one_refresh(bool stopped)
    {
        var row = NewRequest();
        Assert.False(row.ResolveDelivery("1", "SOP-1", Now));
        Assert.True(row.BeginDelivery(Now));
        if (stopped) row.StopDelivery();
        var revision = row.Revision;
        Assert.False(row.ResolveDelivery("1", "", Now));
        Assert.True(row.ResolveDelivery("2", "SOP-2", Now));
        Assert.False(row.ResolveDelivery("1", "SOP-1", Now));
        Assert.False(row.ResumeDelivery(Now));
        Assert.Equal("2", row.JiraId);
        Assert.Equal("SOP-2", row.JiraKey);
        Assert.Equal(HelpdeskDeliveryState.Delivered, row.DeliveryState);
        Assert.Equal(Now, row.RefreshPendingSinceUtc);
        Assert.Equal(revision + 1, row.Revision);
    }

    [Fact]
    public void Resuming_after_rejection_requires_two_fresh_checks_before_another_creation()
    {
        var row = NewRequest();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            Assert.True(row.BeginDelivery(Now));
            row.DeferDelivery(Now, true);
        }
        Assert.True(row.ResumeDelivery(Now));
        Assert.Equal(0, row.Attempts);
        Assert.False(row.ResumeDelivery(Now));
        Assert.False(row.BeginDelivery(Now));
        Assert.False(row.ConfirmMissing(Now));
        Assert.False(row.ConfirmMissing(Now.AddMinutes(4)));
        Assert.True(row.ConfirmMissing(Now.AddMinutes(5)));
        Assert.True(row.BeginDelivery(Now.AddMinutes(5)));
    }

    [Fact]
    public void An_inaccessible_link_can_only_refresh_its_own_issue_and_removed_authors_never_resume()
    {
        var row = NewRequest();
        Assert.True(row.LinkTicket("3", "SOP-3", Now));
        row.MarkInaccessible();
        Assert.False(row.ResolveDelivery("4", "SOP-4", Now));
        Assert.True(row.ResumeDelivery(Now));
        Assert.False(row.ResumeDelivery(Now));
        Assert.Equal("3", row.JiraId);
        Assert.Equal(Now, row.RefreshPendingSinceUtc);
        Assert.False(row.BeginDelivery(Now));
        row.MarkInaccessible();
        Assert.Null(row.RefreshPendingSinceUtc);
        Assert.True(row.ResumeDelivery(Now.AddMinutes(2)));

        var removed = NewRequest();
        removed.RemoveAuthor();
        Assert.False(removed.ResumeDelivery(Now));
        Assert.False(removed.ResolveDelivery("1", "SOP-1", Now));
    }

    private static HelpdeskRequest NewRequest() => HelpdeskRequest.Create(Guid.NewGuid(), Guid.NewGuid(),
        HelpdeskRequestOrigin.Web, HelpdeskRequestType.Problem, "Ayuda", "Prueba", HelpdeskVisibility.Private, Now).Value;
}
