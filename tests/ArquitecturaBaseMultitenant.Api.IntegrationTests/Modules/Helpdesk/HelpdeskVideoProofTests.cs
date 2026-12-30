using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Security;
using Microsoft.AspNetCore.DataProtection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Dos adaptadores con el mismo anillo efímero comparten permisos solo para la sesión y el propósito originales.</summary>
public sealed class HelpdeskVideoProofTests
{
    [Fact]
    public void Another_instance_reopens_the_same_grant_only_in_the_bound_context()
    {
        var ring = new EphemeralDataProtectionProvider();
        var sender = new HelpdeskVideoProofGuard(new PayloadProtector(ring));
        var receiver = new HelpdeskVideoProofGuard(new PayloadProtector(ring));
        var expires = new DateTime(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var session = new HelpdeskVideoSession(Guid.CreateVersion7(), Guid.CreateVersion7(), Access.Business,
            Guid.CreateVersion7(), expires);
        var grant = new HelpdeskPlaybackGrant(new StoredFileReadTarget(Guid.CreateVersion7(), Guid.CreateVersion7()),
            new(session.TenantId!.Value, session.UserId, Guid.CreateVersion7()), session.SessionId, expires);
        var receipt = sender.Issue(grant);
        Assert.Equal(grant, receiver.Read(receipt.Proof, session));
        Assert.Null(receiver.Read(receipt.Proof, session with { UserId = Guid.CreateVersion7() }));
        Assert.Null(receiver.Read(receipt.Proof, session with { SessionId = Guid.CreateVersion7() }));
        Assert.Null(receiver.Read(receipt.Proof, session with { TenantId = Guid.CreateVersion7() }));
        Assert.Null(receiver.Read(receipt.Proof, session with { ExpiresAtUtc = expires.AddSeconds(-1) }));
        Assert.Null(receiver.Read(new PayloadProtector(ring).Protect("unrelated", session.SessionId), session));
        Assert.Null(receiver.Read("invalid", session));
        var isolated = new HelpdeskVideoProofGuard(new PayloadProtector(new EphemeralDataProtectionProvider()));
        Assert.Null(isolated.Read(receipt.Proof, session));
    }
}
