using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>Datos ficticios de dos organizaciones. La entrega relee el permiso después de abrir el archivo en memoria.</summary>
public sealed class FormModuleDataPolicyTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly ModuleDataCycle _cycle = new(Guid.NewGuid(), "forms", Guid.NewGuid());
    private readonly ModuleDataExportGuard _guard;
    private readonly FakeTenantContext _tenant = new() { TenantKind = TenantKind.Business };
    private readonly ModuleDataExport _file;
    private readonly ModuleDataExportAccess _access;

    public FormModuleDataPolicyTests()
    {
        _file = new(_cycle, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        _tenant.TenantId = _cycle.TenantId;
        _guard = new(new FormModuleDataPolicy(), _tenant, InterfaceStub.Of<ICurrentUser>(new()
        {
            ["get_UserId"] = _ => _file.UserId,
            ["get_Access"] = _ => Access.Business,
            ["get_IntegrationCredentialId"] = _ => null,
        }));
        _access = new(_file, _file.UserId, _file.PeriodId, new HashSet<string>
            { Permissions.Modules.Manage, Permissions.Forms.RecordsRead, Permissions.Forms.RecordsExport }, true, true);
    }

    [Theory]
    [InlineData("web", FormRespondentKind.Member)]
    [InlineData("whatsapp", FormRespondentKind.Member)]
    [InlineData("web", FormRespondentKind.Contact)]
    [InlineData("whatsapp", FormRespondentKind.Contact)]
    public void Ownership_is_by_form_not_capture_channel_or_customer(string channel, FormRespondentKind kind)
    {
        var group = new FormModuleDataGroup(_cycle.TenantId, Guid.NewGuid(), channel, kind,
            kind == FormRespondentKind.Contact ? Guid.NewGuid() : null, [Guid.NewGuid()], [Guid.NewGuid()], [Guid.NewGuid()],
            new(false, false, false, true));
        var selection = Assert.IsType<FormModuleDataGroup>(FormModuleDataPolicy.Select(_cycle, group));
        Assert.Equal(group.RecordId, selection.RecordId);
        Assert.Equal(group.ContactId, selection.ContactId);
        Assert.Equal(group.FileIds, selection.FileIds);
        Assert.Equal(group.HistoryIds, selection.HistoryIds);
        Assert.Equal(group.ApprovalIds, selection.ApprovalIds);
        Assert.True(FormModuleDataPolicy.CanPurge(_cycle, group));
        Assert.False(FormModuleDataPolicy.CanPurge(_cycle with { Key = "whatsapp" }, group));
        Assert.Null(FormModuleDataPolicy.Select(_cycle with { TenantId = Guid.NewGuid() }, group));
        Assert.Null(FormModuleDataPolicy.Select(_cycle, group with { ApprovalIds = [Guid.Empty] }));
        foreach (var keep in new[] { group.References with { Fiscal = true }, group.References with { Mandatory = true },
            group.References with { InUse = true }, group.References with { Complete = false } })
            Assert.False(FormModuleDataPolicy.CanPurge(_cycle, group with { References = keep }));
    }

    [Theory]
    [InlineData("context")]
    [InlineData("organization")]
    [InlineData("person")]
    [InlineData("period")]
    [InlineData("cycle")]
    [InlineData("file")]
    [InlineData("scope")]
    [InlineData("reactivated")]
    [InlineData("read")]
    [InlineData("export")]
    [InlineData("manage")]
    [InlineData("inactive")]
    public async Task Revocation_or_replacement_during_open_disposes_the_stream_and_denies_the_file(string reason)
    {
        ModuleDataExportAccess? revoked = reason switch
        {
            "organization" => _access with { Current = _file with { Cycle = _cycle with { TenantId = Guid.NewGuid() } } },
            "person" => _access with { UserId = Guid.NewGuid() },
            "period" => _access with { PeriodId = Guid.NewGuid() },
            "cycle" => _access with { Current = _file with { Cycle = _cycle with { CycleId = Guid.NewGuid() } } },
            "file" => _access with { Current = _file with { StoredFileId = Guid.NewGuid() } },
            "reactivated" => _access with { Retained = false },
            "scope" => _access with { HasFullScope = false },
            "read" => Without(Permissions.Forms.RecordsRead),
            "export" => Without(Permissions.Forms.RecordsExport),
            "manage" => Without(Permissions.Modules.Manage),
            _ => null,
        };
        Assert.False(_guard.Allows(_file, revoked));
        ModuleDataExportAccess? current = _access;
        using var stream = new MemoryStream([1, 2, 3]);
        var result = await _guard.OpenAsync(_file, _ => Task.FromResult<ModuleDataExportAccess?>(current), (id, _) =>
        {
            Assert.Equal(_file.StoredFileId, id);
            if (reason == "context") _tenant.TenantId = Guid.NewGuid();
            else current = revoked;
            return Task.FromResult<Stream?>(stream);
        }, Ct);
        Assert.Null(result);
        Assert.False(stream.CanRead);

        ModuleDataExportAccess Without(string permission) =>
            _access with { Permissions = _access.Permissions.Where(key => key != permission).ToHashSet() };
    }

    [Fact]
    public async Task Another_user_never_opens_storage_and_cancellation_after_open_closes_it()
    {
        var other = _access with { UserId = Guid.NewGuid() };
        Assert.Null(await _guard.OpenAsync(_file, _ => Task.FromResult<ModuleDataExportAccess?>(other),
            (_, _) => throw new InvalidOperationException(), Ct));
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        using var stream = new MemoryStream();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _guard.OpenAsync(_file,
            _ => Task.FromResult<ModuleDataExportAccess?>(_access), (_, _) =>
            {
                cancellation.Cancel();
                return Task.FromResult<Stream?>(stream);
            }, cancellation.Token));
        Assert.False(stream.CanRead);
    }

    [Fact]
    public async Task Only_the_authorized_requester_can_receive_the_current_file()
    {
        var reads = 0;
        using var stream = new MemoryStream([7]);
        var result = await _guard.OpenAsync(_file, _ =>
        {
            reads++;
            return Task.FromResult<ModuleDataExportAccess?>(_access);
        }, (_, _) => Task.FromResult<Stream?>(stream), Ct);
        Assert.Same(stream, result);
        Assert.Equal(2, reads);
        Assert.True(stream.CanRead);
    }
}
