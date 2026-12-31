using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Auditing;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Interceptors;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

/// <summary>El actor del cambio tiene que seguir siendo el de la acción. El texto de origen nunca lo acredita.</summary>
public sealed class ActionAuditTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Only_the_authenticated_action_links_a_channel_to_the_actor(bool automatic, bool credential)
    {
        var owner = Guid.NewGuid();
        var tenant = Guid.NewGuid();
        var current = credential ? new Actor(null, owner) : new Actor(owner, null);
        var kind = credential ? AuditActorKind.Integration : AuditActorKind.User;
        var channel = credential ? CapabilityChannel.Mcp : CapabilityChannel.WhatsApp;
        var binding = new IdempotentRequestContext();
        using (binding.EnterAction(new Caller(channel), tenant, owner))
        using (binding.Enter(Operation() with { Origin = credential ? "whatsapp" : "mcp" }))
        {
            var audit = Record(automatic, current, tenant, binding);
            var actor = AuditActorResolver.ForWrite(current, tenant, binding);
            Assert.Equal(channel, actor.Channel);
            Assert.Equal(kind, audit.ActorKind);
            Assert.Equal(owner, audit.ActorId);
            Assert.Equal((AuditActorKind.System, (Guid?)null, (CapabilityChannel?)null),
                AuditActorResolver.ForWrite(current, tenant, binding, bySystem: true));
        }

        using var ordinary = binding.Enter(Operation());
        Assert.Null(AuditActorResolver.ForWrite(current, tenant, binding).Channel);
        Assert.Equal(kind, Record(automatic, current, tenant, binding).ActorKind);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Untrusted_or_expired_action_context_cannot_attribute_a_change(bool automatic)
    {
        var actor = new Actor(Guid.NewGuid(), null);
        var tenant = Guid.NewGuid();
        foreach (var mismatch in new[] { "actor", "tenant", "channel", "replay", "access", "credential" })
        {
            var binding = new IdempotentRequestContext();
            var caller = new Caller(mismatch == "channel" ? CapabilityChannel.Mcp : CapabilityChannel.WhatsApp);
            using var action = binding.EnterAction(caller, mismatch == "tenant" ? Guid.NewGuid() : tenant,
                mismatch == "actor" ? Guid.NewGuid() : actor.UserId!.Value);
            using var write = mismatch == "replay" ? null : binding.Enter(Operation());
            var current = mismatch switch
            {
                "access" => actor with { Access = Access.Platform },
                "credential" => new Actor(null, actor.UserId),
                _ => actor,
            };
            Assert.Throws<InvalidOperationException>(() => Record(automatic, current, tenant, binding));
        }
    }

    private static IdempotentRequest Operation() => new(Guid.NewGuid(), "body", "test:action", "whatsapp");

    private static AuditEntry Record(bool automatic, Actor current, Guid tenantId, IdempotentRequestContext binding)
    {
        var tenant = new TestTenantContext(tenantId);
        using var services = new ServiceCollection().AddSingleton<IIdempotentRequestContext>(binding).BuildServiceProvider();
        if (automatic)
        {
            using var tracker = new AuditTestDbContext(new DbContextOptionsBuilder<AuditTestDbContext>()
                .UseNpgsql("Host=localhost;Database=audit_model_test").Options);
            tracker.Add(new AuditedRecord(tenantId, "Name", "masked", "demo@example.test"));
            var trail = ActivatorUtilities.CreateInstance<AuditTrailInterceptor>(services, current, tenant, TimeProvider.System, new RequestInfo());
            trail.PrepareAuditEntries(tracker);
            return Assert.Single(tracker.ChangeTracker.Entries<AuditEntry>()).Entity;
        }

        using var context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql("Host=localhost;Database=explicit_audit_model_test").Options, tenant);
        var log = ActivatorUtilities.CreateInstance<AuditLog>(services, context, tenant, current, TimeProvider.System);
        log.Record(AuditAction.Custom, "Test", Guid.NewGuid(), new Dictionary<string, object?>());
        return Assert.Single(context.ChangeTracker.Entries<AuditEntry>()).Entity;
    }

    private sealed record Actor(Guid? UserId, Guid? IntegrationCredentialId) : ICurrentUser
    {
        public Access? Access { get; init; } = Domain.Users.Access.Business;
    }

    private sealed class RequestInfo : IRequestInfo
    {
        public string? IpAddress => null;
        public string? UserAgent => null;
    }

    private sealed class Caller(CapabilityChannel channel) : ICapabilityCaller
    {
        public Access? Access => Domain.Users.Access.Business;
        public CapabilityChannel Channel => channel;
        public Task<bool> CanInvokeAsync(Access? access, IReadOnlyList<string> permissions, string? module, Guid? companyId,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlySet<Guid>?> PermittedCompanyIdsAsync(Access? access, IReadOnlyList<string> permissions, string? module,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
