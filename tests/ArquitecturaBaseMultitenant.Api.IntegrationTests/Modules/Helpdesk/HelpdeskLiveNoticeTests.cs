using ArquitecturaBaseMultitenant.Api.IntegrationTests.Notifications;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>La audiencia del pedido privado usa el permiso de organización y el período, sin consultar correos.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskLiveNoticeTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_private_change_only_targets_the_current_author_and_readers_of_all_requests()
    {
        using var host = HelpdeskTestHost.Installed(factory);
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var organization = await HelpdeskRequestPersistenceTests.EnableAsync(host, client, owner, "Avisos");
        var authorMember = await OrganizationJourney.AddNamedMemberAsync(factory, organization, "Lucía", Ct);
        await OrganizationJourney.AddNamedMemberAsync(factory, organization, "Bruno", Ct);

        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(organization, TenantKind.Business);
        var members = services.GetRequiredService<IMemberReader>();
        var author = (await members.FindUserIdAsync(authorMember, Ct))!.Value;
        var period = (await members.FindByUserIdAsync(author, Ct))!.PeriodId!.Value;
        var reader = services.GetRequiredService<IMemberNoticeReader>();
        var first = await reader.ListLiveNoticeRecipientsAsync(Permissions.Helpdesk.ReadAll, author, period, null, 1, Ct);
        var second = await reader.ListLiveNoticeRecipientsAsync(Permissions.Helpdesk.ReadAll, author, period, Assert.Single(first), 1, Ct);
        Assert.NotEqual(first[0], Assert.Single(second));
        var previous = await reader.ListLiveNoticeRecipientsAsync(Permissions.Helpdesk.ReadAll, author, Guid.CreateVersion7(), null, 10, Ct);
        Assert.Equal(owner.UserId, Assert.Single(previous));

        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var request = HelpdeskRequest.Create(author, period, HelpdeskRequestOrigin.Web, HelpdeskRequestType.Problem,
            "Informe", "Privado", HelpdeskVisibility.Private, now).Value;
        var unit = services.GetRequiredService<IUnitOfWork>();
        Assert.True((await unit.ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<IHelpdeskRequestRepository>().Add(request, HelpdeskParticipant.ForAuthor(request));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);

        var outbox = new Outbox();
        var issuer = new HelpdeskLiveNoticeIssuer(outbox, reader, services.GetRequiredService<ITenantContext>(),
            services.GetRequiredService<IHelpdeskRequestReader>());
        Assert.True((await unit.ExecuteInTransactionAsync(async token =>
        {
            await issuer.ChangedAsync(request, token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        Assert.Equal(new[] { author, owner.UserId }.Order(), outbox.Deliveries.Select(item => item.Address.Id).Order());
        Assert.All(outbox.Deliveries, item =>
        {
            Assert.Equal(LiveNoticeAudience.User, item.Address.Audience);
            Assert.Equal(new LiveNotice(LiveNoticeKind.Helpdesk, request.Id), item.Notice);
        });

        using var replica = host.WithWebHostBuilder(_ => { });
        using var viewer = replica.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        viewer.DefaultRequestHeaders.Authorization = client.DefaultRequestHeaders.Authorization;
        using var stream = await LiveNoticesMultiCopyTests.OpenAsync(viewer);
        using var events = await LiveNoticesMultiCopyTests.ReaderAsync(stream);
        Assert.True((await unit.ExecuteInTransactionAsync(async token =>
        {
            await services.GetRequiredService<HelpdeskLiveNoticeIssuer>().ChangedAsync(request, token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        Assert.Equal("event: notice", await LiveNoticesMultiCopyTests.LineAsync(events));
        using var data = await LiveNoticesMultiCopyTests.DataAsync(events);
        Assert.Equal("helpdesk", data.RootElement.GetProperty("topic").GetString());
        Assert.Equal(request.Id, data.RootElement.GetProperty("id").GetGuid());
        Assert.Equal(["id", "topic"], data.RootElement.EnumerateObject().Select(property => property.Name).Order().ToArray());
    }

    [Fact]
    public async Task The_recorder_only_keeps_what_was_committed()
    {
        var notices = new HelpdeskNoticeRecorder();
        using var host = notices.Attach(factory);
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var unit = services.GetRequiredService<IUnitOfWork>();
        var outbox = services.GetRequiredService<ILiveNoticeOutbox>();
        Guid request = Guid.CreateVersion7(), user = Guid.CreateVersion7();
        Assert.True((await AnnounceAsync(HelpdeskRequestErrors.NotFound)).IsFailure);
        Assert.Equal(0, notices.Count(request, user));
        Assert.True((await AnnounceAsync(Result.Success())).IsSuccess);
        Assert.Equal(1, notices.Count(request, user));

        Task<Result> AnnounceAsync(Result outcome) => unit.ExecuteInTransactionAsync(_ =>
        {
            outbox.Add(LiveNoticeAddress.User(user), new LiveNotice(LiveNoticeKind.Helpdesk, request));
            return Task.FromResult(outcome);
        }, CommitPolicy.OnSuccess, Ct);
    }

    private sealed class Outbox : ILiveNoticeOutbox
    {
        public List<LiveNoticeDelivery> Deliveries { get; } = [];
        public void Add(LiveNoticeAddress address, LiveNotice notice) => Deliveries.Add(new(address, notice));
    }
}
