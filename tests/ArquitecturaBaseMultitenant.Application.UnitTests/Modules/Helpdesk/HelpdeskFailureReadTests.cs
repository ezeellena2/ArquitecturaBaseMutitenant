using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>Separa los lectores de Sistema y simula cambios de acceso durante la consulta y de estado al vencer.</summary>
public sealed class HelpdeskFailureReadTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly HelpdeskAccessFixture member = new() { Granted = [Permissions.Helpdesk.ReadAll] };
    private readonly Reader reader = new();
    private Guid actor = Guid.CreateVersion7();
    private bool permitted = true;

    [Fact]
    public async Task Summary_uses_only_the_three_public_columns_and_never_reads_the_diagnosis()
    {
        var guard = Build();
        var before = await guard.SummaryAsync(reader.Id, true, Ct);
        reader.Diagnosis = new("SolamenteDiagnostico", 456, "TipoPrivado");
        var after = await guard.SummaryAsync(reader.Id, true, Ct);
        Assert.NotNull(before);
        Assert.Equal(before, after);
        Assert.NotNull(after);
        // Proyección en memoria del doble. La consulta paginada de PostgreSQL se prueba con el esquema.
        Assert.Equal(Export(before, "S-7"), Export(after, "S-7"));
        Assert.Equal(1, Export(after, "S-7").Count);
        Assert.Equal(Export(before, "SolamenteDiagnostico"), Export(after, "SolamenteDiagnostico"));
        Assert.Equal((0, "[]"), Export(after, "SolamenteDiagnostico"));
        Assert.Equal(0, reader.PlatformReads);
        Assert.Equal(member.TenantId, reader.Organization);
        var export = JsonSerializer.Serialize(new[] { after });
        Assert.DoesNotContain("SolamenteDiagnostico", export);
        Assert.DoesNotContain("TipoPrivado", export);
        Assert.Equal(3, JsonSerializer.SerializeToElement(after).EnumerateObject().Count());
        var detail = await guard.DiagnosisAsync(reader.Id, Ct);
        Assert.Equal(reader.Diagnosis, detail?.Diagnosis);
        Assert.Equal(1, reader.PlatformReads);
    }

    [Theory]
    [InlineData("period")]
    [InlineData("role")]
    [InlineData("module")]
    [InlineData("different")]
    [InlineData("global")]
    [InlineData("wrong-id")]
    public async Task A_summary_is_withheld_if_the_row_or_authority_changes(string loss)
    {
        var guard = Build();
        reader.DuringRead = () =>
        {
            switch (loss)
            {
                case "period": member.PeriodId = Guid.CreateVersion7(); break;
                case "role": member.Granted = []; break;
                case "module": member.Enabled = false; break;
                case "different": reader.Organization = Guid.CreateVersion7(); break;
                case "global": reader.Organization = null; break;
                case "wrong-id": reader.Id = Guid.CreateVersion7(); break;
            }
        };
        Assert.Null(await guard.SummaryAsync(reader.Id, true, Ct));
        Assert.Equal(1, reader.SummaryReads);
        Assert.Equal(0, reader.PlatformReads);
    }

    [Fact]
    public async Task No_lookup_for_mine_or_without_initial_authority()
    {
        var guard = Build();
        Assert.Null(await guard.SummaryAsync(reader.Id, false, Ct));
        member.Granted = [Permissions.Helpdesk.Request];
        Assert.Null(await guard.SummaryAsync(reader.Id, true, Ct));
        permitted = false;
        Assert.Null(await guard.DiagnosisAsync(reader.Id, Ct));
        Assert.Equal((0, 0), (reader.SummaryReads, reader.PlatformReads));
    }

    [Theory]
    [InlineData("actor")]
    [InlineData("permission")]
    [InlineData("id")]
    public async Task The_diagnosis_is_private_even_if_the_operator_loses_access_after_the_lookup(string loss)
    {
        reader.DuringRead = () =>
        {
            if (loss == "actor") actor = Guid.CreateVersion7();
            if (loss == "permission") permitted = false;
            if (loss == "id") reader.Id = Guid.CreateVersion7();
        };
        Assert.Null(await Build().DiagnosisAsync(reader.Id, Ct));
        Assert.Equal(1, reader.PlatformReads);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Retention_rechecks_scope_and_activity_even_at_the_exact_cutoff(bool global)
    {
        var key = new HelpdeskFailureKey(global ? null : member.TenantId, "one");
        var window = HelpdeskRetentionWindow.From(null, reader.Utc, true);
        var row = new HelpdeskFailureRetentionRow(key, window.ClosedBeforeUtc, window.ClosedBeforeUtc, true, false);
        Assert.True(HelpdeskFailureRetentionPolicy.Due(key, row, window));
        Assert.False(HelpdeskFailureRetentionPolicy.Due(key, row with { Pending = true }, window));
        Assert.False(HelpdeskFailureRetentionPolicy.Due(key, row with { ClosedAtUtc = null }, window));
        Assert.False(HelpdeskFailureRetentionPolicy.Due(key, row, window with { Reconciled = false }));
        Assert.True(HelpdeskFailureRetentionPolicy.Due(key, row with { Linked = false }, window with { Reconciled = false }));
        var old = row with { Pending = true, LastChangedAtUtc = window.InactiveBeforeUtc, ClosedAtUtc = null };
        Assert.True(HelpdeskFailureRetentionPolicy.Due(key, old, window));
        Assert.False(HelpdeskFailureRetentionPolicy.Due(key, old with { LastChangedAtUtc = reader.Utc }, window));
        Assert.False(HelpdeskFailureRetentionPolicy.Due(key with { OrganizationId = Guid.CreateVersion7() }, old, window));
        Assert.False(HelpdeskFailureRetentionPolicy.Due(key with { Fingerprint = "another" }, old, window));
    }

    private static (int Count, string Json) Export(HelpdeskFailureSummary summary, string search)
    {
        var visible = new[] { summary }.Where(row => row.Reference.Contains(search, StringComparison.Ordinal)).ToArray();
        return (visible.Length, JsonSerializer.Serialize(visible));
    }

    private HelpdeskFailureReadGuard Build()
    {
        var current = InterfaceStub.Of<ICurrentUser>(new()
        {
            ["get_Access"] = _ => Access.Platform,
            ["get_UserId"] = _ => actor,
            ["get_IntegrationCredentialId"] = _ => null,
        });
        var permissions = InterfaceStub.Of<IPlatformPermissionService>(new()
        {
            [nameof(IPlatformPermissionService.HasPermissionAsync)] = args =>
            {
                Assert.Equal(actor, args[0]);
                Assert.Equal(PlatformPermissions.Helpdesk.Read, args[1]);
                return Task.FromResult(permitted);
            },
        });
        return new(reader, member.Guard, new(current, permissions, new(true, false)));
    }

    private sealed class Reader : IHelpdeskFailureReader
    {
        internal DateTime Utc { get; } = new FakeTimeProvider().GetUtcNow().UtcDateTime;
        internal Guid Id { get; set; } = Guid.CreateVersion7();
        internal Guid? Organization { get; set; }
        internal int SummaryReads { get; private set; }
        internal int PlatformReads { get; private set; }
        internal Action? DuringRead { get; set; }
        internal HelpdeskFailureDiagnosis Diagnosis { get; set; } = new("source", 42, null);

        public Task<HelpdeskFailureRequestRow?> FindSummaryAsync(Guid organizationId, Guid requestId, CancellationToken ct)
        {
            SummaryReads++;
            Organization = organizationId;
            DuringRead?.Invoke();
            return Task.FromResult<HelpdeskFailureRequestRow?>(
                new(Id, new(Organization, "S-7", Utc, HelpdeskRequestStatus.Received)));
        }

        public Task<PlatformHelpdeskIncidentsResponse> ListAsync(PlatformHelpdeskIncidentsQuery query, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<HelpdeskFailureRow?> FindIncidentAsync(Guid id, CancellationToken ct)
        {
            PlatformReads++;
            DuringRead?.Invoke();
            return Task.FromResult<HelpdeskFailureRow?>(new(
                new(Id, null, null, "S-7", Utc, HelpdeskRequestStatus.Received, 1), Diagnosis));
        }
    }
}
