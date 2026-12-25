using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

/// <summary>
/// El consumidor del retiro de Flows (trabajo 13): lo que falla y se puede repetir vuelve a la cola en vez de darse por hecho, y
/// perder un turno contra otra copia no es una falla.
/// </summary>
public sealed class WhatsAppFlowDeprecationTriggerServiceTests
{
    private static readonly Error Recoverable = Error.Conflict("WhatsApp.Test.Recoverable", "The step can be repeated.");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(nameof(IWhatsAppFlowDeprecationService.MarkRetiredAsync))]
    [InlineData(nameof(IWhatsAppFlowDeprecationService.ReserveAsync))]
    [InlineData(nameof(IWhatsAppFlowDeprecationService.DeprecateAsync))]
    public async Task A_step_that_fails_goes_back_to_the_queue(string failing)
    {
        var steps = new Steps { Failing = failing, Failure = Recoverable };

        var consumed = await steps.Consumer().ConsumeAsync(new CheckWhatsAppFlowDeprecation(Guid.CreateVersion7()), Ct);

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

        var consumed = await steps.Consumer().ConsumeAsync(new CheckWhatsAppFlowDeprecation(Guid.CreateVersion7()), Ct);

        Assert.True(consumed.IsSuccess);
        Assert.Equal(3, steps.Asked);
    }

    /// <summary>Los tres pasos del retiro, con el que falla.</summary>
    private sealed class Steps
    {
        public int Works { get; init; } = 1;
        public required string Failing { get; init; }
        public required Error Failure { get; init; }
        public int Asked { get; private set; }
        private int Reserved { get; set; }

        public WhatsAppFlowDeprecationTriggerService Consumer() => new(
            InterfaceStub.Of<IWhatsAppFlowDeprecationService>(new()
            {
                [nameof(IWhatsAppFlowDeprecationService.MarkRetiredAsync)] = _ => Task.FromResult(
                    Failing == nameof(IWhatsAppFlowDeprecationService.MarkRetiredAsync) ? Result.Failure(Failure) : Result.Success()),
                [nameof(IWhatsAppFlowDeprecationService.ReserveAsync)] = _ => Task.FromResult(
                    Failing == nameof(IWhatsAppFlowDeprecationService.ReserveAsync)
                        ? Result.Failure<WhatsAppFlowDeprecationWork?>(Failure)
                        : Result.Success(Reserved++ < Works ? Work() : null)),
                [nameof(IWhatsAppFlowDeprecationService.DeprecateAsync)] = _ =>
                {
                    Asked++;
                    return Task.FromResult(
                        Failing == nameof(IWhatsAppFlowDeprecationService.DeprecateAsync) ? Result.Failure(Failure) : Result.Success());
                },
            }),
            new FakeTimeProvider(new DateTimeOffset(2026, 12, 25, 12, 0, 0, TimeSpan.Zero)),
            NullLogger<WhatsAppFlowDeprecationTriggerService>.Instance);

        private static WhatsAppFlowDeprecationWork Work() => new(Guid.CreateVersion7(), Guid.CreateVersion7(), "waba-1", "998877",
            "Relevamiento · v1 · 0123abcd", Fence: 1, CheckFirst: false, ConfirmedPublished: true);
    }
}
