using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>La selección local solo se usa con el vínculo de Plataforma que sigue vigente al entregarla.</summary>
public sealed class HelpdeskClassificationCatalogTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("allowed")]
    [InlineData("organization")]
    [InlineData("authorization")]
    [InlineData("withdrawn")]
    [InlineData("rotated")]
    [InlineData("replacement")]
    [InlineData("daily")]
    [InlineData("owner")]
    [InlineData("purpose")]
    public async Task Only_the_authorized_selection_can_be_returned_without_opening_a_connection(string scenario)
    {
        using var bank = new PlatformClassificationBudgetTests.Bank();
        var grant = bank.Add();
        var target = new HelpdeskTicketTarget(grant.OrganizationId, grant.RequestId);
        var row = Assert.IsType<PlatformClassificationRow>(await bank.FindAsync(target.OrganizationId, target.RequestId, Ct));
        var binding = row.Binding;
        var reader = new Reader(scenario, target, grant.AuthorizationId, scenario switch
        {
            "daily" => new(binding with { Request = binding.Request with { Classification = grant with { DailyClassificationBudget = null } } }),
            "owner" => new(binding with { Account = new(grant.OrganizationId, OpenRouterOwner.Organization) }),
            "purpose" => new(binding with { Request = binding.Request with { Purpose = "another" } }),
            _ => row,
        });
        var catalog = new HelpdeskClassificationCatalogGuard(reader, reader);

        var result = await catalog.FindAsync(target, 17, HelpdeskRequestType.Improvement, Ct);

        if (scenario == "allowed")
        {
            Assert.NotNull(result);
            Assert.Equal(grant.AuthorizationId, result.AuthorizationId);
            Assert.Equal("high", Assert.Single(result.Priorities).Id);
            Assert.Equal("app", Assert.Single(result.Components).Id);
        }
        else Assert.Null(result);
        Assert.Equal(scenario is "daily" or "owner" or "purpose" ? 0 : 1, reader.Reads);
        Assert.Equal(0, bank.Platform.Openings);
        Assert.Equal(0, bank.Store.Writes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Catalog_rechecks_the_platform_ledger_after_reading_the_local_selection(bool revoke)
    {
        using var store = new PlatformClassificationPersistenceTests.Store();
        var grant = store.Grant;
        var target = new HelpdeskTicketTarget(grant.OrganizationId, grant.RequestId);
        var selection = new Reader("allowed", target, grant.AuthorizationId, new(store.Attempt.Binding))
        {
            AfterRead = revoke ? store.Revoke : null,
        };
        var catalog = new HelpdeskClassificationCatalogGuard(store.Reader, selection);

        var result = await catalog.FindAsync(target, 17, HelpdeskRequestType.Improvement, Ct);

        Assert.Equal(1, selection.Reads);
        if (revoke) Assert.Null(result);
        else Assert.Equal(grant.AuthorizationId, Assert.IsType<HelpdeskClassificationOptions>(result).AuthorizationId);
        Assert.Empty(store.Locks);
        Assert.Empty(store.Quotas);
        Assert.Equal(0, store.Data.Writes);
    }

    private sealed class Reader(string scenario, HelpdeskTicketTarget target, Guid authorization, PlatformClassificationRow row)
        : IPlatformClassificationReader, IHelpdeskClassificationOptionsReader
    {
        private PlatformClassificationRow? current = row;
        internal Action? AfterRead { get; init; }
        internal int Reads { get; private set; }

        public Task<PlatformClassificationRow?> FindAsync(Guid organizationId, Guid requestId, CancellationToken ct)
        {
            Assert.Equal(target, new HelpdeskTicketTarget(organizationId, requestId));
            return Task.FromResult(current);
        }

        public Task<HelpdeskClassificationOptionsRow?> ReadAsync(HelpdeskTicketTarget requested, Guid authorizationId,
            CancellationToken ct)
        {
            Assert.Equal(target, requested);
            Assert.Equal(authorization, authorizationId);
            Assert.Equal(1, ++Reads);
            var binding = current!.Binding;
            if (scenario == "withdrawn") current = null;
            if (scenario == "rotated") current = new(binding with { ConnectionVersion = binding.ConnectionVersion + 1 });
            if (scenario == "replacement")
            {
                var grant = binding.Request.Classification! with { AuthorizationId = Guid.CreateVersion7() };
                current = new(binding with { Request = binding.Request with { Classification = grant } });
            }
            var owner = scenario == "organization" ? target with { OrganizationId = Guid.CreateVersion7() } : target;
            var id = scenario == "authorization" ? Guid.CreateVersion7() : authorization;
            var options = new HelpdeskClassificationOptions(id, [new("high", "Alta")], [new("app", "Aplicación")]);
            AfterRead?.Invoke();
            return Task.FromResult<HelpdeskClassificationOptionsRow?>(new(owner, 17, HelpdeskRequestType.Improvement, options));
        }
    }
}
