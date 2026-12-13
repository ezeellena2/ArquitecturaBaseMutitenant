using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// KAN-681: toda tabla dice quién la limpia o por qué no se borra, también las de los módulos. Las que tienen datos
/// personales ya lo dicen en <see cref="PersonalDataPurgeTests"/>; las demás, en <c>TableRetention.txt</c>. Las
/// «pendiente» son las que había al crear el control y solo bajan: una tabla nueva nace con su retención o su motivo.
/// </summary>
public sealed class TableRetentionTests
{
    private const string FileName = "TableRetention.txt";
    private const string Pending = "pendiente";
    private const string Kept = "se conserva";
    private const string Purged = "purga: ";
    private const int PendingCeiling = 140;

    [Fact]
    public void Every_table_says_who_cleans_it_or_why_it_is_kept()
    {
        var tables = Tables();
        var declared = Declared();

        // El detector ve el modelo entero: si perdiera los módulos, el control pasaría en silencio.
        Assert.Contains("identity.LoginCodes", tables);
        Assert.Contains(tables, table => !PersonalDataPurgeTests.DeclaredTables.Contains(table)
            && table.Contains("WhatsApp", StringComparison.Ordinal));

        string[] unnamed = [.. tables.Except(declared.Keys, StringComparer.Ordinal)
            .Except(PersonalDataPurgeTests.DeclaredTables, StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        Assert.True(unnamed.Length == 0,
            $"Tablas sin retención ni motivo (sumalas a {FileName}):{Environment.NewLine}{string.Join(Environment.NewLine, unnamed)}");
        Assert.Empty(declared.Keys.Except(tables, StringComparer.Ordinal));
        Assert.Empty(declared.Keys.Intersect(PersonalDataPurgeTests.DeclaredTables, StringComparer.Ordinal));
    }

    [Fact]
    public void Every_declaration_has_a_purger_that_exists_or_a_reason()
    {
        var workers = typeof(ApplicationDbContext).Assembly.GetTypes().Select(type => type.Name).ToHashSet(StringComparer.Ordinal);

        Assert.All(Declared(), line => Assert.True(IsValid(line.Value, workers), $"{line.Key}: declaración inválida."));
    }

    [Fact]
    public void Pending_tables_only_go_down() =>
        Assert.Equal(PendingCeiling, Declared().Values.Count(fields => fields[0] == Pending));

    [Theory]
    [InlineData(true, "pendiente")]
    [InlineData(true, "se conserva", "el catálogo del seed")]
    [InlineData(true, "purga: LoginJob", "a los 30 días")]
    [InlineData(true, "purga: trigger forget", "con su fila")]
    [InlineData(false, "se conserva")]
    [InlineData(false, "purga: OtroJob", "a los 30 días")]
    [InlineData(false, "purga: LoginJob", " ")]
    [InlineData(false, "después vemos", "motivo")]
    public void The_control_asks_for_a_real_purger_or_a_reason(bool valid, params string[] fields) =>
        Assert.Equal(valid, IsValid(fields, new HashSet<string>(StringComparer.Ordinal) { "LoginJob" }));

    private static bool IsValid(string[] fields, HashSet<string> workers)
    {
        if (fields is [Pending]) return true;
        if (fields is not [var kind, var why] || string.IsNullOrWhiteSpace(why)) return false;
        if (kind == Kept) return true;
        if (!kind.StartsWith(Purged, StringComparison.Ordinal)) return false;
        var purger = kind[Purged.Length..];
        return purger.StartsWith("trigger ", StringComparison.Ordinal) || workers.Contains(purger);
    }

    private static Dictionary<string, string[]> Declared() =>
        File.ReadLines(Path.Combine(SolutionRoot.FullPath, "tests", "ArquitecturaBaseMultitenant.ArchitectureTests", FileName))
            .Where(line => line.Length > 0 && line[0] != '#')
            .Select(line => line.Split('|', StringSplitOptions.TrimEntries))
            .ToDictionary(fields => fields[0], fields => fields[1..], StringComparer.Ordinal);

    private static HashSet<string> Tables()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql("Host=localhost;Database=architecture_guard");
        options.UseOpenIddict<Guid>();
        using var context = new ApplicationDbContext(options.Options, new NoTenantContext());
        return context.Model.GetEntityTypes()
            .Where(entity => entity.GetTableName() is not null)
            .Select(entity => $"{entity.GetSchema()}.{entity.GetTableName()}")
            .ToHashSet(StringComparer.Ordinal);
    }

    private sealed class NoTenantContext : ITenantContext
    {
        public Guid? TenantId => null;

        public TenantKind? TenantKind => null;

        public Guid RequiredTenantId => throw new NotSupportedException();
    }
}
