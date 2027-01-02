using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Validation;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>Los diez topes de Soporte que prepara el Asistente (B8c): el valor de antes y el rango, en las unidades de la pantalla.</summary>
public sealed class HelpdeskSettingsProposalTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Cada tope guardado es distinto: leer el de al lado, o en bytes o segundos, no pasa.
    private static readonly HelpdeskSettingsResponse Saved = new(RequestsPerHour: 11, MaxCaptures: 4, MaxCaptureMegabytes: 6, ClosedRetentionDays: 91,
        InactiveRetentionDays: 400, Version: 7, ConfirmationDays: 8, DailyIncidentLimit: 21, VideoMaxBytes: 50 * 1024 * 1024,
        VideoMaxDurationSeconds: 180, VideoGrantsPerHour: 12);

    [Theory]
    [InlineData("requestsPerHour", "11", 1, 100)]
    [InlineData("dailyIncidentLimit", "21", 0, int.MaxValue)]
    [InlineData("maxCaptures", "4", 0, 10)]
    [InlineData("maxCaptureMegabytes", "6", 1, 10)]
    [InlineData("videoMaxMegabytes", "50", 1, 100)]
    [InlineData("videoMaxMinutes", "3", 1, 10)]
    [InlineData("videoGrantsPerHour", "12", 1, 100)]
    [InlineData("confirmationDays", "8", 1, 90)]
    [InlineData("closedRetentionDays", "91", 30, 365)]
    [InlineData("inactiveRetentionDays", "400", 180, 730)]
    public async Task Every_limit_shows_its_before_and_accepts_only_its_range(string field, string before, int minimum, int maximum)
    {
        var source = Source();
        foreach (var value in new long[] { minimum, maximum })
        {
            var resolved = await source.ResolveAsync(Draft(source, field, value), Ct);
            Assert.True(resolved.IsSuccess, $"{field}={value}");
            var shown = Assert.Single((await source.ReviewAsync(resolved.Value, Ct)).Value.Values);
            Assert.Equal((field, before, value), (shown.Field, shown.Before, shown.Value.GetInt64()));
            // Lo mismo que valida la pantalla al guardar, ya en las unidades del contrato.
            var valid = await source.ValidateAsync(resolved.Value, Ct);
            Assert.True(valid.IsSuccess, $"{field}={value}");
        }
        foreach (var value in new[] { minimum - 1L, maximum + 1L })
            Assert.True((await source.ResolveAsync(Draft(source, field, value), Ct)).IsFailure, $"{field}={value}");
    }

    [Fact]
    public void The_table_covers_every_limit_the_assistant_prepares()
    {
        var tested = typeof(HelpdeskSettingsProposalTests).GetMethod(nameof(Every_limit_shows_its_before_and_accepts_only_its_range))!
            .GetCustomAttributes(typeof(InlineDataAttribute), false).Cast<InlineDataAttribute>().Select(row => (string)row.Data[0]!);
        Assert.Equal(Source().Definitions.Single().Fields.Select(field => field.Name).Order(StringComparer.Ordinal), tested.Order(StringComparer.Ordinal));
    }

    private static AssistantActionDraft Draft(PlatformHelpdeskSettingsActionSource source, string field, long value) =>
        new(source.Definitions.Single(), "Configuración de Soporte", [new(field, JsonSerializer.SerializeToElement(value))]);

    private static PlatformHelpdeskSettingsActionSource Source()
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("es-AR");
        return new(InterfaceStub.Of<IHelpdeskSettingsReader>(new()
        {
            [nameof(IHelpdeskSettingsReader.FindAsync)] = _ => Task.FromResult<HelpdeskSettingsResponse?>(Saved),
        }), [new UpdateHelpdeskSettingsRequestValidator()]);
    }
}
