using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Notifications;

/// <summary>El alta lee únicamente el plazo global del historial. La columna inicia como la regla del dominio.</summary>
public sealed class NoticeHistoryRetentionReaderTests
{
    [Fact]
    public async Task The_reader_projects_only_the_retention_of_the_platform_singleton()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql("Host=localhost;Database=notices");
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new TenantContext());
        var settings = db.Model.FindEntityType(typeof(PlatformSettings))!;
        var column = settings.FindProperty(nameof(PlatformSettings.NoticeHistoryRetentionDays))!;
        Assert.False(column.IsNullable);
        Assert.Equal(PlatformSettings.DefaultNoticeHistoryRetentionDays, column.GetDefaultValue());

        var sql = new NoticeHistoryRetentionReader(db).RetentionDays().ToQueryString();
        Assert.Contains(PlatformSettings.SingletonIdValue, sql);
        Assert.Contains(nameof(PlatformSettings.NoticeHistoryRetentionDays), sql);
        Assert.DoesNotContain(nameof(PlatformSettings.SupportEmail), sql);
        Assert.DoesNotContain(nameof(PlatformSettings.SalesEmail), sql);
    }
}
