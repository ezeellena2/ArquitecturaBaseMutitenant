namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

public static class WhatsAppFlowLocationReply
{
    private const string Prefix = "flow-location-skip:";

    public static string Create(Guid sessionId) => $"{Prefix}{sessionId:N}";

    public static bool TryParse(string? replyId, out Guid sessionId)
    {
        sessionId = default;
        return replyId?.StartsWith(Prefix, StringComparison.Ordinal) == true
            && Guid.TryParseExact(replyId.AsSpan(Prefix.Length), "N", out sessionId) && sessionId != Guid.Empty;
    }
}
