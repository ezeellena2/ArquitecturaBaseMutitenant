using System.Collections.Concurrent;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Organization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// La Api con el estado simulado de las organizaciones (E10-H, K1) y a la vista quién toma un lugar de subida. Las clases de
/// <see cref="SimulatedAvailabilityGroup"/> comparten este único host y van de a una: cada caso usa sus propias organizaciones.
/// </summary>
public sealed partial class SimulatedAvailabilityHost : IAsyncLifetime
{
    private readonly ApiFactory _factory = new();
    private WebApplicationFactory<Program>? _host;

    internal SimulatedTenantAvailability Availability { get; } = new();

    internal ConcurrentQueue<Guid> SlotHolders { get; } = new();

    internal WebApplicationFactory<Program> Factory =>
        _host ?? throw new InvalidOperationException("InitializeAsync builds the host.");

    public async ValueTask InitializeAsync()
    {
        await _factory.InitializeAsync();
        _host = _factory.WithWebHostBuilder(builder =>
        {
            InstallHelpdeskForAvailability(builder);
            builder.ConfigureTestServices(services =>
            {
                services.Replace(ServiceDescriptor.Singleton<ITenantAvailability>(Availability));
                services.AddSingleton<IExclusiveSlots>(provider =>
                    new ObservedSlots(ActivatorUtilities.CreateInstance<RedisExclusiveSlots>(provider), SlotHolders));
            });
        });
    }

    static partial void InstallHelpdeskForAvailability(IWebHostBuilder builder);

    public async ValueTask DisposeAsync()
    {
        if (_host is not null) await _host.DisposeAsync();
        await _factory.DisposeAsync();
    }

    internal HttpClient Client(string baseAddress = "https://localhost") =>
        Factory.CreateClient(new() { BaseAddress = new Uri(baseAddress), AllowAutoRedirect = false });

    /// <summary>Una organización con su Dueño, que ya entró a trabajar en ella.</summary>
    internal async Task<OrganizationOwner> OwnerAsync(string organization, CancellationToken ct)
    {
        var browser = Client();
        var account = await AccountJourney.RegisterAsync(Factory, browser, ct);
        var tenantId = await OrganizationJourney.StageAsync(Factory, account, organization, ct);
        return new OrganizationOwner(account, browser, tenantId, await EnterAsync(browser, "business", tenantId, ct));
    }

    internal Task<EnteredSession> EnterAsync(HttpClient browser, string access, Guid? tenantId, CancellationToken ct) =>
        EnteredSession.EnterAsync(Factory, browser, access, tenantId, ct);

    private sealed class ObservedSlots(IExclusiveSlots inner, ConcurrentQueue<Guid> holders) : IExclusiveSlots
    {
        public Task<IExclusiveSlot?> TryTakeAsync(string scope, Guid holderId, CancellationToken cancellationToken)
        {
            holders.Enqueue(holderId);
            return inner.TryTakeAsync(scope, holderId, cancellationToken);
        }
    }
}

/// <summary>El Dueño de una organización: el navegador guarda la cookie de su ingreso y la sesión es la de la pantalla abierta.</summary>
internal sealed record OrganizationOwner(AccountJourney Account, HttpClient Browser, Guid TenantId, EnteredSession Session)
{
    internal HttpClient Client => Session.Client;
}

/// <summary>Un solo host para todas las pruebas que simulan una organización en pausa: levantar uno por clase las hace lentas.</summary>
[CollectionDefinition(Name)]
public sealed class SimulatedAvailabilityGroup : ICollectionFixture<SimulatedAvailabilityHost>
{
    public const string Name = "SimulatedAvailability";
}
