using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Application.Services.Platform;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Platform;

/// <summary>La indicación de la ficha y la cantidad que pide atención cambian al mismo tiempo.</summary>
public sealed class WorkSummaryBuilderTests
{
    [Theory]
    [InlineData("es-AR", 59, "Nada. Se vuelve a intentar solo.")]
    [InlineData("es-AR", 60, "Nada. Se vuelve a intentar solo.")]
    [InlineData("en", 60, "Nothing. The system will retry automatically.")]
    [InlineData("es-AR", 61, null)]
    [InlineData("en", 61, null)]
    public async Task Retry_advice_matches_attention_at_one_hour(string language, int minutes, string? automatic)
    {
        var culture = CultureInfo.GetCultureInfo(language);
        CultureInfo.CurrentUICulture = culture;
        var builder = new WorkSummaryBuilder(new Reader(minutes), [], TimeProvider.System);

        var summary = await builder.ReadAsync(CancellationToken.None);

        var row = Assert.Single(summary.Functions);
        Assert.Equal(WorkState.Retrying, row.State);
        Assert.Equal(automatic is null ? 1 : 0, summary.Attention);
        Assert.Equal(automatic is null, row.NeedsAttention);
        Assert.Equal(automatic ?? WorkTexts.ResourceManager.GetString("WorkFunction.deliveries.NextStep", culture), row.NextStep);
        Assert.Equal(WorkTexts.ResourceManager.GetString(automatic is null
            ? "WorkFunction.deliveries.Meanwhile" : "StuckWork.RetryingMeanwhile", culture), row.Meanwhile);
        Assert.False(string.IsNullOrWhiteSpace(row.Meanwhile));
    }

    private sealed class Reader(int minutes) : IStuckWorkReader
    {
        public Task<StuckWorkRow> ReadAsync(StuckWorkWindow window, CancellationToken ct)
        {
            var function = new WorkFunction("deliveries", true, WorkTexts.ResourceManager);
            return Task.FromResult(new StuckWorkRow([new(function, [])],
                [new("notify", "messages", function, "retrying", 1, 1, window.NowUtc.AddMinutes(-minutes), false)]));
        }

        public DispatchHostRow Snapshot() => throw new NotSupportedException();
    }
}
