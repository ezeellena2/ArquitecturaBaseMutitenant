using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

/// <summary>El cupo diario de una difusión: cuántos salen ahora y cuándo hace falta volver a preguntarle el tope a Meta.</summary>
public sealed class WhatsAppBroadcastBudgetTests
{
    private const int BatchSize = 500;
    private static readonly DateTime NowUtc = new(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_full_daily_limit_is_asked_again_when_a_place_frees_up_or_an_hour_after_the_last_answer()
    {
        var (used, limit, asked) = (250, 250, 0);
        var budgets = Budgets(() => { asked++; return Result.Success<int?>(limit); }, () => used);
        var channel = Channel();
        Task<WhatsAppBroadcastBudget> AtAsync(int minutes) =>
            budgets.ResolveAsync(Guid.NewGuid(), channel, BatchSize, NowUtc.AddMinutes(minutes), Ct);

        // Con el cupo lleno, la respuesta de Meta no cambia nada en las vueltas de cada cinco minutos, tampoco para otra difusión.
        for (var minutes = 0; minutes < 60; minutes += 5)
            Assert.Equal(WhatsAppBroadcastBudgetKind.Exhausted, (await AtAsync(minutes)).Kind);
        Assert.Equal(1, asked);

        // Se libera un lugar: se vuelve a preguntar y sale lo que entra.
        used = 249;
        Assert.Equal(new WhatsAppBroadcastBudget(WhatsAppBroadcastBudgetKind.Ready, 1, 250), await AtAsync(59));
        Assert.Equal(2, asked);

        // Meta pudo subir el tope: a la hora de su última respuesta se le vuelve a preguntar aunque el cupo siga lleno.
        used = 250;
        Assert.Equal(WhatsAppBroadcastBudgetKind.Exhausted, (await AtAsync(118)).Kind);
        limit = 2_000;
        Assert.Equal(new WhatsAppBroadcastBudget(WhatsAppBroadcastBudgetKind.Ready, BatchSize, 2_000), await AtAsync(119));
        Assert.Equal(3, asked);
    }

    [Fact]
    public async Task The_answer_of_one_number_does_not_hold_another_and_is_dropped_when_meta_removes_the_limit()
    {
        var answers = new Queue<int?>([250, 250, null, null]);
        var budgets = Budgets(() => Result.Success(answers.Dequeue()), () => 250);
        var channel = Channel();
        async Task<WhatsAppBroadcastBudget> AtAsync(WhatsAppBroadcastChannelRow number, DateTime nowUtc) =>
            await budgets.ResolveAsync(Guid.NewGuid(), number, BatchSize, nowUtc, Ct);

        Assert.Equal(WhatsAppBroadcastBudgetKind.Exhausted, (await AtAsync(channel, NowUtc)).Kind);
        Assert.Equal(WhatsAppBroadcastBudgetKind.Exhausted, (await AtAsync(Channel(), NowUtc)).Kind);
        for (var run = 0; run < 2; run++)
            Assert.Equal(new WhatsAppBroadcastBudget(WhatsAppBroadcastBudgetKind.Ready, BatchSize), await AtAsync(channel, NowUtc.AddHours(1)));
        Assert.Empty(answers);
    }

    private static WhatsAppBroadcastBudgetResolver Budgets(Func<Result<int?>> limit, Func<int> used) => new(
        InterfaceStub.Of<IWhatsAppTemplateClient>(new()
        {
            [nameof(IWhatsAppTemplateClient.GetMessagingLimitAsync)] = _ => Task.FromResult(limit()),
        }),
        InterfaceStub.Of<IWhatsAppTokenProtector>(new() { [nameof(IWhatsAppTokenProtector.TryUnprotect)] = _ => "token" }),
        InterfaceStub.Of<IWhatsAppBroadcastReader>(new()
        {
            [nameof(IWhatsAppBroadcastReader.CountContactsSentSinceAsync)] = _ => Task.FromResult(used()),
        }),
        new WhatsAppBroadcastLimitGuard());

    private static WhatsAppBroadcastChannelRow Channel() =>
        new(Guid.NewGuid(), "pn" + Guid.NewGuid().ToString("N")[..8], "+54 9 11 5555-0000", WhatsAppNumberStatus.Connected, null, false, [1, 2, 3]);
}
