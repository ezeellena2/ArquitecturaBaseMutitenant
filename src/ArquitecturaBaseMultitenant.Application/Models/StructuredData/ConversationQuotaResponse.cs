namespace ArquitecturaBaseMultitenant.Application.Models.StructuredData;

public sealed record ConversationQuotaResponse(int Used, int Limit, DateTime ResetsAtUtc, string TimeZoneId, bool MonthlyExhausted);
