using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>El rescate de las acciones de Formularios al arrancar una copia, cuando la base corta a mitad de camino.</summary>
public sealed class FormActionSafetyNetParticipantTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// Una falla en una organización no frena a las demás, tampoco a las de la página que sigue, y sale al final: si fue la base, hay que
    /// repetir la vuelta, y callada dejaría a esa organización sin su turno.
    /// </summary>
    [Fact]
    public async Task A_cut_in_one_organization_does_not_stop_the_others_and_comes_out_at_the_end()
    {
        Guid[] organizations = [.. Enumerable.Range(0, 101).Select(_ => Guid.CreateVersion7()).Order()];
        var resumed = new List<Guid>();
        var current = Guid.Empty;
        await using var services = new ServiceCollection()
            .AddSingleton(InterfaceStub.Of<ITenantScope>(new()
            {
                [nameof(ITenantScope.Enter)] = arguments =>
                {
                    current = (Guid)arguments[0]!;
                    return new Lease();
                },
            }))
            .AddSingleton(InterfaceStub.Of<ITenantContext>(new() { ["get_" + nameof(ITenantContext.RequiredTenantId)] = _ => current }))
            .AddSingleton(InterfaceStub.Of<IFormActionRepository>(new()
            {
                [nameof(IFormActionRepository.ListOrganizationsWithReadyActionsAsync)] = arguments =>
                    Task.FromResult<IReadOnlyList<Guid>>([.. organizations.Where(id => id.CompareTo((Guid)arguments[3]!) > 0).Take((int)arguments[4]!)]),
                [nameof(IFormActionRepository.ListOrganizationsWithDueActionsAsync)] = _ => Task.FromResult<IReadOnlyList<Guid>>([]),
            }))
            .AddSingleton(InterfaceStub.Of<IQueuedMessageConsumer<ResumeFormActivation>>(new()
            {
                [nameof(IQueuedMessageConsumer<ResumeFormActivation>.ConsumeAsync)] = arguments =>
                {
                    resumed.Add(((ResumeFormActivation)arguments[0]!).TenantId!.Value);
                    return current == organizations[1] ? Task.FromException<Result>(new IOException("down")) : Task.FromResult(Result.Success());
                },
            }))
            .BuildServiceProvider();
        var scopes = services.GetRequiredService<IServiceScopeFactory>();
        var effect = InterfaceStub.Of<IFormActionEffect>(new() { ["get_" + nameof(IFormActionEffect.Kind)] = _ => default(FormRuleActionKind) });
        var participant = new FormActionSafetyNetParticipant(scopes, [effect], new TenantJobRunner(scopes, NullLogger<TenantJobRunner>.Instance),
            TimeProvider.System, NullLogger<FormActionSafetyNetParticipant>.Instance);

        await Assert.ThrowsAsync<IOException>(() => participant.RunAsync(startedAtUtc: null, Ct));

        Assert.Equal(organizations, resumed);
    }

    private sealed class Lease : IDisposable
    {
        public void Dispose()
        {
        }
    }
}
