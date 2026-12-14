using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// KAN-681: toda tabla dice quién la limpia o por qué no se borra, también las de los módulos. Las que tienen datos
/// personales ya lo dicen en <see cref="PersonalDataPurgeTests"/>; las demás, en <c>TableRetention.txt</c>. Las
/// «pendiente» son las que había al crear el control (<c>TableRetentionOriginalPending.txt</c>) y solo bajan: una tabla
/// nueva nace con su retención o su motivo.
/// </summary>
public sealed class TableRetentionTests
{
    private const string FileName = "TableRetention.txt";
    private const string OriginalPendingFileName = "TableRetentionOriginalPending.txt";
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
    public void Pending_tables_only_go_down()
    {
        var declared = Declared();
        var added = AddedAsPending(declared, Lines(OriginalPendingFileName).ToHashSet(StringComparer.Ordinal));

        Assert.True(added.Length == 0,
            $"Una tabla nueva no nace «{Pending}»: decí en {FileName} quién la limpia o por qué se conserva. " +
            string.Join(", ", added));
        Assert.Equal(PendingCeiling, declared.Values.Count(fields => fields[0] == Pending));
    }

    [Fact]
    public void The_control_rejects_a_new_table_marked_as_pending()
    {
        var declared = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["tenant.Vieja"] = [Pending],
            ["tenant.Nueva"] = [Pending],
        };

        // El total no sube si otra pendiente recibe su motivo en el mismo cambio: por eso se comparan los nombres.
        Assert.Equal(["tenant.Nueva"], AddedAsPending(declared, ["tenant.Vieja", "tenant.Otra"]));
    }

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

    private static string[] AddedAsPending(Dictionary<string, string[]> declared, HashSet<string> original) =>
        [.. declared.Where(line => line.Value[0] == Pending && !original.Contains(line.Key))
            .Select(line => line.Key).Order(StringComparer.Ordinal)];

    private static IEnumerable<string> Lines(string file) =>
        File.ReadLines(Path.Combine(SolutionRoot.FullPath, "tests", "ArquitecturaBaseMultitenant.ArchitectureTests", file))
            .Where(line => line.Length > 0 && line[0] != '#');

    private static Dictionary<string, string[]> Declared() =>
        Lines(FileName)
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
