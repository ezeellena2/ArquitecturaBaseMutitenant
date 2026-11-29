using System.Reflection;
using ArquitecturaBaseMultitenant.ArchitectureTests.Support;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// Detecta consultas que ignoran filtros de tenant, publicación o partes fuera de las excepciones
/// autorizadas. Exige pasar la lista exacta de filtros como constante literal en la llamada y distingue
/// el filtro de borrado lógico que sí puede omitirse.
/// </summary>
public sealed class QueryFilterBypassTests
{
    private const string EfExtensions = "Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions";
    private const string PlatformReaders =
        "ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers.Platform";
    private const string LoginInvitationRepository =
        "ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories.LoginInvitationRepository";

    [Fact]
    public void Tenant_public_and_parties_filters_are_never_bypassed_outside_platform_readers()
    {
        var calls = new[]
        {
            Assembly.Load("ArquitecturaBaseMultitenant.Application"),
            Assembly.Load("ArquitecturaBaseMultitenant.Infrastructure"),
            Assembly.Load("ArquitecturaBaseMultitenant.Api"),
        }.SelectMany(CallSites.Calls).Where(IsIgnoreQueryFilters).ToArray();

        Assert.NotEmpty(calls);
        Assert.Empty(BypassViolations(calls));
    }

    [Fact]
    public void Detector_catches_unnamed_tenant_and_variable_bypasses_even_with_soft_delete_literals_elsewhere()
    {
        string[] probeMethods =
        [
            nameof(BypassAll),
            nameof(BypassTenant),
            nameof(BypassVariableWithUnrelatedSoftDeleteLiteral),
            nameof(BypassMixedCollection),
            nameof(BypassTenantInTernaryElseBranch),
            nameof(BypassTenantInTernaryThenBranch),
            nameof(BypassTenantInCollectionExpressionTernary),
            nameof(OnlySoftDelete),
            nameof(OnlySoftDeleteExplicitArray),
            nameof(OnlySoftDeleteAlongsideUnrelatedTenantLiteral),
        ];

        var calls = CallSites.Calls(typeof(QueryFilterBypassTests).Assembly)
            .Where(call => call.Owner == typeof(QueryFilterBypassTests).FullName
                && probeMethods.Contains(call.OwnerMethod, StringComparer.Ordinal))
            .Where(IsIgnoreQueryFilters)
            .ToArray();

        Assert.Equal(probeMethods.Length, calls.Length);
        var violations = BypassViolations(calls);

        Assert.Contains(violations, value => value.EndsWith(nameof(BypassAll), StringComparison.Ordinal));
        Assert.Contains(violations, value => value.EndsWith(nameof(BypassTenant), StringComparison.Ordinal));
        Assert.Contains(violations, value => value.EndsWith(nameof(BypassVariableWithUnrelatedSoftDeleteLiteral), StringComparison.Ordinal));
        Assert.Contains(violations, value => value.EndsWith(nameof(BypassMixedCollection), StringComparison.Ordinal));
        // Un ternario arma la lista en dos ramas: leer hacia atrás ve solo la pegada a la llamada, sea cual sea.
        Assert.Contains(violations, value => value.EndsWith(nameof(BypassTenantInTernaryElseBranch), StringComparison.Ordinal));
        Assert.Contains(violations, value => value.EndsWith(nameof(BypassTenantInTernaryThenBranch), StringComparison.Ordinal));
        Assert.Contains(violations, value => value.EndsWith(nameof(BypassTenantInCollectionExpressionTernary), StringComparison.Ordinal));

        Assert.DoesNotContain(violations, value => value.EndsWith(nameof(OnlySoftDelete), StringComparison.Ordinal));
        Assert.DoesNotContain(violations, value => value.EndsWith(nameof(OnlySoftDeleteExplicitArray), StringComparison.Ordinal));
        Assert.DoesNotContain(violations, value => value.EndsWith(nameof(OnlySoftDeleteAlongsideUnrelatedTenantLiteral), StringComparison.Ordinal));
    }

    private static string[] BypassViolations(IEnumerable<CallSites.Call> calls) =>
        [.. calls.Where(IsIgnoreQueryFilters)
            .Where(call => !IsAllowedBypass(call))
            .Select(call => $"{call.Owner}.{call.OwnerMethod}")
            .Distinct(StringComparer.Ordinal)];

    private static bool IsAllowedBypass(CallSites.Call call)
    {
        if (call.Owner.StartsWith(PlatformReaders + ".", StringComparison.Ordinal))
        {
            return true;
        }

        if (call.ParameterCount != 2 || call.ConstantStringListArgument is not { Count: > 0 } filters)
        {
            return false;
        }

        if (call.Owner == LoginInvitationRepository)
        {
            return filters.All(filter => filter == "Tenant");
        }

        return filters.All(filter => filter == "SoftDelete");
    }

    private static bool IsIgnoreQueryFilters(CallSites.Call call) =>
        call.DeclaringType == EfExtensions && call.Method == nameof(EntityFrameworkQueryableExtensions.IgnoreQueryFilters);

    private static IQueryable<object> BypassAll(IQueryable<object> rows) => rows.IgnoreQueryFilters();

    private static IQueryable<object> BypassTenant(IQueryable<object> rows) => rows.IgnoreQueryFilters(["Tenant"]);

    private static IQueryable<object> BypassVariableWithUnrelatedSoftDeleteLiteral(
        IQueryable<object> rows,
        IReadOnlyCollection<string> filterNames)
    {
        _ = "SoftDelete";
        return rows.IgnoreQueryFilters(filterNames);
    }

    private static IQueryable<object> BypassMixedCollection(IQueryable<object> rows, string dynamicFilter) =>
        rows.IgnoreQueryFilters(["SoftDelete", dynamicFilter]);

    // Con arreglos, las dos ramas tienen el mismo tipo y se juntan justo en la llamada: la rama pegada es la del then.
    private static IQueryable<object> BypassTenantInTernaryElseBranch(IQueryable<object> rows, bool onlyDeleted) =>
        rows.IgnoreQueryFilters(onlyDeleted ? new[] { "SoftDelete" } : new[] { "Tenant" });

    private static IQueryable<object> BypassTenantInTernaryThenBranch(IQueryable<object> rows, bool allTenants) =>
        rows.IgnoreQueryFilters(allTenants ? new[] { "Tenant" } : new[] { "SoftDelete" });

    private static IQueryable<object> BypassTenantInCollectionExpressionTernary(IQueryable<object> rows, bool onlyDeleted) =>
        rows.IgnoreQueryFilters(onlyDeleted ? ["SoftDelete"] : ["Tenant"]);

    private static IQueryable<object> OnlySoftDelete(IQueryable<object> rows) => rows.IgnoreQueryFilters(["SoftDelete"]);

    private static IQueryable<object> OnlySoftDeleteExplicitArray(IQueryable<object> rows) =>
        rows.IgnoreQueryFilters(new[] { "SoftDelete" });

    private static IQueryable<object> OnlySoftDeleteAlongsideUnrelatedTenantLiteral(IQueryable<object> rows)
    {
        _ = "Tenant";
        return rows.IgnoreQueryFilters(["SoftDelete"]);
    }
}
