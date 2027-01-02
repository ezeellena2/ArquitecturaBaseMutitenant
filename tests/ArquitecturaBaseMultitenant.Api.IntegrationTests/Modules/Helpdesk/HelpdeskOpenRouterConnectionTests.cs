using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;
using ArquitecturaBaseMultitenant.Infrastructure.StructuredData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Soporte aislado del Asistente. El permiso sigue vigente aunque cambie la versión durante el transporte local.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskOpenRouterConnectionTests(ApiFactory factory)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Standalone_helpdesk_uses_only_the_original_platform_connection_until_delivery(bool rotate)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = factory.Services.CreateAsyncScope();
        var db = database.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var protector = database.ServiceProvider.GetRequiredService<IPayloadProtector>();
        var clock = new FakeTimeProvider(new DateTimeOffset(2041, rotate ? 4 : 3, 12, 14, 0, 0, TimeSpan.Zero));
        var local = new Simulation(protector, clock.GetUtcNow().UtcDateTime, rotate);

        // Solo compartimos con el host los recursos de persistencia y protección.
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(db);
        services.AddSingleton(protector);
        services.AddSingleton(database.ServiceProvider.GetRequiredService<IUnitOfWork>());
        services.AddSingleton<TimeProvider>(clock);
        services.AddHelpdeskClassificationSteps();
        services.AddScoped<IPlatformClassificationStore, PlatformClassificationStore>();
        services.AddScoped<IRequestClassifier, PlatformRequestClassifier>();
        services.AddSingleton<IHelpdeskClassificationSource>(local);
        services.AddSingleton<IPlatformClassificationSource>(local);
        services.AddSingleton<IPlatformClassificationTransport>(local);
        services.AddSingleton<IOpenRouterConnectionRepository>(local);
        await using var provider = services.BuildServiceProvider(validateScopes: true);
        await using var scope = provider.CreateAsyncScope();
        var requester = scope.ServiceProvider.GetRequiredService<HelpdeskClassificationRequester>();
        Assert.Null(scope.ServiceProvider.GetService<IOrganizationOpenRouterConnectionRepository>());
        var sent = new List<RequestClassification?>();
        var draft = new HelpdeskTicketDraft(local.Target, HelpdeskRequestType.Problem, "Acceso", "No abre el panel",
            "Ejemplo", null, null, null, null, "https://example.org");
        await requester.CreateAsync(draft, (suggestion, _) =>
        {
            sent.Add(suggestion);
            return Task.FromResult(new HelpdeskTicketResult(HelpdeskTicketOutcome.Linked));
        }, ct);

        Assert.Equal(1, local.Calls);
        Assert.Equal(rotate ? null : new RequestClassification("1", "2"), Assert.Single(sent));
        var entry = await db.Set<PlatformClassificationOperation>().AsNoTracking()
            .SingleAsync(x => x.OperationId == local.Target.RequestId, ct);
        Assert.Equal(local.Operator, entry.ActorId);
        Assert.Equal(7, entry.ConnectionVersion);
    }

    private sealed class Simulation : IHelpdeskClassificationSource, IPlatformClassificationSource,
        IPlatformClassificationTransport, IOpenRouterConnectionRepository
    {
        public HelpdeskTicketTarget Target { get; } = new(Guid.NewGuid(), Guid.NewGuid());
        public Guid Operator { get; } = Guid.NewGuid();
        public int Calls { get; private set; }
        private readonly Guid authorization = Guid.NewGuid();
        private readonly PlatformClassificationOrigin origin;
        private readonly PlatformOpenRouterCredential row;
        private readonly PlatformOpenRouterConnection? replacement;
        private uint version = 7;

        public Simulation(IPayloadProtector protector, DateTime now, bool rotate)
        {
            PlatformOpenRouterConnection Connection(string fake) =>
                new(protector.Protect(fake, PlatformOpenRouterConnection.ProtectionScope), Operator, now, now, true);
            row = PlatformOpenRouterCredential.Create(Connection("local-original"));
            replacement = rotate ? Connection("local-replacement") : null;

            var currency = CurrencyCode.Create("USD").Value;
            var request = new OpenRouterUsageRequest(PlatformClassificationAuthorization.Purpose, "local",
                OpenRouterOwner.Platform, new(Target.OrganizationId, Target.RequestId, authorization,
                    new Money(10, currency), new Money(3, currency)));
            var link = new OpenRouterUsageConnection(row.Id, null, version, true);
            var actor = new OpenRouterUsageActor(Operator, Access.Platform, null, null, "test");
            var binding = new OpenRouterUsageBinding(actor, request, new(null, OpenRouterOwner.Platform), row.Id, version, 4);
            var quote = new OpenRouterUsageQuote(Target.RequestId, binding, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
                new Money(1, currency), now.AddMinutes(3), DateOnly.FromDateTime(now));
            origin = new(1, new(actor, request, true, true, true, link, new(binding.Account, Operator, 4, true, true)),
                new(authorization, quote, now, now.AddHours(1), true), true);
        }

        public Task<HelpdeskClassificationAccess?> ReadAsync(HelpdeskTicketTarget target, CancellationToken ct) =>
            Task.FromResult<HelpdeskClassificationAccess?>(target == Target
                ? new(target, authorization, true, true, [new("1", "Normal")], [new("2", "Web")]) : null);

        public Task<PlatformClassificationOrigin?> ReadAsync(Guid organizationId, Guid requestId, CancellationToken ct) =>
            Task.FromResult(organizationId == Target.OrganizationId && requestId == Target.RequestId ? origin : null);

        public Task<OpenRouterReceiptReading?> FindReceiptAsync(Guid operationId, Guid attemptId, CancellationToken ct) =>
            Task.FromResult<OpenRouterReceiptReading?>(null);

        public Task<(uint Version, PlatformOpenRouterConnection? Connection)> ReadAsync(CancellationToken ct) =>
            Task.FromResult<(uint, PlatformOpenRouterConnection?)>((version, row.Snapshot()));

        public Task<(uint Version, PlatformOpenRouterConnection? Connection)> LockAsync(CancellationToken ct) =>
            throw new NotSupportedException();

        public void Set(PlatformOpenRouterConnection connection) => throw new NotSupportedException();

        public Task<string?> SendOnceAsync(RequestClassificationPermit permit, string instructions, string inputJson,
            CancellationToken ct)
        {
            Calls++;
            Assert.True(permit.HasPlatformConnection());
            Assert.Equal(row.Id, permit.Opened!.Id);
            Assert.Equal(version, permit.Opened.Version);
            Assert.DoesNotContain(row.ProtectedKey, inputJson);
            if (replacement is not null)
            {
                row.Apply(replacement);
                version++;
            }

            return Task.FromResult<string?>("""{"priorityId":"1","componentId":"2"}""");
        }
    }
}
