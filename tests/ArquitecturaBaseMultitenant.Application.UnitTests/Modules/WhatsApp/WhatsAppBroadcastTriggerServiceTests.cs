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
/// El consumidor de los avisos de las difusiones (trabajo 12): reparte de a cien organizaciones, cada una en su alcance, trabaja un tramo por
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
        Assert.Empty(world.Woken);
    }

    [Fact]
    public async Task The_platform_shares_by_pages_and_every_organization_gets_its_signal_inside_its_own_scope()
    {
        var world = new World();
        IQueuedMessage? next = new RecheckWhatsAppBroadcasts();
        for (var page = 1; next is RecheckWhatsAppBroadcasts message; page++)
        {
            world.Sent.Clear();
            Assert.True((await world.Consumer().ConsumeAsync(message, Ct)).IsSuccess);
            Assert.Equal(Math.Min(page * 100, Open.Length), world.Woken.Count);
            next = world.Sent.SingleOrDefault().Message;
        }

        // Todas una vez, y vuelven a dejar el inicio y el cierre de sus difusiones.
        Assert.Equal(Open.Select(id => (id, true)), world.Woken);
    }

    [Fact]
    public async Task A_change_in_one_organization_only_reviews_that_one()
    {
        var world = new World();

        Assert.True((await world.Consumer().ConsumeAsync(new RecheckWhatsAppBroadcasts(Open[7]), Ct)).IsSuccess);

        Assert.Equal([(Open[7], false)], world.Woken);
        Assert.Empty(world.Sent);
    }

    [Fact]
    public async Task An_organization_that_cannot_be_woken_sends_the_page_back_to_the_queue_with_the_next_one_already_safe()
    {
        var world = new World { Unreachable = Open[3] };

        var shared = await world.Consumer().ConsumeAsync(new RecheckWhatsAppBroadcasts(), Ct);

        Assert.Equal(Recoverable, shared.Error);
        Assert.Equal([(new RecheckWhatsAppBroadcasts(After: Open[99]), null)], world.Sent);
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
        var start = new TriggerWhatsAppBroadcast(Open[0], Guid.CreateVersion7(), 4, LimitFailures: 2);

        world.Tenant.TenantId = Open[0];
        Assert.True((await world.Consumer().ConsumeAsync(start, Ct)).IsSuccess);

        Assert.Equal((withdrawn, dispatched), (world.Withdrawn, world.Dispatched));
        // La cuenta de las veces que Meta no dijo su tope vuelve a cero: esta vez avanzó.
        Assert.Equal(start with { LimitFailures = 0 }, Assert.Single(world.Sent).Message);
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
        public List<(Guid Id, bool Rearm)> Woken { get; } = [];
        public bool Current { get; init; } = true;
        public bool Works { get; init; }
        public TimeSpan Each { get; init; }
        public Guid? Unreachable { get; init; }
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
                    [nameof(IWhatsAppBroadcastDispatchService.RequestReviewAsync)] = args => Task.FromResult(Wake((bool)args[0]!)),
                    [nameof(IWhatsAppBroadcastDispatchService.StartReviewAsync)] = _ => Task.FromResult(
                        Step(nameof(IWhatsAppBroadcastDispatchService.StartReviewAsync), Current)),
                    [nameof(IWhatsAppBroadcastDispatchService.PauseNextAsync)] = _ =>
                    {
                        Withdrawn++;
                        return Task.FromResult(Step(nameof(IWhatsAppBroadcastDispatchService.PauseNextAsync), Works));
                    },
                    [nameof(IWhatsAppBroadcastDispatchService.DispatchNextAsync)] = _ =>
                    {
                        Dispatched++;
                        return Task.FromResult(Step(nameof(IWhatsAppBroadcastDispatchService.DispatchNextAsync), Works));
                    },
                }),
                new WhatsAppBroadcastTriggerIssuer(Tenant, queue, InterfaceStub.Of<IOrganizationTurnQueue>([]), _clock),
                InterfaceStub.Of<IWhatsAppBroadcastReader>([]),
                InterfaceStub.Of<IWhatsAppChannelReader>(new()
                {
                    [nameof(IWhatsAppChannelReader.ListOrganizationsWithOpenBroadcastsAsync)] = args => Task.FromResult<IReadOnlyList<Guid>>(
                        [.. Open.Where(id => args[0] is not Guid after || id.CompareTo(after) > 0).Take((int)args[1]!)]),
                }),
                InterfaceStub.Of<ITenantScope>(new() { [nameof(ITenantScope.Enter)] = args => new Organization(Tenant, (Guid)args[0]!) }),
                queue, new FakeUnitOfWork(), _clock, NullLogger<WhatsAppBroadcastTriggerService>.Instance);
        }

        private Result Wake(bool rearm)
        {
            if (Tenant.RequiredTenantId == Unreachable) return Result.Failure(Recoverable);
            Woken.Add((Tenant.RequiredTenantId, rearm));
            return Result.Success();
        }

        private Result<bool> Step(string name, bool more)
        {
            _clock.Advance(Each);
            return Failing == name ? Result.Failure<bool>(Recoverable) : Result.Success(more);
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
