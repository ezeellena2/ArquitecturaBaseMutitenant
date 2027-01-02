using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Common;

/// <summary>Por qué no se admitió la pregunta de una persona desde un canal, sin nombrar los límites internos del Asistente.</summary>
public static class LinkedPersonErrors
{
    public const string BusyCode = "LinkedPerson.Question.Busy";
    public const string DailyLimitCode = "LinkedPerson.Question.DailyLimit";
    public const string MonthlyLimitCode = "LinkedPerson.Question.MonthlyLimit";
    public const string UnavailableCode = "LinkedPerson.Question.Unavailable";
    public const string LimitKey = "limit";
    public const string ResetAtKey = "resetAtUtc";

    public static readonly Error Busy = Error.Conflict(BusyCode, "The previous question is still being answered.");
    public static readonly Error MonthlyLimit = Error.TooManyRequests(MonthlyLimitCode, "The organization reached its monthly limit.");
    public static readonly Error Unavailable = Error.ServiceUnavailable(UnavailableCode, "The question could not be admitted.");

    public static Error DailyLimit(int limit, DateTime resetAtUtc) => Error.TooManyRequests(DailyLimitCode, "You used your questions for today.",
        new Dictionary<string, object?> { [LimitKey] = limit, [ResetAtKey] = resetAtUtc });
}
