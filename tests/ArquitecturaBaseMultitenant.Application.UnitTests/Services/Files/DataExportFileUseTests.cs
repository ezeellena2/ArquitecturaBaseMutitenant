using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Application.Services.Legal;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Legal;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Files;

/// <summary>El vínculo de descarga pertenece a una cuenta y deja de servir aunque el archivo todavía exista.</summary>
public sealed class DataExportFileUseTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(Access.Consumer)]
    [InlineData(Access.Business)]
    public async Task Suspension_during_open_closes_the_stream_before_delivery(Access access)
    {
        var clock = new FakeTimeProvider();
        var now = clock.GetUtcNow().UtcDateTime;
        var export = DataExport.Request(Guid.NewGuid(), "confirmed", now);
        var target = new StoredFileReadTarget(Guid.NewGuid(), export.Id);
        Assert.True(export.TryStart());
        Assert.True(export.TryComplete(target.FileId, now));
        var tenant = Scope(access);
        var session = new Session(export.UserId, access, tenant);
        var policy = new DataExportFileUseContributor(new Viewer(export.UserId, access), tenant, session, Repository(export), clock);
        var reader = InterfaceStub.Of<IStoredFileReader>(new()
        {
            [nameof(IStoredFileReader.FindActiveAsync)] = _ =>
                Task.FromResult<StoredFileReadRow?>(new("data", null, "application/json", "mis-datos.json")),
        });
        await using var content = new MemoryStream("{}"u8.ToArray());
        var store = InterfaceStub.Of<IFileStore>(new()
        {
            [nameof(IFileStore.OpenReadAsync)] = _ =>
            {
                session.Status = UserStatus.Suspended;
                return Task.FromResult<Stream?>(content);
            },
        });
        var files = new StoredFileService(reader, store, [policy], clock, NullLogger<StoredFileService>.Instance);

        var result = await files.OpenAsync(DataExportFileUseContributor.Use, target, StoredFileVariant.Content, Ct);
        Assert.Equal(UserStatus.Suspended, session.Status);
        Assert.Equal(DataExportErrors.NotFound, result.Error);
        Assert.False(content.CanRead);
    }

    [Theory]
    [InlineData(Access.Consumer)]
    [InlineData(Access.Business)]
    public async Task Only_the_owner_can_open_the_exact_attachment_and_each_check_reloads_its_status(Access access)
    {
        var clock = new FakeTimeProvider();
        var now = clock.GetUtcNow().UtcDateTime;
        var export = DataExport.Request(Guid.NewGuid(), "confirmed", now);
        var target = new StoredFileReadTarget(Guid.NewGuid(), export.Id);
        var exports = Repository(export);
        var owner = new Viewer(export.UserId, access);
        var tenant = Scope(access);
        var session = new Session(export.UserId, access, tenant);
        var policy = new DataExportFileUseContributor(owner, tenant, session, exports, clock);
        Assert.False(await policy.CanReadAsync(target, Ct));
        Assert.True(export.TryStart());
        Assert.True(export.TryComplete(target.FileId, now));
        Assert.True(await policy.CanReadAsync(target, Ct));
        Assert.False(await policy.CanReadAsync(target with { FileId = Guid.NewGuid() }, Ct));
        Assert.False(await policy.CanReadAsync(target with { ResourceId = Guid.NewGuid() }, Ct));
        Assert.Equal(StoredFileDelivery.Attachment, policy.DeliveryFor("application/json"));
        Assert.Equal(DataExportErrors.NotFound, policy.NotFound);

        foreach (var denied in new[]
        {
            owner with { UserId = Guid.NewGuid() },
            owner with { UserId = null },
            owner with { Access = Access.Platform },
            owner with { IntegrationCredentialId = Guid.NewGuid() },
        })
            Assert.False(await new DataExportFileUseContributor(denied, tenant, session, exports, clock).CanReadAsync(target, Ct));

        clock.Advance(TimeSpan.FromHours(48));
        Assert.False(await policy.CanReadAsync(target, Ct));
        var beforeExpiry = new DataExportFileUseContributor(owner, tenant, session, exports, new FakeTimeProvider());
        Assert.True(await beforeExpiry.CanReadAsync(target, Ct));
        export.Revoke();
        Assert.False(await beforeExpiry.CanReadAsync(target, Ct));
    }

    private sealed record Viewer(Guid? UserId, Access? Access, Guid? IntegrationCredentialId = null) : ICurrentUser;

    private static FakeTenantContext Scope(Access access) => new()
    {
        TenantId = Guid.NewGuid(),
        TenantKind = access == Access.Consumer ? TenantKind.Personal : TenantKind.Business,
    };

    private static IDataExportRepository Repository(DataExport export) => InterfaceStub.Of<IDataExportRepository>(new()
    {
        [nameof(IDataExportRepository.GetAsync)] = args => Task.FromResult((Guid)args[0]! == export.Id ? export : null),
    });

    private sealed class Session(Guid owner, Access expected, FakeTenantContext tenant) : IActiveSessionReader
    {
        public UserStatus Status { get; set; } = UserStatus.Active;

        public Task<bool> IsActiveAsync(Guid userId, Access access, Guid? tenantId, TenantKind? kind, CancellationToken ct) =>
            Task.FromResult(userId == owner && access == expected && tenantId == tenant.TenantId
                && kind == tenant.TenantKind && Status == UserStatus.Active);
    }
}
