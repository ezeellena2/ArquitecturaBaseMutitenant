using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal static class AssistantAgentHoursPolicy
{
    private const int DayMinutes = 24 * 60;
    private readonly record struct Slot(int Start, int End);

    internal static string? FindInvalidPath(ConversationKnowledgeHours hours)
    {
        if (hours.Days is not { Count: 7 }) return "knowledge.hours.days";
        if (hours.SpecialDates is null || hours.SpecialDates.Count > AssistantAgentLimits.MaxSpecialDates) return "knowledge.hours.specialDates";

        var week = new Slot[7][];
        for (var index = 0; index < week.Length; index++)
        {
            var day = hours.Days[index];
            if (day is null || ReadSlots(day.State, day.Slots) is not { } slots)
                return $"knowledge.hours.days[{index}].slots";
            week[index] = slots;
        }
        for (var index = 0; index < week.Length; index++)
            if (OverlapsNextDay(week[index], week[(index + 1) % week.Length]))
                return $"knowledge.hours.days[{index}].slots";

        var specialDays = new Dictionary<DateOnly, Slot[]>();
        for (var index = 0; index < hours.SpecialDates.Count; index++)
        {
            var day = hours.SpecialDates[index];
            var path = $"knowledge.hours.specialDates[{index}]";
            if (day is null || specialDays.ContainsKey(day.Date)) return $"{path}.date";
            if (ReadSlots(day.State, day.Slots) is not { } slots) return $"{path}.slots";
            specialDays.Add(day.Date, slots);
        }
        for (var index = 0; index < hours.SpecialDates.Count; index++)
        {
            var date = hours.SpecialDates[index].Date;
            var slots = specialDays[date];
            if (date > DateOnly.MinValue && OverlapsNextDay(OnDate(date.AddDays(-1), week, specialDays), slots)
                || date < DateOnly.MaxValue && OverlapsNextDay(slots, OnDate(date.AddDays(1), week, specialDays)))
                return $"knowledge.hours.specialDates[{index}].slots";
        }
        return null;
    }

    private static Slot[] OnDate(DateOnly date, Slot[][] week, Dictionary<DateOnly, Slot[]> special) =>
        special.GetValueOrDefault(date) ?? week[((int)date.DayOfWeek + 6) % week.Length];

    private static bool OverlapsNextDay(Slot[] current, Slot[] next) =>
        next.Length > 0 && current.Any(slot => slot.End > DayMinutes + next[0].Start);

    private static Slot[]? ReadSlots(ConversationBusinessDayState state, IReadOnlyList<ConversationKnowledgeSlot>? slots)
    {
        if (slots is null || !Enum.IsDefined(state)) return null;
        if (state == ConversationBusinessDayState.AllDay) return slots.Count == 0 ? [new(0, DayMinutes)] : null;
        if (state != ConversationBusinessDayState.Open) return slots.Count == 0 ? [] : null;
        if (slots.Count is < 1 or > 4) return null;

        var intervals = new List<Slot>(slots.Count);
        foreach (var slot in slots)
        {
            if (slot is null || !ReadMinute(slot.From, out var start) || !ReadMinute(slot.To, out var end)) return null;
            if (slot.NextDay) end += DayMinutes;
            if (end <= start || end - start > DayMinutes) return null;
            intervals.Add(new Slot(start, end));
        }
        var ordered = intervals.OrderBy(slot => slot.Start).ToArray();
        for (var index = 1; index < ordered.Length; index++)
            if (ordered[index].Start < ordered[index - 1].End) return null;

        return ordered;
    }

    private static bool ReadMinute(string? value, out int minute)
    {
        var valid = TimeOnly.TryParseExact(value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time);
        minute = time.Hour * 60 + time.Minute;
        return valid && time.Minute % 15 == 0;
    }
}
