using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>La API recibe el cuerpo original sin reenviar datos a Jira ni procesar el estado del mensaje.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskWebhookHttpTests(ApiFactory factory)
{
    private const string Secret = "helpdesk-tests-only-webhook";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Installed_webhook_verifies_exact_bytes_and_rejects_oversized_payloads()
    {
        using var installed = HelpdeskTestHost.Installed(factory);
        using var host = installed.WithWebHostBuilder(builder => builder.UseSetting("Helpdesk:Jira:WebhookSecret", Secret));
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var body = """{"webhookEvent":"jira:issue_updated","issue":{"id":"777"}}"""u8.ToArray();
        var signature = Sign(body);
        await ExpectAsync(client, body, null, HttpStatusCode.Unauthorized);
        await ExpectAsync(client, [.. body, 32], signature, HttpStatusCode.Unauthorized);
        await ExpectAsync(client, new byte[IHelpdeskWebhookReader.MaximumBytes + 1], signature, HttpStatusCode.RequestEntityTooLarge);
        await ExpectAsync(client, body, signature, HttpStatusCode.NoContent);
        using var unconfigured = installed.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await ExpectAsync(unconfigured, body, signature, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_verified_signal_requires_a_matching_central_link_and_is_idempotent_across_copies()
    {
        using var installed = HelpdeskTestHost.Installed(factory);
        using var host = installed.WithWebHostBuilder(builder => builder.UseSetting("Helpdesk:Jira:WebhookSecret", Secret));
        using var owner = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(host, owner, Ct);
        var organization = await HelpdeskRequestPersistenceTests.EnableAsync(host, owner, account, "Señales");
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(organization, TenantKind.Business);
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        var jiraId = BitConverter.ToUInt64(Guid.NewGuid().ToByteArray()).ToString(CultureInfo.InvariantCulture);
        var row = HelpdeskRequest.CreateForIntegration(Guid.CreateVersion7(), HelpdeskRequestType.Problem,
            "Pedido con señal", "Descripción", now.UtcDateTime.AddDays(-1)).Value;
        Assert.True(row.LinkTicket(jiraId, "SOP-32", now.UtcDateTime.AddHours(-3)));
        Assert.True(row.ApplyStatus(HelpdeskRequestStatus.InProgress, now.UtcDateTime.AddHours(-2)));
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<IHelpdeskRequestRepository>().Add(row, null);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
        var inbox = services.GetRequiredService<IHelpdeskInboxRepository>();
        using var other = host.WithWebHostBuilder(_ => { });
        using var first = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var second = other.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

        var target = new HelpdeskTicketTarget(organization, row.Id);
        var notice = Body(target);
        await ExpectAsync(first, notice, Sign(notice), HttpStatusCode.NoContent);
        Assert.Null((await inbox.ReadRequestAsync(row.Id, Ct))!.RefreshPendingSinceUtc);
        Assert.True((await services.GetRequiredService<IHelpdeskInboxService>().PublishAsync(row.Id, Ct)).IsSuccess);
        var foreign = Body(new(Guid.CreateVersion7(), row.Id));
        await ExpectAsync(second, foreign, Sign(foreign), HttpStatusCode.NoContent);
        Assert.Null((await inbox.ReadRequestAsync(row.Id, Ct))!.RefreshPendingSinceUtc);
        await Task.WhenAll(ExpectAsync(first, notice, Sign(notice), HttpStatusCode.NoContent),
            ExpectAsync(second, notice, Sign(notice), HttpStatusCode.NoContent));
        var persisted = await inbox.ReadRequestAsync(row.Id, Ct);
        Assert.NotNull(persisted);
        Assert.NotNull(persisted.RefreshPendingSinceUtc);
        Assert.Equal(row.Revision + 1, persisted.Revision);
        Assert.Equal(HelpdeskRequestStatus.InProgress, persisted.Status);

        byte[] Body(HelpdeskTicketTarget destination) => JsonSerializer.SerializeToUtf8Bytes(new
        {
            webhookEvent = "jira:issue_updated",
            timestamp = now.AddMinutes(-10).ToUnixTimeMilliseconds(),
            issue = new
            {
                id = jiraId,
                key = "SOP-32",
                self = "https://soporte.example.test/rest/api/3/issue/" + jiraId,
                fields = new
                {
                    project = new { key = "SOP" },
                    labels = new[] { "cliente-prueba", destination.OrganizationLabel, destination.RequestLabel }
                },
            },
        });
    }

    private static string Sign(byte[] body) =>
        "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), body));

    private static async Task ExpectAsync(HttpClient client, byte[] body, string? signature, HttpStatusCode expected)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/webhooks/helpdesk/jira") { Content = new ByteArrayContent(body) };
        request.Content.Headers.ContentType = new("application/json");
        if (signature is not null) request.Headers.Add("X-Hub-Signature", signature);
        using var response = await client.SendAsync(request, Ct);
        Assert.Equal(expected, response.StatusCode);
    }
}
