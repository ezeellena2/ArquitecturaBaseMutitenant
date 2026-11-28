using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal static class AssistantCostPolicy
{
    public static AssistantCalculatedUsage Calculate(AssistantPriceSnapshot price, AssistantCallUsage usage, bool title)
    {
        var maxInput = AssistantTechnicalLimits.MaxInputTokens;
        var maxOutput = title ? AssistantTechnicalLimits.TitleMaxOutputTokens : AssistantTechnicalLimits.MaxOutputTokens;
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
            true, ReserveCall(price, title));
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
    public static Money ReserveCall(AssistantPriceSnapshot price, bool title)
    {
        var inputs = new List<decimal> { price.Input.Amount, price.CacheRead.Amount, price.CacheWrite5Minutes.Amount, price.CacheWrite1Hour.Amount };
        var outputs = new List<decimal> { price.Output.Amount };
        if (price.LongPromptThreshold < AssistantTechnicalLimits.MaxInputTokens)
        {
            inputs.AddRange([price.LongInput!.Amount, price.LongCacheRead!.Amount, price.LongCacheWrite5Minutes!.Amount, price.LongCacheWrite1Hour!.Amount]);
            outputs.Add(price.LongOutput!.Amount);
        }
        return new Money((AssistantTechnicalLimits.MaxInputTokens * inputs.Max()
            + (title ? AssistantTechnicalLimits.TitleMaxOutputTokens : AssistantTechnicalLimits.MaxOutputTokens) * outputs.Max())
                / 1_000_000m, price.Input.Currency).Round(12);
    }

    public static Money ReserveTurn(AssistantPriceSnapshot price, AssistantPriceSnapshot? titlePrice)
    {
        // Five total calls: four chat + optional title, or five chat. Never six.
        var main = ReserveCall(price, false);
        var fifth = titlePrice is null ? main : new Money(Math.Max(main.Amount, ReserveCall(titlePrice, true).Amount), main.Currency);
        return new Money(main.Amount * (AssistantTechnicalLimits.MaxCallsPerTurn - 1), main.Currency).Add(fifth).Round(12);
    }
}
