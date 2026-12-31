using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Validation;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>La búsqueda se limita al permiso de pedir ayuda y nunca entrega resultados tras un cambio de acceso.</summary>
public sealed class HelpdeskSimilarServiceTests : IDisposable
{
    private readonly ServiceFixture<HelpdeskSimilarService> fixture = new(new HelpdeskSimilarRequestValidator());
    private readonly HelpdeskAccessFixture actor = new();
    private readonly HelpdeskSimilarService service;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private Action? onRead;
    private int calls;

    public HelpdeskSimilarServiceTests()
    {
        var reader = InterfaceStub.Of<IHelpdeskSimilarReader>(new()
        {
            [nameof(IHelpdeskSimilarReader.ListAsync)] = args =>
            {
                Assert.Equal("Turnos", args[0]);
                calls++;
                onRead?.Invoke();
                return Task.FromResult<IReadOnlyList<HelpdeskSimilarRow>>(
                    [new(Guid.CreateVersion7(), null, "Turnos sin asignar", HelpdeskRequestStatus.Received)]);
            },
        });
        service = new(actor.Guard, reader, fixture.Validator, fixture.TimeProvider, fixture.Logger);
    }

    [Fact]
    public async Task Returns_the_reader_page_for_a_valid_title_only()
    {
        foreach (var title in new string?[] { null, " ", "  ab ", new string('x', HelpdeskRequest.TitleMaxLength + 1) })
            Assert.True((await service.SearchAsync(new(title), Ct)).IsFailure);
        Assert.Equal(0, calls);
        var result = await service.SearchAsync(new(" Turnos "), Ct);
        var item = Assert.Single(result.Value.Items);
        Assert.Equal("Turnos sin asignar", item.Title);
        Assert.DoesNotContain(item.Title, item.ToString());
        Assert.DoesNotContain(item.Title, result.Value.ToString());
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task Read_all_and_technical_credentials_never_grant_suggestions()
    {
        actor.Granted = [Permissions.Helpdesk.ReadAll];
        Assert.True((await service.SearchAsync(new("Turnos"), Ct)).IsFailure);
        actor.Granted = [Permissions.Helpdesk.Request];
        actor.CredentialId = Guid.CreateVersion7();
        Assert.True((await service.SearchAsync(new("Turnos"), Ct)).IsFailure);
        Assert.Equal(0, calls);
    }

    [Theory]
    [InlineData("permission")]
    [InlineData("period")]
    [InlineData("feature")]
    public async Task Drops_results_if_access_changes_while_searching(string change)
    {
        onRead = () =>
        {
            if (change == "permission") actor.Granted = [Permissions.Helpdesk.ReadAll];
            if (change == "period") actor.PeriodId = Guid.CreateVersion7();
            if (change == "feature") actor.Enabled = false;
        };
        Assert.True((await service.SearchAsync(new("Turnos"), Ct)).IsFailure);
        Assert.Equal(1, calls);
    }

    public void Dispose() => fixture.Dispose();
}
