using System.Globalization;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

public static class WhatsAppAssistantButtonPayload
{
    private const string Prefix = "assistant:";

    internal static string Create(Guid actionId, int position) =>
        string.Create(CultureInfo.InvariantCulture, $"{Prefix}{actionId:N}:{position}");

    public static bool TryRead(string? value, out Guid actionId, out int position)
    {
        actionId = default;
        position = default;
        if (value is null || !value.StartsWith(Prefix, StringComparison.Ordinal) || value.Length != Prefix.Length + 34 ||
            value[Prefix.Length + 32] != ':') return false;
        return Guid.TryParseExact(value.AsSpan(Prefix.Length, 32), "N", out actionId) && actionId != Guid.Empty &&
            int.TryParse(value.AsSpan(Prefix.Length + 33), NumberStyles.None, CultureInfo.InvariantCulture, out position) &&
            position is >= 0 and < ConversationAgentContractLimits.MaxButtons;
    }
}
