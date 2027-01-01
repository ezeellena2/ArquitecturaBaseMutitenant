using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.OpenRouter;

/// <summary>La competencia entre procesos requiere una barrera física aun cuando la clave no existía.</summary>
public sealed class PlatformClassificationModelTests
{
    [Fact]
    public void Operation_attempt_and_receipt_are_unique_across_origins_and_limits_share_the_period()
    {
        using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql("Host=localhost;Database=not-opened").Options, new TenantContext());
        var tables = db.Model.GetEntityTypes().Where(t => t.GetSchema() == "platform");
        var operation = Assert.Single(tables, t => t.GetTableName() == "PlatformClassificationOperations");
        Assert.Equal("OperationId", Assert.Single(operation.FindPrimaryKey()!.Properties).Name);
        foreach (var key in new[] { "AttemptId", "Reference" })
            Assert.Contains(operation.GetIndexes(), index => index.IsUnique && index.Properties.Count == 1
                && index.Properties[0].Name == key);

        var period = Assert.Single(tables, t => t.GetTableName() == "PlatformClassificationPeriods");
        Assert.Equal(["StartUtc", "Monthly"], period.FindPrimaryKey()!.Properties.Select(p => p.Name));
    }
}
