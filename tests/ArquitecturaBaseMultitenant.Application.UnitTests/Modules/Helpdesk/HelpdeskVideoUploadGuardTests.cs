using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Common;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>Los permisos de las partes se vuelven a obtener en el servidor. Una carga no vuelve a autorizar al usuario.</summary>
public sealed class HelpdeskVideoUploadGuardTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly HelpdeskAccessFixture actor = new();
    private readonly FakeTimeProvider clock = new();
    private HelpdeskVideoLimits limits = new(20, TimeSpan.FromMinutes(5), 10, TimeSpan.FromMinutes(1));
    private FileUploadGrant grant;
    private Action? during;
    private int entries;

    public HelpdeskVideoUploadGuardTests()
    {
        grant = new(Guid.CreateVersion7(), new(actor.TenantId, actor.UserId, actor.PeriodId, HelpdeskVideoUseContributor.Use),
            10, FileMediaTypes.VideoMp4, clock.GetUtcNow().UtcDateTime.AddMinutes(1));
    }

    [Theory]
    [InlineData("active")]
    [InlineData("disabled")]
    [InlineData("completed")]
    [InlineData("period")]
    [InlineData("duration")]
    [InlineData("expired")]
    public async Task Both_ports_observe_the_current_reservation_and_limits(string change)
    {
        var guard = Guard();
        var id = grant.GrantId;
        var original = grant;
        var originalLimits = limits;
        var period = actor.PeriodId;
        during = () =>
        {
            switch (change)
            {
                case "disabled": actor.Enabled = false; break;
                case "completed": grant = grant with { CompletedFileId = Guid.CreateVersion7() }; break;
                case "period": actor.PeriodId = Guid.CreateVersion7(); break;
                case "duration": limits = limits with { MaxDuration = TimeSpan.FromMinutes(1) }; break;
                case "expired": clock.Advance(TimeSpan.FromMinutes(1)); break;
            }
        };
        await using var input = new MemoryStream();
        Assert.Equal(change == "active", await guard.StageAsync(id, 0, input, Ct) is not null);
        actor.Enabled = true;
        actor.PeriodId = period;
        limits = originalLimits;
        grant = original with { ExpiresAtUtc = clock.GetUtcNow().UtcDateTime.AddMinutes(1) };
        Assert.Equal(change == "active", await guard.PrepareAsync(id, Ct) is not null);
        Assert.Equal(2, entries);
    }

    [Fact]
    public async Task An_unknown_id_another_organization_and_a_lower_size_limit_do_not_open_any_file()
    {
        var guard = Guard();
        Assert.Null(await guard.PrepareAsync(Guid.CreateVersion7(), Ct));
        limits = limits with { MaxBytes = 9 };
        Assert.Null(await guard.PrepareAsync(grant.GrantId, Ct));
        limits = limits with { MaxBytes = 20 };
        grant = grant with { Owner = grant.Owner with { TenantId = Guid.CreateVersion7() } };
        await using var input = new MemoryStream();
        Assert.Null(await guard.StageAsync(grant.GrantId, 0, input, Ct));
        Assert.Equal(0, entries);
    }

    [Fact]
    public async Task A_changed_block_or_configuration_cannot_be_committed_as_the_prepared_version()
    {
        var prepared = await Guard().PrepareAsync(grant.GrantId, Ct);
        Assert.NotNull(prepared);
        FileUploadBlock[] parts = [new(grant.GrantId, 0, 10, "private")];
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        Assert.True(prepared.Matches(grant, limits, parts, nowUtc));
        Assert.False(prepared.Matches(grant, limits, parts, grant.ExpiresAtUtc));
        Assert.False(prepared.Matches(grant with { CompletedFileId = Guid.CreateVersion7() }, limits, parts, nowUtc));
        Assert.False(prepared.Matches(grant, limits with { MaxDuration = TimeSpan.FromSeconds(1) }, parts, nowUtc));
        Assert.False(prepared.Matches(grant, limits, [parts[0] with { StorageKey = "other" }], nowUtc));
    }

    private HelpdeskVideoUploadGuard Guard()
    {
        var repository = InterfaceStub.Of<IHelpdeskVideoRepository>(new()
        {
            [nameof(IHelpdeskVideoRepository.LimitsAsync)] = _ => Task.FromResult(limits),
            [nameof(IHelpdeskVideoRepository.FindAsync)] = args =>
            {
                Assert.False(Assert.IsType<bool>(args[1]));
                return Task.FromResult(grant);
            },
            [nameof(IHelpdeskVideoRepository.BlocksAsync)] = _ =>
                Task.FromResult<IReadOnlyList<FileUploadBlock>>([new(grant.GrantId, 0, 10, "private")]),
        });
        async Task<bool> StillAllowedAsync(object? callback)
        {
            entries++;
            var current = Assert.IsType<Func<CancellationToken, Task<FileUploadGrant?>>>(callback);
            Assert.NotNull(await current(Ct));
            during?.Invoke();
            return await current(Ct) is not null;
        }
        async Task<FileUploadBlock?> StageAsync(object? callback) =>
            await StillAllowedAsync(callback) ? new(grant.GrantId, 0, 10, "private") : null;
        async Task<VerifiedFile?> PrepareAsync(object? callback) =>
            await StillAllowedAsync(callback) ? new(grant.Owner.Use, "private", null, "video.mp4", grant.MediaType,
                10, "hash", null, null, actor.TenantId) : null;
        var grants = InterfaceStub.Of<IFileUploadGrants>(new()
        {
            [nameof(IFileUploadGrants.StageAsync)] = args => StageAsync(args[3]),
        });
        var assembler = InterfaceStub.Of<IVideoAssembler>(new()
        {
            [nameof(IVideoAssembler.PrepareAsync)] = args => PrepareAsync(args[1]),
        });
        return new(actor.Guard, repository, grants, assembler, clock);
    }
}
