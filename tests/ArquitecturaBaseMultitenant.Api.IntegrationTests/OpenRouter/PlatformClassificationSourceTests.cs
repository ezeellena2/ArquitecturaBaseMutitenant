using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.OpenRouter;

/// <summary>El origen de la autorización es independiente del asiento que liquida el intento.</summary>
public sealed class PlatformClassificationSourceTests
{
    [Fact]
    public void Only_the_platform_owns_the_connection_and_the_authorized_quote_for_one_attempt()
    {
        using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql("Host=localhost;Database=not-opened").Options, new TenantContext());
        var tables = db.Model.GetEntityTypes().Where(t => t.GetSchema() == "platform").ToArray();
        var connection = Assert.Single(tables, t => t.ClrType == typeof(PlatformOpenRouterCredential));
        Assert.True(connection.FindProperty("Version")!.IsConcurrencyToken);
        Assert.Null(connection.FindProperty("TenantId"));
        var source = Assert.Single(tables, t => t.GetTableName() == "PlatformClassificationOffers");
        Assert.Equal("OperationId", Assert.Single(source.FindPrimaryKey()!.Properties).Name);
        foreach (var name in new[] { "AttemptId", "Reference" })
            Assert.Contains(source.GetIndexes(), i => i.IsUnique && i.Properties.Count == 1 && i.Properties[0].Name == name);
        Assert.DoesNotContain(source.GetProperties(), p => p.Name is "Title" or "Description" or "ProtectedKey" or "Options");
    }
}
