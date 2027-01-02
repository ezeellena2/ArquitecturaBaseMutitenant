using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Services.Notifications;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Identity;

/// <summary>La consulta de la campana aísla los errores SQL tanto por HTTP como en el turno de solo lectura.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class NoticeReadTests(ApiFactory factory)
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task A_failed_query_keeps_the_other_sources_without_marking_read(int broken)
    {
        var ct = TestContext.Current.CancellationToken;
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<INotificationSource>();
            foreach (var index in Enumerable.Range(0, 3))
                services.AddScoped<INotificationSource>(provider =>
                    new Probe(provider.GetRequiredService<ApplicationDbContext>(), index, index == broken));
        }));
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var person = await AccountJourney.RegisterAsync(host, client, ct);
        await AccountJourney.AuthorizeAsync(client, "consumer", ct);
        var bell = await client.GetFromJsonAsync<NotificationListResponse>("/api/notifications", ct);
        Assert.NotNull(bell);
        Assert.Single(bell.Missing);
        Assert.Equal(2, bell.Unread);

        using var chat = host.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddScoped<ICurrentUser>(_ => new User(person.UserId))));
        await using var scope = chat.Services.CreateAsyncScope();
        var readOnly = scope.ServiceProvider.GetRequiredService<ICapabilityReadOnlyScope>();
        var result = await readOnly.RunAsync<IEnumerable<IReadCapabilitySource>, NotificationListResponse>(async (sources, token) =>
        {
            var source = sources.Single(item => item.Capabilities.Any(read => read.Key == "my_notices"));
            var capability = Assert.Single(source.Capabilities, item => item.Key == "my_notices");
            Assert.False(capability.Exposure.Allows(CapabilityChannel.Mcp, Access.Business));
            var answer = await source.ExecuteAsync(capability, new CapabilityArguments(JsonSerializer.SerializeToElement(new { })), token);
            Assert.True(answer.IsSuccess);
            Assert.NotNull(answer.Value.AssistantProjection);
            return Assert.IsType<CapabilityValue<NotificationListResponse>>(answer.Value).Value;
        }, ct);
        Assert.Equal(bell.Items.Select(item => item.Id), result.Items.Select(item => item.Id));
        Assert.Single(result.Missing);
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.False(await database.NotificationReads.AnyAsync(row => row.UserId == person.UserId, ct));
    }

    [Fact]
    public async Task Rechecking_a_notice_never_substitutes_a_different_source_key_or_version()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var scope = factory.Services.CreateAsyncScope();
        var source = scope.ServiceProvider.GetServices<IReadCapabilitySource>().OfType<NoticeReadSource>().Single();
        var read = Assert.Single(source.Capabilities, capability => capability.Key == "my_notices");
        var arguments = new CapabilityArguments(JsonSerializer.SerializeToElement(new { }));
        foreach (var requested in new[] { read, read with { Version = read.Version + 1 }, read with { Key = "other" } })
        {
            var check = CapabilityReadCheck.For<NoticeReadSource>(requested, arguments, _ => true);
            var result = await check.ReloadAsync([source, new Substitute(requested)], arguments, ct);
            Assert.Equal(CapabilityErrors.NotAvailable, result.Error);
            var replaced = await check.ReloadAsync([new Substitute(requested)], arguments, ct);
            Assert.Equal(CapabilityErrors.NotAvailable, replaced.Error);
        }
    }

    private sealed class Substitute(ReadCapability read) : IReadCapabilitySource
    {
        public IReadOnlyList<ReadCapability> Capabilities { get; } = [read];
        public System.Resources.ResourceManager Texts => throw new InvalidOperationException();

        public Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments,
            CancellationToken cancellationToken) => throw new InvalidOperationException("Se usó otra fuente");
    }

    private sealed class User(Guid id) : ICurrentUser
    {
        public Guid? UserId => id;
        public Access? Access => Domain.Users.Access.Consumer;
    }

    private sealed class Probe(ApplicationDbContext database, int index, bool broken) : INotificationSource
    {
        public async Task<IReadOnlyList<NotificationItem>> ListAsync(NotificationContext context, CancellationToken cancellationToken)
        {
            var denominator = broken ? 0 : 1;
            await database.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 / {denominator}", cancellationToken);
            return [new NotificationItem($"probe:{index}", "probe", new Dictionary<string, string>(), DateTime.UnixEpoch, "/", false)];
        }
    }
}
