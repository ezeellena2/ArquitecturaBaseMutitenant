using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

/// <summary>
/// El consumidor de los avisos de las difusiones (trabajo 12): reparte de a cien organizaciones, cada una con su señal, trabaja un tramo por
/// aviso y, si queda más, sigue otro al final de la cola. Lo que falla vuelve a la cola en vez de darse por hecho.
/// </summary>
public sealed class WhatsAppBroadcastTriggerServiceTests
{
    private static readonly Error Recoverable = Error.Conflict("WhatsApp.Test.Recoverable", "The step can be repeated.");
    private static readonly Guid[] Open = [.. Enumerable.Range(0, 205).Select(_ => Guid.CreateVersion7()).Order()];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_copy_that_starts_leaves_one_signal_for_now_and_another_for_an_hour_later_without_reading_anything()
    {
        var world = new World();

        Assert.True((await world.Consumer().RequestRecoveryAsync(Ct)).IsSuccess);

        Assert.Equal([(new RecheckWhatsAppBroadcasts(), null), (new RecheckWhatsAppBroadcasts(), TimeSpan.FromHours(1))], world.Sent);
    }

    [Fact]
    public async Task The_platform_shares_by_pages_and_every_organization_gets_its_own_signal()
    {
        var world = new World();
        var signals = new List<RecheckWhatsAppBroadcasts>();
        for (var page = new RecheckWhatsAppBroadcasts(); page is not null; page = Rechecks().SingleOrDefault(signal => signal.OrganizationId is null))
        {
            world.Sent.Clear();
            Assert.True((await world.Consumer().ConsumeAsync(page, Ct)).IsSuccess);
            Assert.InRange(world.Sent.Count, 1, 101);
            signals.AddRange(Rechecks().Where(signal => signal.OrganizationId is not null));
        }

        Assert.Equal(Open.Select(id => new RecheckWhatsAppBroadcasts(id, Rearm: true)), signals);

        IEnumerable<RecheckWhatsAppBroadcasts> Rechecks() => world.Sent.Select(sent => sent.Message).OfType<RecheckWhatsAppBroadcasts>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_signal_of_an_organization_leaves_its_review_inside_its_own_scope(bool rearm)
    {
        var world = new World();

        Assert.True((await world.Consumer().ConsumeAsync(new RecheckWhatsAppBroadcasts(Open[7], rearm), Ct)).IsSuccess);

        // Para volver a dejar los avisos con fecha va sin marca: una revisión que ya esperaba no los deja.
        (IQueuedMessage, TimeSpan?)[] sent = rearm ? [(new CheckWhatsAppBroadcasts(Open[7], Rearm: true), null)] : [];
        (CheckWhatsAppBroadcasts, TimeSpan)[] turns = rearm ? [] : [(new CheckWhatsAppBroadcasts(Open[7], Guid.Empty), TimeSpan.Zero)];
        Assert.Equal(sent, world.Sent);
        Assert.Equal(turns, world.Turns);
        Assert.Null(world.Tenant.TenantId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_review_replaced_by_an_earlier_one_does_nothing(bool current)
    {
        var world = new World { Current = current };

        Assert.True((await world.Consumer().ConsumeAsync(new CheckWhatsAppBroadcasts(Open[0], Guid.NewGuid()), Ct)).IsSuccess);

        Assert.Equal(current ? (1, 1) : (0, 0), (world.Withdrawn, world.Dispatched));
    }

    /// <summary>Hasta veinte tandas de cada paso o un minuto: después sigue otro aviso, así una difusión larga no tapa a las demás.</summary>
    [Theory]
    [InlineData(0, 20, 20)]
    [InlineData(25, 3, 0)]
    public async Task A_long_broadcast_works_a_stretch_and_continues_at_the_end_of_the_queue(int secondsEach, int withdrawn, int dispatched)
    {
        var world = new World { Works = true, Each = TimeSpan.FromSeconds(secondsEach) };
        var start = new TriggerWhatsAppBroadcast(Open[0], Guid.CreateVersion7(), 4);

        world.Tenant.TenantId = Open[0];
        Assert.True((await world.Consumer().ConsumeAsync(start, Ct)).IsSuccess);

        Assert.Equal((withdrawn, dispatched), (world.Withdrawn, world.Dispatched));
        Assert.Equal(start, Assert.Single(world.Sent).Message);
    }

    /// <summary>
    /// Meta no contesta y cada pregunta tarda: mirar las que esperan no es avanzar, así que no se vuelve enseguida. El aviso para más tarde ya lo
    /// dejó el paso que las miró.
    /// </summary>
    [Fact]
    public async Task A_review_that_only_finds_broadcasts_that_wait_does_not_come_back_at_once()
    {
        var world = new World { Skips = 30, Each = TimeSpan.FromSeconds(1) };

        Assert.True((await world.Consumer().ConsumeAsync(new CheckWhatsAppBroadcasts(Open[0], Guid.NewGuid()), Ct)).IsSuccess);

        Assert.Equal((1, 31), (world.Withdrawn, world.Dispatched));
        Assert.Empty(world.Sent);
        Assert.Empty(world.Turns);
    }

    [Fact]
    public async Task The_rest_of_a_long_review_keeps_the_count_of_the_times_meta_did_not_answer()
    {
        var world = new World { Works = true };
        world.Tenant.TenantId = Open[0];

        Assert.True((await world.Consumer().ConsumeAsync(new CheckWhatsAppBroadcasts(Open[0], Guid.NewGuid(), LimitFailures: 2), Ct)).IsSuccess);

        Assert.Equal((new CheckWhatsAppBroadcasts(Open[0], Guid.Empty, LimitFailures: 2), TimeSpan.Zero), Assert.Single(world.Turns));
        Assert.All(world.Failures, failures => Assert.Equal(2, failures));
    }

    [Fact]
    public async Task A_close_only_takes_out_what_can_no_longer_leave()
    {
        var world = new World { Works = true };

        Assert.True((await world.Consumer().ConsumeAsync(new TriggerWhatsAppBroadcast(Open[0], Guid.CreateVersion7(), 4, Closing: true), Ct)).IsSuccess);

        Assert.Equal((20, 0), (world.Withdrawn, world.Dispatched));
    }

    [Theory]
    [InlineData(nameof(IWhatsAppBroadcastDispatchService.StartReviewAsync))]
    [InlineData(nameof(IWhatsAppBroadcastDispatchService.PauseNextAsync))]
    [InlineData(nameof(IWhatsAppBroadcastDispatchService.DispatchNextAsync))]
    public async Task A_step_that_fails_goes_back_to_the_queue(string failing)
    {
        var world = new World { Failing = failing };

        var consumed = await world.Consumer().ConsumeAsync(new CheckWhatsAppBroadcasts(Open[0], Guid.NewGuid()), Ct);

        Assert.True(consumed.IsFailure);
        Assert.Equal(Recoverable, consumed.Error);
        Assert.Empty(world.Sent);
    }

    /// <summary>Los pasos de las difusiones, las organizaciones con alguna abierta y la cola.</summary>
    private sealed class World
    {
        private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero));

        public FakeTenantContext Tenant { get; } = new();
        public List<(IQueuedMessage Message, TimeSpan? Delay)> Sent { get; } = [];
        public List<(CheckWhatsAppBroadcasts Review, TimeSpan Delay)> Turns { get; } = [];
        public List<int> Failures { get; } = [];
        public bool Current { get; init; } = true;
        public bool Works { get; init; }
        public TimeSpan Each { get; init; }
        /// <summary>Cuántas mira sin nada para hacer antes de terminar.</summary>
        public int Skips { get; init; }
        public string? Failing { get; init; }
        public int Withdrawn { get; private set; }
        public int Dispatched { get; private set; }

        public WhatsAppBroadcastTriggerService Consumer()
        {
            var queue = InterfaceStub.Of<IMessageQueue>(new()
            {
                [nameof(IMessageQueue.SendAsync)] = args =>
                {
                    Sent.Add(((IQueuedMessage)args[0]!, args[1] is TimeSpan delay && delay > TimeSpan.Zero ? delay : null));
                    return Task.CompletedTask;
                },
            });
            return new(
                InterfaceStub.Of<IWhatsAppBroadcastDispatchService>(new()
                {
                    [nameof(IWhatsAppBroadcastDispatchService.StartReviewAsync)] = _ => Task.FromResult(
                        Failing == nameof(IWhatsAppBroadcastDispatchService.StartReviewAsync) ? Result.Failure<bool>(Recoverable) : Result.Success(Current)),
                    [nameof(IWhatsAppBroadcastDispatchService.PauseNextAsync)] = _ =>
                    {
                        Withdrawn++;
                        return Task.FromResult(Step(nameof(IWhatsAppBroadcastDispatchService.PauseNextAsync), skips: 0, Withdrawn));
                    },
                    [nameof(IWhatsAppBroadcastDispatchService.DispatchNextAsync)] = args =>
                    {
                        Dispatched++;
                        Failures.Add((int)args[2]!);
                        return Task.FromResult(Step(nameof(IWhatsAppBroadcastDispatchService.DispatchNextAsync), Skips, Dispatched));
                    },
                }),
                new WhatsAppBroadcastTriggerIssuer(Tenant, queue, InterfaceStub.Of<IOrganizationTurnQueue>(new()
                {
                    [nameof(IOrganizationTurnQueue.TrySendAsync)] = args =>
                    {
                        var review = ((Func<Guid, CheckWhatsAppBroadcasts>)args[0]!)(Guid.Empty);
                        Turns.Add((review, (TimeSpan)args[1]!));
                        return Task.FromResult<CheckWhatsAppBroadcasts?>(review);
                    },
                }), _clock),
                InterfaceStub.Of<IWhatsAppBroadcastReader>([]),
                InterfaceStub.Of<IWhatsAppChannelReader>(new()
                {
                    [nameof(IWhatsAppChannelReader.ListOrganizationsWithOpenBroadcastsAsync)] = args => Task.FromResult<IReadOnlyList<Guid>>(
                        [.. Open.Where(id => args[0] is not Guid after || id.CompareTo(after) > 0).Take((int)args[1]!)]),
                }),
                InterfaceStub.Of<ITenantScope>(new() { [nameof(ITenantScope.Enter)] = args => new Organization(Tenant, (Guid)args[0]!) }),
                queue, new FakeUnitOfWork(), _clock, NullLogger<WhatsAppBroadcastTriggerService>.Instance);
        }

        private Result<WhatsAppBroadcastStep> Step(string name, int skips, int call)
        {
            _clock.Advance(Each);
            if (Failing == name) return Result.Failure<WhatsAppBroadcastStep>(Recoverable);
            return Works ? WhatsAppBroadcastStep.Advanced : call <= skips ? WhatsAppBroadcastStep.Skipped : WhatsAppBroadcastStep.Idle;
        }
    }

    /// <summary>El alcance de una organización, que termina al soltarlo. No se entra en una desde otra.</summary>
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
}
