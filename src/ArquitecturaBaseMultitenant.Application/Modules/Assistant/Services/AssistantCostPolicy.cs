using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal static class AssistantCostPolicy
{
    /// <summary>Lo reservado y gastado del mes más el turno no entran en el tope: el 429 hasta el fin del período.</summary>
    internal static Error? MonthlyRefusal(Access access, decimal used, Money reserved, Money budget, DateTime nowUtc, DateTime endUtc) =>
        used + reserved.Amount <= budget.Amount ? null
        : access == Access.Consumer ? AssistantErrors.LimitPersonalMonthlyReached(RetrySeconds(nowUtc, endUtc), endUtc)
        : AssistantErrors.LimitMonthlyReached(RetrySeconds(nowUtc, endUtc), endUtc);

    internal static int RetrySeconds(DateTime nowUtc, DateTime resetUtc) =>
        checked((int)Math.Max(1L, (resetUtc.Ticks - nowUtc.Ticks + TimeSpan.TicksPerSecond - 1) / TimeSpan.TicksPerSecond));

    public static AssistantCalculatedUsage Calculate(AssistantPriceSnapshot price, AssistantCallUsage usage, bool title, bool authoring = false)
    {
        var maxInput = AssistantTechnicalLimits.MaxInputTokens;
        var maxOutput = OutputTokens(title, authoring);
        var (input, inputAdjusted) = Clamp(usage.InputTokens ?? maxInput, maxInput);
        var (output, outputAdjusted) = Clamp(usage.OutputTokens ?? maxOutput, maxOutput);
        var remaining = input;
        var (read, readAdjusted) = Take(usage.CacheReadTokens ?? 0, ref remaining);
        var (write5, write5Adjusted) = Take(usage.CacheWrite5MinutesTokens ?? 0, ref remaining);
        var (write1, write1Adjusted) = Take(usage.CacheWrite1HourTokens ?? 0, ref remaining);
        var (writeUnknown, writeUnknownAdjusted) = Take(usage.CacheWriteUnknownTokens ?? 0, ref remaining);
        var reasoningAdjusted = false;
        long? reasoning = null;
        if (usage.ReasoningTokens is { } rawReasoning)
        {
            var clamped = Clamp(rawReasoning, output);
            reasoning = clamped.Value;
            reasoningAdjusted = clamped.Adjusted;
        }
        var cacheAdjusted = readAdjusted || write5Adjusted || write1Adjusted || writeUnknownAdjusted;
        var outOfRange = inputAdjusted || outputAdjusted || cacheAdjusted || reasoningAdjusted;

        var longTier = price.LongPromptThreshold is { } threshold && input > threshold;
        var inputPrice = longTier ? price.LongInput! : price.Input;
        var outputPrice = longTier ? price.LongOutput! : price.Output;
        var readPrice = longTier ? price.LongCacheRead! : price.CacheRead;
        var write5Price = longTier ? price.LongCacheWrite5Minutes! : price.CacheWrite5Minutes;
        var write1Price = longTier ? price.LongCacheWrite1Hour! : price.CacheWrite1Hour;
        var breakdownKnown = !cacheAdjusted && usage.CacheBreakdownComplete && usage.CacheReadTokens is not null
            && usage.CacheWrite5MinutesTokens is not null && usage.CacheWrite1HourTokens is not null
            && usage.CacheWriteUnknownTokens is not null;
        var worstInput = new[] { inputPrice.Amount, readPrice.Amount, write5Price.Amount, write1Price.Amount }.Max();
        // Unknown cache categories are priced conservatively, never treated as free input.
        if (usage.InputTokens is null) return new(input, output, read, write5, write1, writeUnknown, reasoning,
            true, ReserveCall(price, title, authoring));
        var inputAmount = !breakdownKnown ? input * worstInput
            : (input - read - write5 - write1 - writeUnknown) * inputPrice.Amount + read * readPrice.Amount
                + write5 * write5Price.Amount + write1 * write1Price.Amount + writeUnknown * Math.Max(write5Price.Amount, write1Price.Amount);
        var amount = (inputAmount + output * outputPrice.Amount) / 1_000_000m;
        return new(input, output, read, write5, write1, writeUnknown, reasoning,
            usage.InputTokens is null || usage.OutputTokens is null || !breakdownKnown || writeUnknown > 0 || outOfRange,
            new Money(amount, price.Input.Currency).Round(12));
    }

    private static (long Value, bool Adjusted) Clamp(long value, long max) =>
        value < 0 ? (0, true) : value > max ? (max, true) : (value, false);

    private static (long Value, bool Adjusted) Take(long value, ref long remaining)
    {
        var adjusted = value < 0 || value > remaining;
        var bounded = value < 0 ? 0 : Math.Min(value, remaining);
        remaining -= bounded;
        return (bounded, adjusted);
    }
    internal static int OutputTokens(bool title, bool authoring) => title ? AssistantTechnicalLimits.TitleMaxOutputTokens
        : authoring ? AssistantTechnicalLimits.AuthoringMaxOutputTokens : AssistantTechnicalLimits.MaxOutputTokens;

    public static Money ReserveCall(AssistantPriceSnapshot price, bool title, bool authoring = false)
    {
        var inputs = new List<decimal> { price.Input.Amount, price.CacheRead.Amount, price.CacheWrite5Minutes.Amount, price.CacheWrite1Hour.Amount };
        var outputs = new List<decimal> { price.Output.Amount };
        if (price.LongPromptThreshold < AssistantTechnicalLimits.MaxInputTokens)
        {
            inputs.AddRange([price.LongInput!.Amount, price.LongCacheRead!.Amount, price.LongCacheWrite5Minutes!.Amount, price.LongCacheWrite1Hour!.Amount]);
            outputs.Add(price.LongOutput!.Amount);
        }
        return new Money((AssistantTechnicalLimits.MaxInputTokens * inputs.Max()
            + OutputTokens(title, authoring) * outputs.Max())
                / 1_000_000m, price.Input.Currency).Round(12);
    }

    public static Money ReserveTurn(AssistantPriceSnapshot price, AssistantPriceSnapshot? titlePrice, bool authoring = false) =>
        ReserveCalls(price, titlePrice, AssistantTechnicalLimits.MaxCallsPerTurn, authoring);

    internal static Money ReserveAuthoringRemainder(AssistantFinancialOperation operation, IReadOnlyList<AssistantFinancialCall> finished,
        AssistantPriceSnapshot price)
    {
        var next = ReserveCalls(price, operation.TitlePrice, AssistantTechnicalLimits.MaxCallsPerTurn - finished.Count, true);
        var total = finished.Sum(call => call.Cost.Amount) + next.Amount;
        return new Money(Math.Max(operation.ReservedCost.Amount, total), next.Currency);
    }

    private static Money ReserveCalls(AssistantPriceSnapshot price, AssistantPriceSnapshot? titlePrice, int calls, bool authoring)
    {
        // Five total calls: four chat + optional title, or five chat. Never six.
        var main = ReserveCall(price, false, authoring);
        var last = titlePrice is null ? main : new Money(Math.Max(main.Amount, ReserveCall(titlePrice, true).Amount), main.Currency);
        return new Money(main.Amount * (calls - 1), main.Currency).Add(last).Round(12);
    }
}
