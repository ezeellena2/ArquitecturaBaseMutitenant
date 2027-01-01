using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>El resumen de Sistema solo entrega los tres datos visibles tras comprobar de nuevo quién lee.</summary>
public sealed class HelpdeskFailureSummaryPolicyTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly HelpdeskAccessFixture _access = new() { Granted = [Permissions.Helpdesk.ReadAll] };

    [Fact]
    public async Task All_requests_returns_only_reference_occurrence_and_status()
    {
        var guard = _access.Guard;
        var initial = (await guard.CheckReadAsync(true, false, Ct)).Value;
        var policy = new HelpdeskFailureSummaryPolicy(guard);
        var row = Row();
        var summary = await policy.ProjectAsync(initial, true, row, Ct);
        Assert.NotNull(summary);
        Assert.Equal(row.Reference, summary.Reference);
        Assert.Equal(row.OccurredAtUtc, summary.OccurredAtUtc);
        Assert.Equal(row.Status, summary.Status);
        var fields = JsonSerializer.SerializeToElement(summary, JsonSerializerOptions.Web);
        Assert.Equal(["occurredAtUtc", "reference", "status"],
            fields.EnumerateObject().Select(x => x.Name).Order(StringComparer.Ordinal));
        Assert.EndsWith("Z", fields.GetProperty("occurredAtUtc").GetString());
    }

    [Theory]
    [InlineData("permission")]
    [InlineData("membership")]
    [InlineData("period")]
    [InlineData("module")]
    [InlineData("credential")]
    public async Task Losing_access_between_read_and_projection_removes_the_whole_summary(string loss)
    {
        var guard = _access.Guard;
        var initial = (await guard.CheckReadAsync(true, false, Ct)).Value;
        var policy = new HelpdeskFailureSummaryPolicy(guard);
        var row = Row();
        switch (loss)
        {
            case "permission": _access.Granted = [Permissions.Helpdesk.Request]; break;
            case "membership": _access.Membership = MemberStatus.Inactive; break;
            case "period": _access.PeriodId = Guid.CreateVersion7(); break;
            case "module": _access.Enabled = false; break;
            case "credential": _access.CredentialId = Guid.CreateVersion7(); break;
        }
        Assert.Null(await policy.ProjectAsync(initial, true, row, Ct));
    }

    [Fact]
    public async Task Own_global_deleted_and_other_organization_rows_are_never_projected()
    {
        var guard = _access.Guard;
        var initial = (await guard.CheckReadAsync(true, false, Ct)).Value;
        var policy = new HelpdeskFailureSummaryPolicy(guard);
        var row = Row();
        Assert.Null(await policy.ProjectAsync(initial, false, row, Ct));
        Assert.Null(await policy.ProjectAsync(initial with { CanReadAll = false }, true, row, Ct));
        Assert.Null(await policy.ProjectAsync(initial, true, row with { OrganizationId = null }, Ct));
        Assert.Null(await policy.ProjectAsync(initial, true, row with { OrganizationId = Guid.CreateVersion7() }, Ct));
        Assert.Null(await policy.ProjectAsync(initial, true, row with { Status = HelpdeskRequestStatus.Deleted }, Ct));
        Assert.Null(await policy.ProjectAsync(initial, true, row with { OccurredAtUtc = default }, Ct));
    }

    private HelpdeskFailureSummaryRow Row() =>
        new(_access.TenantId, "F-8K2", new DateTime(2026, 12, 16, 14, 2, 0, DateTimeKind.Utc), HelpdeskRequestStatus.Received);
}
