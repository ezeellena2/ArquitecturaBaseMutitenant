using ArquitecturaBaseMultitenant.ArchitectureTests.Support;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>Las ofertas y los pedidos son globales. Solo los adaptadores con alcance declarado pueden consultarlos.</summary>
public sealed class ModuleRequestStorageAccessTests
{
    [Fact]
    public void Global_module_storage_stays_in_the_reviewed_adapters()
    {
        const string persistence = "ArquitecturaBaseMultitenant.Infrastructure.Persistence.";
        string[] allowed =
        [
            persistence + "Readers.ModuleOfferReader",
            persistence + "Repositories.ModuleOfferRepository",
            persistence + "Readers.OrganizationModuleStateReader",
            persistence + "Repositories.OrganizationModuleRequestRepository",
            persistence + "Readers.PlatformModuleRequestReader",
            persistence + "Repositories.PlatformModuleRequestRepository",
        ];
        var context = typeof(ApplicationDbContext);
        var callers = CallSites.Calls(context.Assembly)
            .Where(call => call.Owner != context.FullName && (
                call.DeclaringType == context.FullName && call.Method is "get_ModuleRequests" or "get_ModuleOffers"
                || call.Method == "Set" && call.DeclaringType.Contains("DbContext", StringComparison.Ordinal)
                && call.GenericArguments is { } args
                && args.Any(type => type == typeof(ModuleRequest).FullName || type == typeof(ModuleOffer).FullName)))
            .Select(call => call.Owner).Distinct(StringComparer.Ordinal).ToArray();
        Assert.Contains(persistence + "Readers.OrganizationModuleStateReader", callers);
        Assert.Contains(persistence + "Repositories.OrganizationModuleRequestRepository", callers);
        Assert.Empty(callers.Except(allowed, StringComparer.Ordinal));
    }
}
