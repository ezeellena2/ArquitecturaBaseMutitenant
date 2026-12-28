using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Services.Legal;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Legal;

/// <summary>La exportación recorre todas las fuentes y separa los datos propios de las pruebas internas y de las otras cuentas.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class AccountDataExportSourceTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void All_compiled_sources_are_registered_once_even_when_the_feature_is_disabled()
    {
        using var scope = factory.Services.CreateScope();
        var sources = scope.ServiceProvider.GetServices<IAccountDataExportSource>();
        var declared = typeof(ApplicationDbContext).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && typeof(IAccountDataExportSource).IsAssignableFrom(type));
        Assert.NotEmpty(declared);
        Assert.Equal(declared.Select(type => type.FullName).Order(StringComparer.Ordinal),
            sources.Select(source => source.GetType().FullName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task All_sources_share_unique_root_names_with_the_export_header()
    {
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var clock = services.GetRequiredService<TimeProvider>();
        var claim = new DataExportClaim(Guid.NewGuid(), owner.UserId, clock.GetUtcNow().UtcDateTime);
        Assert.Empty(await DuplicateRootNamesAsync(services.GetRequiredService<DataExportWriter>(), claim));

        var sources = services.GetServices<IAccountDataExportSource>().Append(new ConflictingSource());
        var duplicates = await DuplicateRootNamesAsync(new DataExportWriter(sources, clock), claim);
        Assert.Equal(["account", "generatedAtUtc", "requestedAtUtc", "schemaVersion"], duplicates);
    }

    private static async Task<string[]> DuplicateRootNamesAsync(DataExportWriter export, DataExportClaim claim)
    {
        using var stream = new MemoryStream();
        await using var writer = new Utf8JsonWriter(stream);
        await export.WriteAsync(claim, writer, Ct);
        await writer.FlushAsync(Ct);
        using var document = JsonDocument.Parse(stream.ToArray());
        return document.RootElement.EnumerateObject()
            .GroupBy(property => property.Name, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key).Order(StringComparer.Ordinal).ToArray();
    }

    private sealed class ConflictingSource : IAccountDataExportSource
    {
        public Task WriteAsync(Guid userId, Utf8JsonWriter writer, CancellationToken ct)
        {
            writer.WriteNull("account");
            writer.WriteNull("schemaVersion");
            writer.WriteNull("requestedAtUtc");
            writer.WriteNull("generatedAtUtc");
            return writer.FlushAsync(ct);
        }
    }

    [Fact]
    public async Task A_business_only_account_has_no_personal_space_created_by_export()
    {
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        var business = await OrganizationJourney.StageAsync(factory, owner, "Oficina", Ct);
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        Guid member = default;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            member = (await services.GetRequiredService<IUserRepository>().CreateAsync(
                "Solo empresa", "es-AR", "America/Argentina/Buenos_Aires", token)).Id;
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        await OrganizationJourney.AddActiveMemberAsync(factory, business, member, Ct);

        var export = await AccountDataExportFixture.ReadAsync(factory, member, Ct);
        Assert.Equal(JsonValueKind.Null, export.GetProperty("personal").ValueKind);
        Assert.Equal("Oficina", Assert.Single(export.GetProperty("organizations").EnumerateArray()).GetProperty("name").GetString());
        Assert.Single(await services.GetRequiredService<IUserTenantAccessReader>().ListForUserAsync(member, Ct));
    }

    [Fact]
    public async Task Account_includes_all_retained_logins_and_only_its_own_contacts_memberships_and_preferences()
    {
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var otherClient = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        var other = await AccountJourney.RegisterAsync(factory, otherClient, Ct);
        await OrganizationJourney.StageAsync(factory, owner, "Taller propio", Ct);
        await OrganizationJourney.StageAsync(factory, other, "Taller ajeno", Ct);
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var db = services.GetRequiredService<ApplicationDbContext>();
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            for (var n = 0; n < 110; n++)
                db.Add(LoginAudit.Success(owner.UserId, LoginAuditMethod.Google, nowUtc));
            db.Add(LoginAudit.Success(other.UserId, LoginAuditMethod.Google, nowUtc));
            db.Add(LoginMethod.CreateGoogle(owner.UserId, "private-provider-subject"));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);

        var export = await AccountDataExportFixture.ReadAsync(factory, owner.UserId, Ct);
        var account = export.GetProperty("account");
        Assert.Contains(owner.Email.Value, account.GetProperty("contacts").ToString());
        Assert.DoesNotContain(other.Email.Value, export.ToString());
        Assert.DoesNotContain("private-provider-subject", export.ToString());
        var logins = account.GetProperty("logins").EnumerateArray().Where(row => row.GetProperty("method").GetString() == "Google").ToArray();
        Assert.Equal(110, logins.Length);
        Assert.All(logins, row => Assert.EndsWith("Z", row.GetProperty("occurredAtUtc").GetString()));
        Assert.NotEmpty(account.GetProperty("legalAcceptances").EnumerateArray());
        Assert.DoesNotContain("ipAddress", account.ToString());
        Assert.DoesNotContain("userAgent", account.ToString());
        Assert.Equal("es-AR", export.GetProperty("personal").GetProperty("defaultCulture").GetString());
        var organization = Assert.Single(export.GetProperty("organizations").EnumerateArray());
        Assert.Equal("Taller propio", organization.GetProperty("name").GetString());
        Assert.False(string.IsNullOrWhiteSpace(organization.GetProperty("notice").GetString()));
    }
}
