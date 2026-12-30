using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Infrastructure.Security;
using Microsoft.AspNetCore.DataProtection;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>El comprobante solo vale para la página efectivamente entregada y con la membresía que la recibió.</summary>
public sealed class HelpdeskSeenReceiptTests
{
    [Fact]
    public void Only_the_bound_request_and_active_period_can_open_a_receipt_on_another_instance()
    {
        var keys = new EphemeralDataProtectionProvider();
        var issuer = new HelpdeskSeenReceiptPolicy(new PayloadProtector(keys));
        var reader = new HelpdeskSeenReceiptPolicy(new PayloadProtector(keys));
        var member = new HelpdeskMemberAccess(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), true, false);
        var request = Guid.CreateVersion7();
        var receipt = issuer.Issue(member.TenantId, request, member.UserId, member.PeriodId, 42);

        Assert.Equal(42L, reader.Read(member, request, receipt));
        Assert.Null(reader.Read(member, Guid.CreateVersion7(), receipt));
        Assert.Null(reader.Read(member with { TenantId = Guid.CreateVersion7() }, request, receipt));
        Assert.Null(reader.Read(member with { UserId = Guid.CreateVersion7() }, request, receipt));
        Assert.Null(reader.Read(member with { PeriodId = Guid.CreateVersion7() }, request, receipt));
        Assert.Null(reader.Read(member, request, receipt[1..]));
        Assert.Null(reader.Read(member, request, "sin comprobante"));
        Assert.Null(reader.Read(member, request, ""));
        Assert.Null(reader.Read(member, request, new PayloadProtector(keys).Protect("42", member.TenantId)));
    }
}
