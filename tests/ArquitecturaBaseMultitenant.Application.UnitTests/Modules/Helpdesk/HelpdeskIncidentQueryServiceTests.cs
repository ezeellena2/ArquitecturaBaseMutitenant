using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Validation;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>Prueba la respuesta de cada ruta y los cambios de autoridad durante una página o una consulta.</summary>
public sealed class HelpdeskIncidentQueryServiceTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly HelpdeskAccessFixture member = new() { Granted = [Permissions.Helpdesk.ReadAll] };
    private readonly ServiceProvider validators = new ServiceCollection()
        .AddSingleton<IValidator<PlatformHelpdeskIncidentsQuery>, PlatformHelpdeskIncidentsQueryValidator>()
        .BuildServiceProvider();
    private readonly FakeTimeProvider clock = new();
    private readonly Guid id = Guid.CreateVersion7();
    private Guid actor = Guid.CreateVersion7();
    private bool authorized = true;
    private int platformReads;
    private Action? duringRead;

    [Fact]
    public async Task The_organization_gets_only_the_summary_and_loses_it_when_the_period_changes()
    {
        var service = Build();
        var result = await service.SummaryAsync(id, Ct);
        Assert.Equal("S-42", result.Value.Reference);
        Assert.Equal(3, JsonSerializer.SerializeToElement(result.Value).EnumerateObject().Count());
        Assert.Equal(HelpdeskRequestErrors.NotFound, (await service.SummaryAsync(Guid.CreateVersion7(), Ct)).Error);
        duringRead = () => member.PeriodId = Guid.CreateVersion7();
        Assert.Equal(HelpdeskRequestErrors.NotFound, (await service.SummaryAsync(id, Ct)).Error);
        Assert.Equal(0, platformReads);
    }

    [Fact]
    public async Task Only_the_platform_detail_contains_the_diagnosis()
    {
        var service = Build();
        var page = (await service.ListAsync(new() { Limit = 1 }, Ct)).Value;
        var first = Assert.Single(page.Items);
        Assert.True(page.HasMore);
        Assert.Equal("bmV4dA", page.NextCursor);
        Assert.Equal("Delta", first.OrganizationName);
        Assert.DoesNotContain("Technical", JsonSerializer.Serialize(page));
        var detail = (await service.DiagnosisAsync(first.Id, Ct)).Value;
        Assert.Equal(first, detail.Incident);
        Assert.Equal("Technical", detail.Diagnosis.Category);
        Assert.Equal(2, platformReads);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_revocation_or_account_switch_withholds_the_entire_result(bool changeActor)
    {
        var service = Build();
        duringRead = () =>
        {
            if (changeActor) actor = Guid.CreateVersion7();
            else authorized = false;
        };
        Assert.True((await service.ListAsync(new(), Ct)).IsFailure);
        authorized = true;
        Assert.Equal(HelpdeskRequestErrors.NotFound, (await service.DiagnosisAsync(id, Ct)).Error);
        Assert.Equal(2, platformReads);
    }

    [Fact]
    public async Task No_platform_lookup_without_permission_or_with_invalid_pagination()
    {
        var service = Build();
        Assert.IsType<ValidationError>((await service.ListAsync(new() { Limit = CursorRequest.MaxLimit + 1 }, Ct)).Error);
        Assert.IsType<ValidationError>((await service.ListAsync(new() { After = "?" }, Ct)).Error);
        authorized = false;
        Assert.True((await service.ListAsync(new(), Ct)).IsFailure);
        Assert.True((await service.DiagnosisAsync(id, Ct)).IsFailure);
        Assert.Equal(0, platformReads);
    }

    private HelpdeskIncidentQueryService Build()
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
                Task.FromResult(authorized && Equals(actor, args[0]) && Equals(PlatformPermissions.Helpdesk.Read, args[1])),
        });
        var access = new PlatformHelpdeskAccessGuard(current, permissions, new(true, false));
        var reader = Reader();
        return new(new(reader, member.Guard, access), access, reader, new RequestValidator(validators),
            clock, NullLogger<HelpdeskIncidentQueryService>.Instance);
    }

    private IHelpdeskFailureReader Reader()
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var item = new PlatformHelpdeskIncidentResponse(id, member.TenantId, "Delta", "S-42", now,
            HelpdeskRequestStatus.Received, 3);
        return InterfaceStub.Of<IHelpdeskFailureReader>(new()
        {
            [nameof(IHelpdeskFailureReader.FindSummaryAsync)] = args =>
            {
                Assert.Equal(member.TenantId, args[0]);
                duringRead?.Invoke();
                return Task.FromResult<HelpdeskFailureRequestRow?>(Equals(id, args[1])
                    ? new(id, new(member.TenantId, item.Reference, now, item.Status)) : null);
            },
            [nameof(IHelpdeskFailureReader.ListAsync)] = _ =>
            {
                platformReads++;
                duringRead?.Invoke();
                return Task.FromResult(new PlatformHelpdeskIncidentsResponse([item], "bmV4dA", true));
            },
            [nameof(IHelpdeskFailureReader.FindIncidentAsync)] = _ =>
            {
                platformReads++;
                duringRead?.Invoke();
                return Task.FromResult<HelpdeskFailureRow?>(new(item, new("Technical", 103, null)));
            },
        });
    }

    public void Dispose() => validators.Dispose();
}
