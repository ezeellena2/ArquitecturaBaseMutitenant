using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Convierte entre los contratos HTTP y las entidades de bot de WhatsApp (organización y Plataforma) sin acoplar
/// <see cref="PlatformWhatsAppBotService"/> con <see cref="WhatsAppBotService"/>.
/// </summary>
internal static class WhatsAppBotResponseBuilder
{
    /// <summary>Las opciones pedidas; una que ya existía conserva su identificador, que es el de su fila en WhatsApp.</summary>
    internal static IReadOnlyList<WhatsAppBotOption> Options(IReadOnlyList<WhatsAppBotMenuOptionInput> menu, WhatsAppBotBase? current) =>
        [.. menu.Select(option => new WhatsAppBotOption(
            option.Id is { } id && current?.FindOption(id) is not null ? id : Guid.CreateVersion7(), option.Label!.Trim(), option.Action!.Value,
            option.Action == WhatsAppBotAction.Team ? option.TeamId : null, option.Action == WhatsAppBotAction.Reply ? option.Reply!.Trim() : null))];

    internal static IEnumerable<WhatsAppBotHours> Hours(WhatsAppBotScheduleInput schedule) =>
        schedule.Days!.Select(day => new WhatsAppBotHours(day.Day!.Value, day.From!.Value, day.To!.Value));

    internal static WhatsAppBotResponse Response(WhatsAppBot bot) =>
        new(bot.ChannelId, bot.Welcome, bot.OutOfHours, Schedule(bot), [.. Menu(bot)], bot.AskPromotions, bot.OfferAccountLink,
            bot.EmployeesTeamId, bot.Version);

    internal static PlatformWhatsAppBotResponse PlatformResponse(PlatformWhatsAppBot bot) =>
        new(bot.Welcome, bot.OutOfHours, Schedule(bot),
            [new WhatsAppBotMenuOption(PlatformWhatsAppBot.SignInOptionId, WhatsAppTexts.Get("Bot.SignInOption"), WhatsAppBotAction.Reply, null, null, true),
                .. Menu(bot)], bot.Version);

    private static WhatsAppBotSchedule Schedule(WhatsAppBotBase bot) =>
        new(bot.TimeZoneId, [.. bot.Hours.Select(day => new WhatsAppBotScheduleDay(day.Day, day.From, day.To))]);

    private static IEnumerable<WhatsAppBotMenuOption> Menu(WhatsAppBotBase bot) =>
        bot.Options.Select(option => new WhatsAppBotMenuOption(option.Id, option.Label, option.Action, option.TeamId, option.Reply, false));
}
