using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Validation;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>H4. El listado y sus canales comparten el resumen neutro y revalidan el acceso al entregar.</summary>
public sealed class HelpdeskFailureListTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static HelpdeskRequestsQuery Query => new(null, null, null, null, null, null, null);

    [Theory]
    [InlineData("es-AR", "No se pudo procesar la solicitud")]
    [InlineData("en-US", "The request could not be processed")]
    public async Task Only_the_neutral_summary_is_returned_on_screen_and_in_authorized_channels(string culture, string title)
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            using var scene = new Scene();
            var item = Assert.Single((await scene.Service.ListAsync(Query, Ct)).Value.Items);
            Assert.Equal(title, item.Title);
            Assert.Equal(scene.Summary, item.SystemFailure);
            Assert.Equal(scene.Summary.Reference, item.Number);
            Assert.Equal(scene.Summary.OccurredAtUtc, item.CreatedAtUtc);
            Assert.Equal(scene.Summary.OccurredAtUtc, item.StatusChangedAtUtc);
            Assert.False(item.Unseen);
            Assert.Null(item.RequestedBy);
            Assert.DoesNotContain("diagnosis", JsonSerializer.Serialize(item));
            foreach (var credential in new Guid?[] { null, Guid.CreateVersion7() })
            {
                scene.Actor.CredentialId = credential;
                var page = (await scene.Service.ListForChannelAsync(Query, false, Ct)).Value;
                Assert.Null(page.Authors);
                var row = HelpdeskReadItem.From(Assert.Single(page.Page.Items));
                Assert.Equal(title, row.Title);
                Assert.Equal(scene.Summary.Reference, row.Number);
                Assert.DoesNotContain("diagnosis", JsonSerializer.Serialize(row));
                Assert.Equal($"/org/soporte/{item.Id:D}?scope=all&incident=1", row.Url);
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [Fact]
    public async Task Never_treat_a_system_failure_as_a_personal_request_or_as_a_request_with_an_author()
    {
        using var scene = new Scene();
        scene.Scope = scene.Scope with { AuthorId = scene.Actor.UserId, AuthorPeriodId = scene.Actor.PeriodId };
        Assert.Equal(HelpdeskRequestErrors.NotFound, (await scene.Service.ListOwnAsync(Query, Ct)).Error);
        Assert.Equal(HelpdeskRequestErrors.NotFound, (await scene.Service.ListAsync(Query, Ct)).Error);
        scene.Scope = scene.Scope with { TenantId = Guid.CreateVersion7(), AuthorId = null, AuthorPeriodId = null };
        Assert.Equal(HelpdeskRequestErrors.NotFound, (await scene.Service.ListAsync(Query, Ct)).Error);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Losing_read_all_or_the_current_period_withholds_both_rows_and_totals(bool credential)
    {
        using var scene = new Scene();
        if (credential) scene.Actor.CredentialId = Guid.CreateVersion7();
        scene.OnRead = () => scene.Actor.Granted = [Permissions.Helpdesk.Request];
        Assert.Equal(ErrorType.Forbidden, (await scene.Service.ListForChannelAsync(Query, false, Ct)).Error.Type);
        scene.Actor.Granted = [Permissions.Helpdesk.ReadAll];
        scene.OnRead = () =>
        {
            if (credential) scene.Actor.CredentialId = Guid.CreateVersion7();
            else scene.Actor.PeriodId = Guid.CreateVersion7();
        };
        Assert.Equal(HelpdeskRequestErrors.NotFound, (await scene.Service.ListForChannelAsync(Query, false, Ct)).Error);
    }

    private sealed class Scene : IDisposable
    {
        private readonly ServiceFixture<HelpdeskRequestQueryService> fixture = new(new HelpdeskRequestsQueryValidator());
        public HelpdeskAccessFixture Actor { get; } = new() { Granted = [Permissions.Helpdesk.ReadAll, Permissions.Helpdesk.Request] };
        public HelpdeskRequestScope Scope { get; set; }
        public HelpdeskFailureSummary Summary { get; }
        public HelpdeskRequestQueryService Service { get; }
        public Action? OnRead { get; set; }

        public Scene()
        {
            var now = fixture.TimeProvider.GetUtcNow().UtcDateTime;
            Summary = new("S-7", now, HelpdeskRequestStatus.Received);
            Scope = new(Actor.TenantId, null, null, HelpdeskVisibility.Shared, Summary.Status);
            var item = new HelpdeskRequestListItemResponse(Guid.CreateVersion7(), "diagnosis", HelpdeskRequestType.Problem,
                "diagnosis", Summary.Status, now.AddDays(-1), now.AddDays(-1), false, "diagnosis", true)
            { SystemFailure = Summary };
            var reader = InterfaceStub.Of<IHelpdeskRequestReader>(new()
            {
                [nameof(IHelpdeskRequestReader.ListAsync)] = _ =>
                {
                    OnRead?.Invoke();
                    return Task.FromResult(new HelpdeskRequestPageRow(new([new(item, Scope)], null, false), 1));
                },
            });
            var settings = InterfaceStub.Of<IHelpdeskSettingsReader>(new()
            {
                [nameof(IHelpdeskSettingsReader.FindAsync)] = _ => Task.FromResult<HelpdeskSettingsResponse?>(null),
            });
            Service = new(Actor.Guard, reader, InterfaceStub.Of<IUserDisplayNameReader>(new()), settings,
                fixture.Validator, fixture.TimeProvider, fixture.Logger, Options.Create(new HelpdeskOptions()));
        }

        public void Dispose() => fixture.Dispose();
    }
}
