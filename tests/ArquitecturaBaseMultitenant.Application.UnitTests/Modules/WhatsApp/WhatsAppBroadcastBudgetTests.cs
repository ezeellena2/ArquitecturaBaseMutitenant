using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

/// <summary>El tope diario que Meta le da a un número: qué hace la difusión si lo dice, si rechaza el token y si no contesta.</summary>
public sealed class WhatsAppBroadcastBudgetTests
{
    private static readonly Error NoAnswer = Error.Conflict("Test.Meta.Unavailable", "Sin respuesta.");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(250)]
    [InlineData(null)]
    public async Task The_answer_of_meta_is_the_limit_of_this_run_and_nobody_waits(int? limit)
    {
        var budgets = Budgets(_ => Result.Success(limit));

        var budget = await budgets.ResolveAsync(Channel(), failures: 2, Ct);

        Assert.Equal(new WhatsAppBroadcastBudget(WhatsAppBroadcastBudgetKind.Known, limit), budget);
        Assert.False(budgets.IsWaiting);
    }

    [Fact]
    public async Task A_number_meta_does_not_answer_for_is_asked_once_and_the_broadcasts_of_another_one_go_on()
    {
        var asked = new List<string>();
        var (silent, healthy) = (Channel(), Channel());
        var budgets = Budgets(phoneNumberId =>
        {
            asked.Add(phoneNumberId);
            return phoneNumberId == silent.PhoneNumberId ? NoAnswer : Result.Success<int?>(250);
        });

        Assert.Equal(WhatsAppBroadcastBudgetKind.Waiting, (await budgets.ResolveAsync(silent, failures: 0, Ct)).Kind);
        Assert.Equal(WhatsAppBroadcastBudgetKind.Waiting, (await budgets.ResolveAsync(silent, failures: 0, Ct)).Kind);
        Assert.Equal(WhatsAppBroadcastBudgetKind.Known, (await budgets.ResolveAsync(healthy, failures: 0, Ct)).Kind);

        Assert.Equal([silent.PhoneNumberId, healthy.PhoneNumberId], asked);
        Assert.True(budgets.IsWaiting);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public async Task The_third_review_in_a_row_without_an_answer_pauses_instead_of_waiting(int failures, bool waits)
    {
        var budgets = Budgets(_ => NoAnswer);

        var budget = await budgets.ResolveAsync(Channel(), failures, Ct);

        Assert.Equal((waits ? WhatsAppBroadcastBudgetKind.Waiting : WhatsAppBroadcastBudgetKind.Unavailable, waits), (budget.Kind, budgets.IsWaiting));
    }

    [Fact]
    public async Task With_the_daily_limit_full_meta_is_not_asked_for_the_rest_of_the_organization()
    {
        var budgets = Budgets(_ => throw new InvalidOperationException("No hay lugar para nadie."));
        budgets.Fill();

        Assert.Equal(WhatsAppBroadcastBudgetKind.Full, (await budgets.ResolveAsync(Channel(), failures: 0, Ct)).Kind);
        Assert.False(budgets.IsWaiting);
    }

    [Fact]
    public async Task A_token_that_cannot_be_opened_waits_and_one_that_meta_rejects_asks_to_reconnect()
    {
        var unreadable = Budgets(_ => throw new InvalidOperationException("No se pregunta sin token."), token: null);
        Assert.Equal(WhatsAppBroadcastBudgetKind.Waiting, (await unreadable.ResolveAsync(Channel(), failures: 0, Ct)).Kind);

        var rejected = Budgets(_ => WhatsAppErrors.NumberMetaRejected("190"));
        Assert.Equal(WhatsAppBroadcastBudgetKind.ReconnectRequired, (await rejected.ResolveAsync(Channel(), failures: 0, Ct)).Kind);
        Assert.False(rejected.IsWaiting);
    }

    private static WhatsAppBroadcastBudgetResolver Budgets(Func<string, Result<int?>> limit, string? token = "token") => new(
        InterfaceStub.Of<IWhatsAppTemplateClient>(new()
        {
            [nameof(IWhatsAppTemplateClient.GetMessagingLimitAsync)] = args => Task.FromResult(limit((string)args[0]!)),
        }),
        InterfaceStub.Of<IWhatsAppTokenProtector>(new() { [nameof(IWhatsAppTokenProtector.TryUnprotect)] = _ => token }));

    private static WhatsAppBroadcastChannelRow Channel() =>
        new(Guid.NewGuid(), "pn" + Guid.NewGuid().ToString("N")[..8], "+54 9 11 5555-0000", WhatsAppNumberStatus.Connected, null, false, [1, 2, 3]);
}
