using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

[Collection(ApiTestGroup.Name)]
public sealed class FormFileSettingsTests
{
    private const string Platform = "/api/platform/forms/settings";
    private const string Organization = FormsTestData.Forms + "/settings";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Migration_reapplies_in_an_empty_database_and_will_not_drop_private_settings()
    {
        await using var app = ApiFactory.ForMigrationBeforeBankEntities();
        await app.InitializeAsync();
        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(app.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, services.GetRequiredService<ITenantContext>(),
            services.GetServices<IPersistenceModelContributor>());
        var migrator = db.GetService<IMigrator>();
        const string previous = "20261209234549_StoredFiles";
        const string current = "20261210000922_FormSettings";

        await migrator.MigrateAsync(previous, Ct);
        Assert.DoesNotContain(current, await db.Database.GetAppliedMigrationsAsync(Ct));
        await migrator.MigrateAsync(cancellationToken: Ct);
        Assert.Contains(current, await db.Database.GetAppliedMigrationsAsync(Ct));

        using var organization = (await FormsTestData.BusinessAsync(app, "Configuración privada")).Client;
        using var saved = await organization.PutAsJsonAsync(Organization, new { maxFileMiB = 11, version = 0u }, Ct);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        var blocked = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(previous, Ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, blocked.SqlState);
        Assert.Equal("Form file settings and sealed limits cannot be represented by the previous schema.", blocked.MessageText);
        Assert.Contains(current, await db.Database.GetAppliedMigrationsAsync(Ct));
        await migrator.MigrateAsync(cancellationToken: Ct);
        Assert.Equal(11, (await OrganizationSettings(organization)).Choice);
    }

    [Fact]
    public async Task First_platform_edit_serializes_creates_and_lowering_the_ceiling_does_not_overwrite_an_organization()
    {
        await using var app = new ApiFactory();
        await app.InitializeAsync();
        var hold = new CommitHold(db => db.ChangeTracker.Entries<FormPlatformSettings>().Any());
        await using var host = app.WithWebHostBuilder(hold.Install);
        using var a = (await FormsTestData.BusinessAsync(app, "Formulario A")).Client;
        using var b = (await FormsTestData.BusinessAsync(app, "Formulario B")).Client;
        using var first = await OperatorAsync(host, PlatformPermissions.Settings.Manage);
        using var second = await OperatorAsync(host, PlatformPermissions.Settings.Manage);
        using var reader = await OperatorAsync(host, PlatformPermissions.Settings.Read);

        Assert.Equal((25, 25, 0u), await OrganizationSettings(a));
        using (var saved = await a.PutAsJsonAsync(Organization, new { maxFileMiB = 18, version = 0u }, Ct))
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        using (var denied = await reader.GetAsync(Platform, Ct))
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        var (savedTask, refusedTask) = await hold.RaceAsync(host.Services,
            () => first.PutAsJsonAsync(Platform, new { maxFileMiB = 7, version = 0u }, Ct),
            () => second.PutAsJsonAsync(Platform, new { maxFileMiB = 12, version = 0u }, Ct), Ct);
        using (var saved = await savedTask)
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        using (var refused = await refusedTask)
        {
            Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
            Assert.Equal("General.ConcurrencyConflict", (await refused.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
        }

        var stored = await OrganizationSettings(a);
        Assert.Equal((18, 7), (stored.Choice, stored.Maximum));
        Assert.Equal((7, 7, 0u), await OrganizationSettings(b));
        using var aboveCeiling = await a.PutAsJsonAsync(Organization, new { maxFileMiB = 8, version = stored.Version }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, aboveCeiling.StatusCode);
        var problem = await aboveCeiling.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(FormSettingsErrors.InvalidCode, problem.GetProperty("code").GetString());
        Assert.Contains("7 MB", problem.GetProperty("errors").GetProperty("maxFileMiB")[0].GetString(), StringComparison.Ordinal);

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var events = await db.SecurityEvents.AsNoTracking().Where(row => row.Type == SecurityEventType.PlatformSettingsChanged
            && row.Reason == "Forms platform settings changed").ToListAsync(Ct);
        Assert.Contains("formsMaxFileMiB", Assert.Single(events).Changes, StringComparison.Ordinal);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task Document_settings_preserve_legacy_requests_and_enforce_the_current_platform_ceiling()
    {
        await using var app = new ApiFactory();
        await app.InitializeAsync();
        using var organization = (await FormsTestData.BusinessAsync(app, "Documentos recibidos")).Client;
        using var platform = await OperatorAsync(app, PlatformPermissions.Settings.Manage);
        var defaults = await organization.GetFromJsonAsync<JsonElement>(Organization, Ct);
        Assert.Equal(10, defaults.GetProperty("pdfPages").GetInt32());
        Assert.Equal(90, defaults.GetProperty("discardedRetentionDays").GetInt32());
        Assert.Equal(3650, defaults.GetProperty("platformDiscardedRetentionDays").GetInt32());

        using var choice = await organization.PutAsJsonAsync(Organization, new { maxFileMiB = 12, pdfPages = 8, version = 0u }, Ct);
        Assert.Equal(HttpStatusCode.OK, choice.StatusCode);
        var version = (await choice.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("version").GetUInt32();

        using var lower = await platform.PutAsJsonAsync(Platform, new { maxFileMiB = 25, pdfPages = 5, version = 0u }, Ct);
        Assert.Equal(HttpStatusCode.OK, lower.StatusCode);
        using var excess = await organization.PutAsJsonAsync(
            Organization, new { maxFileMiB = 12, pdfPages = 6, version }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, excess.StatusCode);
        var problem = await excess.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(FormSettingsErrors.InvalidCode, problem.GetProperty("code").GetString());
        Assert.Contains("5", problem.GetProperty("errors").GetProperty("pdfPages")[0].GetString(), StringComparison.Ordinal);

        using var legacy = await organization.PutAsJsonAsync(Organization, new { maxFileMiB = 13, version }, Ct);
        Assert.Equal(HttpStatusCode.OK, legacy.StatusCode);
        var after = await organization.GetFromJsonAsync<JsonElement>(Organization, Ct);
        Assert.Equal(13, after.GetProperty("maxFileMiB").GetInt32());
        Assert.Equal(8, after.GetProperty("pdfPages").GetInt32());
        Assert.Equal(5, after.GetProperty("platformPdfPages").GetInt32());

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var changes = await db.SecurityEvents.Where(row => row.Type == SecurityEventType.PlatformSettingsChanged
            && row.Reason == "Forms platform settings changed").Select(row => row.Changes).SingleAsync(Ct);
        Assert.Contains("formsPdfPages", changes, StringComparison.Ordinal);
    }

    internal static async Task<HttpClient> OperatorAsync(WebApplicationFactory<Program> host, string permission)
    {
        var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        await PlatformOperators.GrantAsync(host.Services, account.UserId, [permission], Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        return client;
    }

    private static async Task<(int Choice, int Maximum, uint Version)> OrganizationSettings(HttpClient client)
    {
        var row = await client.GetFromJsonAsync<JsonElement>(Organization, Ct);
        return (row.GetProperty("maxFileMiB").GetInt32(), row.GetProperty("platformMaxFileMiB").GetInt32(), row.GetProperty("version").GetUInt32());
    }
}
