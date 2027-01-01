using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Validation;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.ReferenceData;
using FluentValidation.Results;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

/// <summary>
/// El alta de un número y el bot valen igual en la organización y en Plataforma: los mismos campos del error, en el mismo
/// orden y con los mismos textos.
/// </summary>
public sealed class WhatsAppSetupValidationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static string Required => WhatsAppTexts.Get("WhatsApp.Validation.Required");
    private static string TooLong => WhatsAppTexts.Get("WhatsApp.Validation.TooLong");

    [Fact]
    public async Task Connecting_a_number_requires_the_code_the_number_and_the_account()
    {
        Assert.All(await ConnectBothAsync(null, null, null, coexistence: null),
            errors => Assert.Equal([$"Code: {Required}", $"PhoneNumberId: {Required}", $"WabaId: {Required}"], errors));
    }

    [Fact]
    public async Task In_coexistence_the_number_comes_from_the_account()
    {
        Assert.All(await ConnectBothAsync("123456", null, "waba", coexistence: true), Assert.Empty);
    }

    [Fact]
    public async Task Connecting_a_number_cuts_values_that_are_too_long()
    {
        var code = new string('1', WhatsAppTextLimits.SignupCode + 1);
        var identifier = new string('9', WhatsAppTextLimits.MetaIdentifier + 1);

        Assert.All(await ConnectBothAsync(code, identifier, identifier, coexistence: false),
            errors => Assert.Equal([$"Code: {TooLong}", $"PhoneNumberId: {TooLong}", $"WabaId: {TooLong}"], errors));
    }

    [Fact]
    public async Task The_bot_reports_each_field_and_the_schedule_time_zone_in_its_own_field()
    {
        var schedule = new WhatsAppBotScheduleInput("Mars/Olympus_Mons", []);

        Assert.All(await BotBothAsync(string.Empty, null, schedule, menu: null, version: null), errors => Assert.Equal(
        [
            $"Welcome: {Required}",
            $"OutOfHours: {Required}",
            $"Schedule.TimeZoneId: {ValidationTexts.TimeZoneInvalid}",
            $"Menu: {WhatsAppTexts.Get("WhatsApp.Validation.MenuInvalid")}",
            $"Version: {WhatsAppTexts.Get("WhatsApp.Validation.VersionRequired")}",
        ], errors));
    }

    [Fact]
    public async Task Without_a_schedule_the_bot_does_not_judge_its_time_zone()
    {
        Assert.All(await BotBothAsync("Hola", "Volvé mañana", schedule: null, menu: [], version: 1),
            errors => Assert.Equal([$"Schedule: {WhatsAppTexts.Get("WhatsApp.Validation.ScheduleInvalid")}"], errors));
        Assert.All(await BotBothAsync("Hola", "Volvé mañana", new WhatsAppBotScheduleInput("America/Argentina/Buenos_Aires", []), [], 1),
            Assert.Empty);
    }

    [Fact]
    public async Task Only_platform_accepts_the_support_destination_without_a_team_or_fixed_reply()
    {
        Assert.True(Enum.TryParse<WhatsAppBotAction>("Support", out var action));
        var option = new WhatsAppBotMenuOptionInput(null, "Ayuda", action, null, null);
        var schedule = new WhatsAppBotScheduleInput("America/Argentina/Buenos_Aires", []);
        var results = await BotBothAsync("Hola", "Volvé mañana", schedule, [option], 1);
        Assert.Single(results[0]);
        Assert.Empty(results[1]);
        foreach (var invalid in new[] { option with { TeamId = Guid.NewGuid() }, option with { Reply = "Texto" } })
            Assert.All(await BotBothAsync("Hola", "Volvé mañana", schedule, [invalid], 1), errors => Assert.Single(errors));
    }

    [Fact]
    public void Service_buttons_only_accept_an_opaque_nonempty_choice()
    {
        Assert.True(BotButtons.IsKnown("sr:" + Guid.NewGuid().ToString("N")));
        Assert.False(BotButtons.IsKnown("sr:" + Guid.Empty.ToString("N")));
        Assert.False(BotButtons.IsKnown("sr:contenido privado"));
        Assert.False(BotButtons.IsKnown("sr:" + Guid.NewGuid().ToString("N") + "extra"));
    }

    /// <summary>Los errores del alta en la organización y los del alta del número de Plataforma, en su orden.</summary>
    private static async Task<string[][]> ConnectBothAsync(string? code, string? phoneNumberId, string? wabaId, bool? coexistence) =>
    [
        Errors(await new ConnectWhatsAppNumberRequestValidator().ValidateAsync(
            new ConnectWhatsAppNumberRequest(code, phoneNumberId, wabaId, CompanyId: null, coexistence), Ct)),
        Errors(await new ConnectPlatformWhatsAppNumberRequestValidator().ValidateAsync(
            new ConnectPlatformWhatsAppNumberRequest(code, phoneNumberId, wabaId, coexistence), Ct)),
    ];

    /// <summary>Los errores del bot de la organización y los del bot de Plataforma, en su orden.</summary>
    private static async Task<string[][]> BotBothAsync(string? welcome, string? outOfHours, WhatsAppBotScheduleInput? schedule,
        IReadOnlyList<WhatsAppBotMenuOptionInput>? menu, uint? version)
    {
        var timeZones = new JsonReferenceDataCatalog();
        return
        [
            Errors(await new UpdateWhatsAppBotRequestValidator(timeZones).ValidateAsync(new UpdateWhatsAppBotRequest(welcome, outOfHours,
                schedule, menu, AskPromotions: null, OfferAccountLink: null, EmployeesTeamId: null, version), Ct)),
            Errors(await new UpdatePlatformWhatsAppBotRequestValidator(timeZones).ValidateAsync(
                new UpdatePlatformWhatsAppBotRequest(welcome, outOfHours, schedule, menu, version), Ct)),
        ];
    }

    private static string[] Errors(ValidationResult result) =>
        [.. result.Errors.Select(error => $"{error.PropertyName}: {error.ErrorMessage}")];
}
