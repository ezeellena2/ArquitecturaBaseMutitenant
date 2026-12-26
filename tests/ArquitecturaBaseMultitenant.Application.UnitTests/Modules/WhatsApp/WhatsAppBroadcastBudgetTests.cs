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
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(250)]
    [InlineData(null)]
    public async Task The_answer_of_meta_is_the_limit_of_this_run_and_nobody_waits(int? limit)
    {
        var budgets = Budgets(() => Result.Success(limit));

        var budget = await budgets.ResolveAsync(Guid.NewGuid(), Channel(), failures: 2, Ct);

        Assert.Equal(new WhatsAppBroadcastBudget(WhatsAppBroadcastBudgetKind.Known, limit), budget);
        Assert.Empty(budgets.Skipped);
    }

    [Fact]
    public async Task Without_an_answer_only_that_broadcast_waits_and_the_third_time_in_a_row_it_is_paused()
    {
        var budgets = Budgets(() => Error.Conflict("Test.Meta.Unavailable", "Sin respuesta."));
        var (first, second) = (Guid.NewGuid(), Guid.NewGuid());

        Assert.Equal(WhatsAppBroadcastBudgetKind.Waiting, (await budgets.ResolveAsync(first, Channel(), failures: 0, Ct)).Kind);
        Assert.Equal(WhatsAppBroadcastBudgetKind.Waiting, (await budgets.ResolveAsync(second, Channel(), failures: 1, Ct)).Kind);
        Assert.Equal([first, second], budgets.Skipped);
        Assert.Equal(WhatsAppBroadcastBudgetKind.Unavailable, (await budgets.ResolveAsync(Guid.NewGuid(), Channel(), failures: 2, Ct)).Kind);
        Assert.Equal(2, budgets.Skipped.Count);
    }

    [Fact]
    public async Task A_token_that_cannot_be_opened_waits_and_one_that_meta_rejects_asks_to_reconnect()
    {
        var unreadable = Budgets(() => throw new InvalidOperationException("No se pregunta sin token."), token: null);
        Assert.Equal(WhatsAppBroadcastBudgetKind.Waiting, (await unreadable.ResolveAsync(Guid.NewGuid(), Channel(), failures: 0, Ct)).Kind);

        var rejected = Budgets(() => WhatsAppErrors.NumberMetaRejected("190"));
        Assert.Equal(WhatsAppBroadcastBudgetKind.ReconnectRequired,
            (await rejected.ResolveAsync(Guid.NewGuid(), Channel(), failures: 0, Ct)).Kind);
        Assert.Empty(rejected.Skipped);
    }

    private static WhatsAppBroadcastBudgetResolver Budgets(Func<Result<int?>> limit, string? token = "token") => new(
        InterfaceStub.Of<IWhatsAppTemplateClient>(new()
        {
            [nameof(IWhatsAppTemplateClient.GetMessagingLimitAsync)] = _ => Task.FromResult(limit()),
        }),
        InterfaceStub.Of<IWhatsAppTokenProtector>(new() { [nameof(IWhatsAppTokenProtector.TryUnprotect)] = _ => token }));

    private static WhatsAppBroadcastChannelRow Channel() =>
        new(Guid.NewGuid(), "pn" + Guid.NewGuid().ToString("N")[..8], "+54 9 11 5555-0000", WhatsAppNumberStatus.Connected, null, false, [1, 2, 3]);
}
