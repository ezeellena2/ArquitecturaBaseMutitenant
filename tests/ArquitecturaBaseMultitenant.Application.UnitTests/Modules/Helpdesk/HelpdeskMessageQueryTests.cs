using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>El cursor y los recibos pertenecen al mismo hilo y período aun con permisos idénticos.</summary>
public sealed class HelpdeskMessageQueryTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly HelpdeskAccessFixture actor = new();
    private readonly Guid id = Guid.CreateVersion7();
    private readonly PayloadProtector protector = new(new EphemeralDataProtectionProvider());

    [Fact]
    public async Task Only_a_continuous_page_can_advance_to_the_end()
    {
        var service = Service();
        var first = (await service.ListAsync(id, null, 1, Ct)).Value;
        Assert.Equal(2, first.SeenRevision);
        var receipts = new HelpdeskSeenReceiptPolicy(protector);
        var member = (await actor.Guard.CheckMemberAsync(Ct)).Value;
        Assert.NotNull(first.Receipt);
        Assert.Equal(2, receipts.Read(member, id, first.Receipt));
        Assert.Null(receipts.Read(member, Guid.CreateVersion7(), first.Receipt));
        Assert.True(first.HasMore);
        Assert.NotNull(first.NextCursor);
        AssertInvalidCursor(await service.ListAsync(id, "bad", 1, Ct));
        AssertInvalidCursor(await service.ListAsync(Guid.NewGuid(), first.NextCursor, 1, Ct));
        var next = (await service.ListAsync(id, first.NextCursor, 1, Ct)).Value;
        Assert.False(next.HasMore);
        Assert.Equal(5, next.SeenRevision);
        Assert.NotNull(next.Receipt);
        Assert.Equal(5, receipts.Read(member, id, next.Receipt));
    }

    [Fact]
    public async Task Losing_membership_after_loading_does_not_return_the_page()
    {
        var service = Service(() => actor.PeriodId = Guid.CreateVersion7());
        Assert.Equal(ErrorType.NotFound, (await service.ListAsync(id, null, 1, Ct)).Error.Type);
    }

    [Fact]
    public async Task A_reader_with_global_permission_has_no_personal_receipt()
    {
        actor.Granted = [Permissions.Helpdesk.ReadAll];
        var page = (await Service().ListAsync(id, null, 1, Ct)).Value;
        Assert.Null(page.SeenRevision);
        Assert.Null(page.Receipt);
    }

    private static void AssertInvalidCursor(Result<HelpdeskMessagePageResponse> result)
    {
        Assert.True(result.IsFailure);
        var error = Assert.IsType<ValidationError>(result.Error);
        Assert.Equal(ErrorType.Validation, error.Type);
        Assert.Equal(ValidationError.ErrorCode, error.Code);
        var field = Assert.Single(error.Errors);
        Assert.Equal("after", field.Key);
        Assert.Equal(ValidationTexts.CursorInvalid, Assert.Single(field.Value));
    }

    private HelpdeskMessageQueryService Service(Action? afterLoad = null)
    {
        var scope = new HelpdeskRequestScope(actor.TenantId, actor.UserId, actor.PeriodId,
            HelpdeskVisibility.Private, HelpdeskRequestStatus.InProgress);
        var reader = InterfaceStub.Of<IHelpdeskMessageReader>(new()
        {
            [nameof(IHelpdeskMessageReader.ScopeAsync)] = _ =>
                Task.FromResult<HelpdeskThreadScopeRow?>(new(scope, 5, true)),
            [nameof(IHelpdeskMessageReader.PageAsync)] = args =>
            {
                afterLoad?.Invoke();
                return Task.FromResult(args[1] is null
                    ? new HelpdeskMessagePageRow([], "next", 2)
                    : new HelpdeskMessagePageRow([], null, 5));
            },
        });
        var seen = new HelpdeskSeenReceiptPolicy(protector);
        return new(actor.Guard, reader, InterfaceStub.Of<IUserDisplayNameReader>(new()), seen, protector,
            TimeProvider.System, NullLogger<HelpdeskMessageQueryService>.Instance);
    }
}
