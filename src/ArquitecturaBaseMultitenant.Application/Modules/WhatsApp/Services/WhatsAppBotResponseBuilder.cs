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
            OptionId(option, current), option.Label!.Trim(), option.Action!.Value,
            option.Action == WhatsAppBotAction.Team ? option.TeamId : null, option.Action == WhatsAppBotAction.Reply ? option.Reply!.Trim() : null))];

    // Una fila vieja de equipo o texto no debe abrir un pedido al cambiar su destino, ni al revés.
    private static Guid OptionId(WhatsAppBotMenuOptionInput option, WhatsAppBotBase? current) =>
        option.Id is { } id && current?.FindOption(id) is { } previous
        && (previous.Action == WhatsAppBotAction.Support) == (option.Action == WhatsAppBotAction.Support)
            ? id : Guid.CreateVersion7();

    internal static IEnumerable<WhatsAppBotHours> Hours(WhatsAppBotScheduleInput schedule) =>
        schedule.Days!.Select(day => new WhatsAppBotHours(day.Day!.Value, day.From!.Value, day.To!.Value));

    internal static WhatsAppBotResponse Response(WhatsAppBot bot) =>
        new(bot.ChannelId, bot.Welcome, bot.OutOfHours, Schedule(bot), [.. Menu(bot)], bot.AskPromotions, bot.OfferAccountLink,
            bot.EmployeesTeamId, bot.Version);

    internal static PlatformWhatsAppBotResponse PlatformResponse(PlatformWhatsAppBot bot, bool supportAvailable) =>
        new(bot.Welcome, bot.OutOfHours, Schedule(bot),
            [new WhatsAppBotMenuOption(PlatformWhatsAppBot.SignInOptionId, WhatsAppTexts.Get("Bot.SignInOption"), WhatsAppBotAction.Reply, null, null, true),
                .. Menu(bot)], bot.Version, supportAvailable);

    private static WhatsAppBotSchedule Schedule(WhatsAppBotBase bot) =>
        new(bot.TimeZoneId, [.. bot.Hours.Select(day => new WhatsAppBotScheduleDay(day.Day, day.From, day.To))]);

    private static IEnumerable<WhatsAppBotMenuOption> Menu(WhatsAppBotBase bot) =>
        bot.Options.Select(option => new WhatsAppBotMenuOption(option.Id, option.Label, option.Action, option.TeamId, option.Reply, false));
}
