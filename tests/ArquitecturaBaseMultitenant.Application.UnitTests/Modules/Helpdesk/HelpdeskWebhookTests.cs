using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Organization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>Solo una señal firmada y dirigida a este sitio llega a la organización vinculada por el servidor.</summary>
public sealed class HelpdeskWebhookTests
{
    private const string Secret = "secret-for-tests-only";
    private static readonly DateTime Now = new(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly Guid organization = Guid.CreateVersion7();
    private readonly FakeUnitOfWork transaction = new();
    private readonly HelpdeskRequest request = HelpdeskRequest.CreateForIntegration(Guid.CreateVersion7(),
        HelpdeskRequestType.Problem, "Prueba", "Descripción", Now.AddDays(-1)).Value;
    private int signals;
    private int lookups;
    private bool entered;
    private TenantAvailability availability = TenantAvailability.Always;

    public HelpdeskWebhookTests()
    {
        Assert.True(request.LinkTicket("123", "SOP-7", Now.AddHours(-3)));
        Assert.True(request.ApplyStatus(HelpdeskRequestStatus.InProgress, Now.AddHours(-2)));
    }

    [Fact]
    public async Task Only_original_bytes_count_and_secret_and_algorithm_are_required()
    {
        var valid = Body();
        foreach (var signature in new[] { null, "", "sha256=00", Sign(valid).Replace("sha256=", "sha1=", StringComparison.Ordinal),
            Sign([.. valid, 32]), Sign(valid) + "00" })
        {
            var result = await SendAsync(valid, signature);
            Assert.Equal(HelpdeskRequestErrors.InvalidSignatureCode, result.Error.Code);
        }
        Assert.True((await SendAsync(valid, Sign(valid), "")).IsFailure);
        Assert.Equal(0, lookups);
    }

    [Fact]
    public async Task Repeated_signals_trigger_one_refresh_and_cannot_supply_a_new_status_or_organization()
    {
        var body = Body();
        var signature = Sign(body);
        for (var i = 0; i < 1000; i++)
            Assert.True((await SendAsync(body, signature)).IsSuccess);
        Assert.Equal(1, signals);
        Assert.Equal(Now, request.RefreshPendingSinceUtc);
        Assert.Equal(HelpdeskRequestStatus.InProgress, request.Status);
        Assert.False(entered);
    }

    [Fact]
    public async Task Discard_foreign_or_incomplete_signals_before_querying_the_directory()
    {
        foreach (var body in new[] { Body(site: "https://jira.example.test.attacker.invalid"), Body(project: "OTHER"),
            Body(label: "cliente-otra"), Body(issue: "321"), Body(timestamp: long.MaxValue), Body(timestamp: 0),
            Body(kind: "unknown"), "{}"u8.ToArray(), "{"u8.ToArray() })
            Assert.True((await SendAsync(body, Sign(body))).IsSuccess);
        Assert.Equal(0, lookups);
        Assert.Equal(0, transaction.Transactions);
    }

    [Fact]
    public async Task Only_a_matching_newer_signed_deletion_is_final()
    {
        foreach (var ignored in new[] { Body(kind: "jira:issue_deleted", key: "SOP-8"),
            Body(kind: "jira:issue_deleted", organizationId: Guid.CreateVersion7()),
            Body(kind: "jira:issue_deleted", requestId: Guid.CreateVersion7()),
            Body(kind: "jira:issue_deleted", extra: "cliente-otro"),
            Body(kind: "jira:issue_deleted", extra: $"pedido-{request.Id:N}"),
            Body(kind: "jira:issue_deleted", timestamp: new DateTimeOffset(Now.AddHours(-5)).ToUnixTimeMilliseconds()) })
            Assert.True((await SendAsync(ignored, Sign(ignored))).IsSuccess);
        Assert.Equal(0, signals);
        Assert.Equal(2, transaction.Transactions);
        var deletion = Body(kind: "jira:issue_deleted");
        Assert.True((await SendAsync(deletion, Sign(deletion))).IsSuccess);
        Assert.True((await SendAsync(deletion, Sign(deletion))).IsSuccess);
        Assert.Equal(1, signals);
        Assert.Equal(HelpdeskRequestStatus.Deleted, request.Status);
        Assert.Equal(Now, request.ClosedAtUtc);
        Assert.Null(request.RefreshPendingSinceUtc);
    }

    [Fact]
    public async Task Reject_an_oversize_body_even_when_the_signature_matches()
    {
        var body = new byte[5 * 1024 * 1024 + 1];
        var result = await SendAsync(body, Sign(body));
        Assert.Equal(HelpdeskRequestErrors.WebhookPayloadTooLargeCode, result.Error.Code);
        Assert.Equal(0, lookups);
    }

    [Fact]
    public async Task Maintenance_defers_the_signal_without_touching_the_request_and_allows_retry()
    {
        var body = Body();
        availability = new(TenantAvailabilityState.Maintenance, 0);
        var paused = await SendAsync(body, Sign(body));
        Assert.Equal(TenantErrors.MaintenanceCode, paused.Error.Code);
        Assert.Equal(0, signals);
        Assert.Null(request.RefreshPendingSinceUtc);
        availability = TenantAvailability.Always;
        Assert.True((await SendAsync(body, Sign(body))).IsSuccess);
        Assert.Equal(1, signals);
    }

    [Fact]
    public async Task A_transient_commit_failure_cannot_acknowledge_the_webhook()
    {
        transaction.CommitFailure = new TimeoutException();
        var body = Body();
        var result = await SendAsync(body, Sign(body));
        Assert.Equal("Http.ServiceUnavailable", result.Error.Code);
        Assert.Equal(1, transaction.Rollbacks);
        Assert.False(entered);
    }

    private async Task<Result> SendAsync(byte[] body, string? signature, string secret = Secret)
    {
        var reader = new HelpdeskWebhookReader(Options.Create(new HelpdeskOptions
        {
            Jira = new HelpdeskJiraOptions { BaseUrl = "https://jira.example.test", WebhookSecret = secret, ProjectKey = "SOP" },
            CustomerLabel = "cliente-prueba",
        }));
        var scopes = InterfaceStub.Of<ITenantScope>(new()
        {
            [nameof(ITenantScope.Enter)] = args =>
            {
                Assert.Equal(organization, args[0]);
                Assert.False(entered);
                entered = true;
                return new Scope(() => entered = false);
            },
        });
        var requests = InterfaceStub.Of<IHelpdeskSyncRepository>(new()
        {
            [nameof(IHelpdeskSyncRepository.FindLinkedRequestAsync)] = args =>
            {
                Assert.False(entered);
                Assert.Equal("123", args[0]);
                lookups++;
                return Task.FromResult<HelpdeskTicketLink?>(new(organization, request.Id));
            },
            [nameof(IHelpdeskSyncRepository.LockAsync)] = args =>
            {
                Assert.True(entered);
                Assert.Equal(request.Id, args[0]);
                return Task.FromResult<HelpdeskRequest?>(request);
            },
        });
        var writer = InterfaceStub.Of<IHelpdeskTurnWriter>(new()
        {
            [nameof(IHelpdeskTurnWriter.SendAsync)] = _ => { Assert.True(entered); signals++; return Task.CompletedTask; },
        });
        var notices = new HelpdeskLiveNoticeIssuer(InterfaceStub.Of<ILiveNoticeOutbox>(new()), InterfaceStub.Of<IMemberNoticeReader>(new()),
            new FakeTenantContext { TenantId = organization }, InterfaceStub.Of<IHelpdeskRequestReader>(new()));
        var access = InterfaceStub.Of<ITenantAvailability>(new()
        {
            [nameof(ITenantAvailability.GetAsync)] = args =>
            {
                Assert.Equal(organization, args[0]);
                Assert.False(entered);
                return Task.FromResult(availability);
            },
        });
        var service = new HelpdeskWebhookService(reader, requests, writer, notices, scopes, access, transaction,
            new FakeTimeProvider(new DateTimeOffset(Now)), NullLogger<HelpdeskWebhookService>.Instance);
        using var stream = new MemoryStream(body);
        return await service.ReceiveAsync(stream, signature, Ct);
    }

    private byte[] Body(string kind = "jira:issue_updated", string site = "https://jira.example.test",
        string issue = "123", string key = "SOP-7", string project = "SOP", string label = "cliente-prueba", long? timestamp = null,
        Guid? organizationId = null, Guid? requestId = null, string extra = "test")
    {
        var target = new HelpdeskTicketTarget(organizationId ?? organization, requestId ?? request.Id);
        return JsonSerializer.SerializeToUtf8Bytes(new
        {
            webhookEvent = kind,
            timestamp = timestamp ?? new DateTimeOffset(Now).ToUnixTimeMilliseconds(),
            tenantId = Guid.CreateVersion7(),
            issue = new
            {
                id = issue,
                key,
                self = site + "/rest/api/2/issue/123",
                fields = new { project = new { key = project }, labels = new[] { label, target.OrganizationLabel, target.RequestLabel, extra }, status = "Deleted" }
            },
        });
    }

    private static string Sign(byte[] body) => "sha256=" +
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), body));

    private sealed class Scope(Action exit) : IDisposable
    {
        public void Dispose() => exit();
    }
}
