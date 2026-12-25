using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// Lo que paga Plataforma avisa al correo de soporte: las organizaciones que usan su clave y el tope de Personas. Cargarlo despierta de una
/// vez todos esos avisos, aunque sean más de una página, y uno que falla no frena a los demás.
/// </summary>
public sealed class AssistantBudgetSupportEmailTests
{
    private const string Support = "soporte.plataforma@example.test";

    [Fact]
    public async Task Setting_the_support_email_sends_once_every_notice_the_platform_pays_and_none_of_the_others()
    {
        var renderer = new BrokenFor("Organización 007");
        await using var world = await AssistantBudgetWorld.StartAsync(configure: builder => builder.ConfigureTestServices(services =>
        {
            var original = services.Single(service => service.ServiceType == typeof(IAssistantBudgetEmailRenderer));
            services.Remove(original);
            services.AddScoped<IAssistantBudgetEmailRenderer>(provider => renderer.Around(
                (IAssistantBudgetEmailRenderer)ActivatorUtilities.CreateInstance(provider, original.ImplementationType!)));
        }));
        var person = await world.PersonAsync();
        await world.SpendPersonalAsync(person, 80);
        var ownKey = (await world.StrandedAsync("Con su clave")).Id;
        var organizations = await StageAsync(world, 2 * AssistantBudgetAlertService.PageSize + 5);
        await world.QuietAsync();
        Assert.Empty(await world.NoticesAsync(organizationId: null));

        await world.SetSupportEmailAsync(Support);

        var personal = Assert.Single(await world.WaitForNoticesAsync(organizationId: null, 1));
        Assert.Equal(Support, personal.To);
        Assert.True(await AssistantBudgetWorld.TryUntilAsync(async () => await CountAsync(world) == organizations.Count));
        await world.QuietAsync();

        // Todas las organizaciones menos la que falla, y Personas. La de la clave propia sigue esperando a un Dueño con correo.
        Assert.Equal(organizations.Count, await CountAsync(world));
        Assert.Empty(await world.NoticesAsync(organizations[6]));
        Assert.Single(await world.NoticesAsync(organizations[^1]));
        Assert.Empty(await world.NoticesAsync(ownKey));

        // La que falló se reintenta sola, con su propia espera, hasta quedar en la cola de fallidos.
        Assert.Equal((1L, "ready"), await RetryStateAsync(world));

        // Cambiar el correo por otro no repite lo que ya salió.
        await world.SetSupportEmailAsync("otro.soporte@example.test");
        await world.QuietAsync();
        Assert.Equal(organizations.Count, await CountAsync(world));
    }

    private static Task<long> CountAsync(AssistantBudgetWorld world) =>
        world.ScalarAsync<long>("""SELECT count(*) FROM platform."AssistantBudgetDeliveries" """);

    private static async Task<(long Waiting, string Status)> RetryStateAsync(AssistantBudgetWorld world)
    {
        const string Waiting = """
            FROM dispatch.dispatch_effects f JOIN dispatch.dispatch_events e USING (origin, effect_key, revision)
            WHERE e.contract = 'assistant.recheck-budget-alerts' AND f.status <> 'done' AND f.attempts = 1 AND f.not_before > now()
            """;
        return (await world.ScalarAsync<long>("SELECT count(*) " + Waiting), await world.ScalarAsync<string>("SELECT min(f.status) " + Waiting));
    }

    /// <summary>Organizaciones con la clave de Plataforma y su aviso pendiente, guardadas de una vez.</summary>
    private static async Task<IReadOnlyList<Guid>> StageAsync(AssistantBudgetWorld world, int count)
    {
        var ids = new List<Guid>();
        await world.SaveAsync((services, _) =>
        {
            var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var startUtc = new DateTime(nowUtc.Year, nowUtc.Month, 1, 0, 0, 0, DateTimeKind.Utc);
            var db = services.GetRequiredService<ApplicationDbContext>();
            for (var number = 1; number <= count; number++)
            {
                var organization = Tenant.CreateBusiness($"Organización {number:000}", requiresApproval: false);
                Assert.True(organization.Activate().IsSuccess);
                var month = AssistantBudgetMonth.Create(organization.Id, DateOnly.FromDateTime(startUtc), "UTC", startUtc, startUtc.AddMonths(1));
                db.AddRange(organization, month,
                    TenantFeature.Create(organization.Id, AssistantFeature.Key, true, TenantFeatureSource.Manual, null).Value,
                    AssistantBudgetAlert.Create(organization.Id, month.Id, AssistantKeyFunding.PlatformKey, 80, AssistantBudgetWorld.Usd(80),
                        AssistantBudgetWorld.Usd(100)));
                services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty,
                    organization.Id, "Prueba de los avisos del tope", nowUtc));
                ids.Add(organization.Id);
            }

            return Task.CompletedTask;
        });
        return ids;
    }

    /// <summary>El armado del correo falla para una sola organización.</summary>
    private sealed class BrokenFor(string organization)
    {
        public IAssistantBudgetEmailRenderer Around(IAssistantBudgetEmailRenderer inner) => new Renderer(inner, organization);

        private sealed class Renderer(IAssistantBudgetEmailRenderer inner, string organization) : IAssistantBudgetEmailRenderer
        {
            public Task<EmailMessage> RenderAsync(AssistantBudgetAlertNotice notice, CancellationToken ct) => notice.OrganizationName == organization
                ? throw new InvalidOperationException("The notice cannot be rendered.")
                : inner.RenderAsync(notice, ct);
        }
    }
}
