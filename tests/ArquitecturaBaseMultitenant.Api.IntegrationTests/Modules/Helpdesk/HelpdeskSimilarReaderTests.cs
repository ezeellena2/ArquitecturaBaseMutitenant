using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Busca sobre PostgreSQL con el rol de la aplicación y dos organizaciones con títulos coincidentes.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskSimilarReaderTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Prefixes_only_find_shared_open_human_requests_in_the_current_organization()
    {
        using var host = HelpdeskTestHost.Installed(factory);
        await using var first = await OrganizationAsync(host, "Sugerencias A");
        await using var other = await OrganizationAsync(host, "Sugerencias B");
        var now = first.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var byTitle = Request("Cálculo mensual", now);
        var byDescription = Request("Impresora", now, "Papelería pendiente");
        Assert.True(byDescription.LinkTicket("601", "SOP-601", now));
        Assert.True(byDescription.ApplyStatus(HelpdeskRequestStatus.InProgress, now));
        var resolved = Request("Cálculo resuelto", now);
        Assert.True(resolved.LinkTicket("602", "SOP-602", now));
        Assert.True(resolved.ApplyStatus(HelpdeskRequestStatus.Resolved, now));
        var deleted = Request("Cálculo borrado", now);
        Assert.True(deleted.LinkTicket("603", "SOP-603", now));
        Assert.True(deleted.ConfirmDeletion(now));
        var integration = HelpdeskRequest.CreateForIntegration(Guid.CreateVersion7(), HelpdeskRequestType.Problem,
            "Cálculo de integración", "Papelería", now).Value;
        var foreign = Request("Cálculo ajeno", now, "Papelería");
        await StoreAsync(other, foreign);
        await StoreAsync(first, byTitle, byDescription, resolved, deleted, integration,
            Request("Cálculo privado", now, "Papelería", HelpdeskVisibility.Private),
            Request("Recalcular", now), Request("Noveno término", now));

        var reader = first.ServiceProvider.GetRequiredService<IHelpdeskSimilarReader>();
        var found = await reader.ListAsync("¡CALCU! | 'papelér':* & !", Ct);
        Assert.Equal(2, found.Count);
        Assert.Contains(new HelpdeskSimilarItem(byTitle.Id, null, byTitle.Title, HelpdeskRequestStatus.Received), found);
        Assert.Contains(new HelpdeskSimilarItem(byDescription.Id, "SOP-601", byDescription.Title, HelpdeskRequestStatus.InProgress), found);
        Assert.Equal(foreign.Id, Assert.Single(await other.ServiceProvider.GetRequiredService<IHelpdeskSimilarReader>()
            .ListAsync("calcu", Ct)).Id);

        Assert.Empty(await reader.ListAsync("de !() %_ ca | 12 :*", Ct));
        Assert.Empty(await reader.ListAsync("peler", Ct));
        var capped = await reader.ListAsync("árbol ARBOL xxx yyy aaa bbb ccc ddd cálcu noven", Ct);
        Assert.Equal(byTitle.Id, Assert.Single(capped).Id);
        Assert.DoesNotContain(byTitle.Title, capped[0].ToString());
        Assert.DoesNotContain(byTitle.Title, new HelpdeskSimilarResponse(capped).ToString());
    }

    [Fact]
    public async Task Three_suggestions_are_ranked_before_breaking_ties_by_creation_and_id()
    {
        using var host = HelpdeskTestHost.Installed(factory);
        await using var scope = await OrganizationAsync(host, "Relevancia");
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var strongest = Request("Factura", now.AddDays(-2), "Factura factura factura");
        var older = Request("Factura", now.AddDays(-1));
        var a = Request("Factura", now);
        var b = Request("Factura", now);
        await StoreAsync(scope, older, a, b, strongest);

        var reader = scope.ServiceProvider.GetRequiredService<IHelpdeskSimilarReader>();
        var matches = await reader.ListAsync("factur", Ct);
        var tied = new[] { a.Id, b.Id }.OrderDescending();
        Assert.Equal(tied.Prepend(strongest.Id), matches.Select(item => item.Id));
    }

    private static HelpdeskRequest Request(string title, DateTime nowUtc, string description = "Detalle",
        HelpdeskVisibility visibility = HelpdeskVisibility.Shared) =>
        HelpdeskRequest.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), HelpdeskRequestOrigin.Web,
            HelpdeskRequestType.Problem, title, description, visibility, nowUtc).Value;

    private static async Task<AsyncServiceScope> OrganizationAsync(WebApplicationFactory<Program> host, string name)
    {
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, client, owner, name);
        var scope = host.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
        return scope;
    }

    private static async Task StoreAsync(AsyncServiceScope scope, params HelpdeskRequest[] requests)
    {
        var repository = scope.ServiceProvider.GetRequiredService<IHelpdeskRequestRepository>();
        var unit = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var saved = await unit.ExecuteInTransactionAsync(_ =>
        {
            foreach (var request in requests)
                repository.Add(request, request.AuthorId.HasValue ? HelpdeskParticipant.ForAuthor(request) : null);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
    }
}
