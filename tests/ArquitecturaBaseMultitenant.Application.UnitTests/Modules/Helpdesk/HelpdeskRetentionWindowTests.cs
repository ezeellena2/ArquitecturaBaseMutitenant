using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>El plazo sin cambios alcanza incluso a una relectura pendiente. Antes de ese plazo se protege una reapertura.</summary>
public sealed class HelpdeskRetentionWindowTests
{
    [Fact]
    public void Pending_or_failed_refresh_can_only_postpone_the_shorter_deadline()
    {
        var closed = DateTime.UnixEpoch.AddDays(1);
        var row = HelpdeskRequest.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), HelpdeskRequestOrigin.Web,
            HelpdeskRequestType.Problem, "Prueba", "Falla", HelpdeskVisibility.Private, DateTime.UnixEpoch).Value;
        Assert.True(row.LinkTicket("1234", "SOP-7", DateTime.UnixEpoch));
        Assert.True(row.ApplyStatus(HelpdeskRequestStatus.Resolved, closed));

        var limits = new HelpdeskSettingsResponse(10, 5, 5, 30, 180, 1);
        HelpdeskRetentionWindow After(int days, bool reconciled) =>
            HelpdeskRetentionWindow.From(limits, closed.AddDays(days), reconciled);

        Assert.False(After(29, true).Expired(row));
        Assert.True(After(30, true).Expired(row));
        Assert.False(After(30, false).Expired(row));
        Assert.True(row.RequestRefresh(closed.AddDays(31)));
        Assert.False(After(179, true).Expired(row));
        Assert.True(After(180, false).Expired(row));
        Assert.True(row.ApplyStatus(HelpdeskRequestStatus.InProgress, closed.AddDays(179)));
        Assert.False(After(180, true).Expired(row));
        Assert.True(After(359, false).Expired(row));
    }
}
