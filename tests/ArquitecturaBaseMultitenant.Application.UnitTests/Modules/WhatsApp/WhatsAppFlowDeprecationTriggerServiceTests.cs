using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

/// <summary>
/// El consumidor del retiro de Flows (trabajo 13): lo que falla y se puede repetir vuelve a la cola en vez de darse por hecho, perder un
/// turno contra otra copia no es una falla, y cada señal corta a los 20 retiros o al minuto para no tapar la cola.
/// </summary>
public sealed class WhatsAppFlowDeprecationTriggerServiceTests
{
    private static readonly Error Recoverable = Error.Conflict("WhatsApp.Test.Recoverable", "The step can be repeated.");
    private static readonly CheckWhatsAppFlowDeprecation Due = new(Guid.CreateVersion7(), WhatsAppFlowDeprecationSignal.Due);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(nameof(IWhatsAppFlowDeprecationService.ReviewAsync))]
    [InlineData(nameof(IWhatsAppFlowDeprecationService.ReserveAsync))]
    [InlineData(nameof(IWhatsAppFlowDeprecationService.DeprecateAsync))]
    [InlineData(nameof(IWhatsAppFlowDeprecationService.ContinueAsync))]
    public async Task A_step_that_fails_goes_back_to_the_queue(string failing)
    {
        var steps = new Steps { Works = 30, Failing = failing, Failure = Recoverable };
        var message = failing == nameof(IWhatsAppFlowDeprecationService.ReviewAsync) ? new CheckWhatsAppFlowDeprecation(Due.TenantId) : Due;

        var consumed = await steps.Consumer().ConsumeAsync(message, Ct);

        Assert.True(consumed.IsFailure);
        Assert.Equal(Recoverable, consumed.Error);
    }

    [Fact]
    public async Task A_turn_lost_to_another_copy_is_not_a_failure_and_the_next_one_goes_on()
    {
        var steps = new Steps
        {
            Works = 3,
            Failing = nameof(IWhatsAppFlowDeprecationService.DeprecateAsync),
            Failure = WhatsAppErrors.FlowBindingStaleFence,
        };

        var consumed = await steps.Consumer().ConsumeAsync(Due, Ct);

        Assert.True(consumed.IsSuccess);
        Assert.Equal((3, 0), (steps.Asked, steps.Continued));
    }

    [Fact]
    public async Task Flows_that_only_wait_do_not_hide_the_ones_behind_them()
    {
        // La primera vuelta solo encontró vínculos que esperan a que alguien conteste; el que se puede retirar viene después.
        var steps = new Steps { Works = 1, WaitingFirst = 20 };

        Assert.True((await steps.Consumer().ConsumeAsync(Due, Ct)).IsSuccess);

        Assert.Equal((1, 0), (steps.Asked, steps.Continued));
    }

    [Theory]
    [InlineData(0, 20)]
    [InlineData(25, 3)]
    public async Task A_signal_stops_at_twenty_flows_or_one_minute_and_leaves_the_rest_to_the_next(int secondsEach, int asked)
    {
        var steps = new Steps { Works = 100, Each = TimeSpan.FromSeconds(secondsEach) };

        Assert.True((await steps.Consumer().ConsumeAsync(Due, Ct)).IsSuccess);

        Assert.Equal((asked, 1), (steps.Asked, steps.Continued));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Every_organization_with_something_open_gets_its_signal_and_the_platform_only_leaves_the_later_look(bool later)
    {
        // Más de dos páginas, y una con WhatsApp apagado, que espera a que lo prendan.
        Guid[] open = [.. Enumerable.Range(0, 205).Select(_ => Guid.CreateVersion7()).Order()];
        var off = open[150];
        var tenant = new FakeTenantContext();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 25, 12, 0, 0, TimeSpan.Zero));
        var reviewed = new List<Guid>();
        var sent = new List<(CheckWhatsAppFlowDeprecation Message, TimeSpan? Delay)>();
        var consumer = new WhatsAppFlowDeprecationTriggerService(
            InterfaceStub.Of<IWhatsAppFlowDeprecationService>(new()
            {
                [nameof(IWhatsAppFlowDeprecationService.RequestReviewAsync)] = _ =>
                {
                    reviewed.Add(tenant.RequiredTenantId);
                    return Task.FromResult(Result.Success());
                },
            }),
            InterfaceStub.Of<IWhatsAppFlowBindingReader>(new()
            {
                [nameof(IWhatsAppFlowBindingReader.ListOrganizationsWithOpenDeprecationAsync)] = args => Task.FromResult<IReadOnlyList<Guid>>(
                    [.. open.Where(id => args[0] is not Guid after || id.CompareTo(after) > 0).Take((int)args[1]!)]),
            }),
            Module(tenant, clock, off),
            new WhatsAppFlowDeprecationTriggerIssuer(InterfaceStub.Of<IMessageQueue>(new()
            {
                [nameof(IMessageQueue.SendAsync)] = args =>
                {
                    sent.Add(((CheckWhatsAppFlowDeprecation)args[0]!, args[1] as TimeSpan?));
                    return Task.CompletedTask;
                },
            }), tenant, clock),
            InterfaceStub.Of<ITenantScope>(new()
            {
                [nameof(ITenantScope.Enter)] = args => new Organization(tenant, (Guid)args[0]!),
            }),
            new FakeUnitOfWork(), clock, NullLogger<WhatsAppFlowDeprecationTriggerService>.Instance);

        var shared = later ? await consumer.ConsumeAsync(new(null), Ct) : await consumer.RequestRecoveryAsync(Ct);

        Assert.True(shared.IsSuccess);
        Assert.Equal(open.Where(id => id != off), reviewed);
        // Al arrancar no sale ninguna de Plataforma para ahora: le puede tocar a una copia de la versión anterior, que no la sabe leer.
        Assert.Equal(later ? [] : [(new CheckWhatsAppFlowDeprecation(null), (TimeSpan?)TimeSpan.FromHours(1))], sent);
    }

    private static WhatsAppModulePolicy Module(FakeTenantContext tenant, TimeProvider clock, Guid off) => new(
        InterfaceStub.Of<ITenantFeatureCache>(new()
        {
            [nameof(ITenantFeatureCache.ListAsync)] = args => Task.FromResult<IReadOnlyList<TenantFeatureRow>>(
                [new(WhatsAppFeature.Key, (Guid)args[0]! != off, TenantFeatureSource.Manual, null, 0)]),
        }),
        InterfaceStub.Of<ITenantFeatureReader>([]),
        InterfaceStub.Of<IFeatureCatalog>(new() { ["get_All"] = _ => new WhatsAppFeatureDefinitionContributor().Definitions }),
        tenant, clock, InterfaceStub.Of<IFeatureEmergencySwitch>(new() { [nameof(IFeatureEmergencySwitch.IsDisabled)] = _ => false }));

    /// <summary>El alcance de una organización, que termina al soltarlo.</summary>
    private sealed class Organization : IDisposable
    {
        private readonly FakeTenantContext _tenant;

        public Organization(FakeTenantContext tenant, Guid id)
        {
            Assert.Null(tenant.TenantId);
            _tenant = tenant;
            _tenant.TenantId = id;
        }

        public void Dispose() => _tenant.TenantId = null;
    }

    /// <summary>Las fases del retiro, con la que falla y lo que tarda cada pedido.</summary>
    private sealed class Steps
    {
        private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 25, 12, 0, 0, TimeSpan.Zero));
        private int _reserved;
        private bool _waited;

        public int Works { get; init; }
        public int WaitingFirst { get; init; }
        public TimeSpan Each { get; init; }
        public string? Failing { get; init; }
        public Error? Failure { get; init; }
        public int Asked { get; private set; }
        public int Continued { get; private set; }

        public WhatsAppFlowDeprecationTriggerService Consumer() => new(
            InterfaceStub.Of<IWhatsAppFlowDeprecationService>(new()
            {
                [nameof(IWhatsAppFlowDeprecationService.ReviewAsync)] = _ => Task.FromResult(Outcome(nameof(IWhatsAppFlowDeprecationService.ReviewAsync))),
                [nameof(IWhatsAppFlowDeprecationService.ReserveAsync)] = args => Task.FromResult(Reserve((ISet<Guid>)args[0]!)),
                [nameof(IWhatsAppFlowDeprecationService.DeprecateAsync)] = _ =>
                {
                    Asked++;
                    _clock.Advance(Each);
                    return Task.FromResult(Outcome(nameof(IWhatsAppFlowDeprecationService.DeprecateAsync)));
                },
                [nameof(IWhatsAppFlowDeprecationService.ContinueAsync)] = _ =>
                {
                    Continued++;
                    return Task.FromResult(Outcome(nameof(IWhatsAppFlowDeprecationService.ContinueAsync)));
                },
            }),
            null!, null!, null!, null!, new FakeUnitOfWork(), _clock, NullLogger<WhatsAppFlowDeprecationTriggerService>.Instance);

        private Result Outcome(string step) => Failing == step ? Result.Failure(Failure!) : Result.Success();

        private Result<WhatsAppFlowDeprecationWork?> Reserve(ISet<Guid> seen)
        {
            if (Failing == nameof(IWhatsAppFlowDeprecationService.ReserveAsync)) return Result.Failure<WhatsAppFlowDeprecationWork?>(Failure!);
            if (WaitingFirst > 0 && !_waited)
            {
                _waited = true;
                for (var index = 0; index < WaitingFirst; index++) seen.Add(Guid.CreateVersion7());
                return Result.Success<WhatsAppFlowDeprecationWork?>(null);
            }

            if (_reserved++ >= Works) return Result.Success<WhatsAppFlowDeprecationWork?>(null);
            var work = new WhatsAppFlowDeprecationWork(Guid.CreateVersion7(), Guid.CreateVersion7(), "waba-1", "998877",
                "Relevamiento · v1 · 0123abcd", Fence: 1, CheckFirst: false, ConfirmedPublished: true);
            seen.Add(work.BindingId);
            return Result.Success<WhatsAppFlowDeprecationWork?>(work);
        }
    }
}
