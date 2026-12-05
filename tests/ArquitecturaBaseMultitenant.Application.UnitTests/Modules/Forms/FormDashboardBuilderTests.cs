using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>
/// E15 · B9 (57, 263 y precisión 9): lo que <see cref="FormDashboardBuilder"/> decide sin la base. Los períodos van del primer día al
/// último con los vacíos, las semanas de lunes a domingo y, con más de 366, los últimos 366; un reparto muestra hasta seis filas o cinco
/// y «Otras»; <c>share</c> y <c>sumShares</c> van con dos decimales <c>AwayFromZero</c> y <c>null</c> sin base; los números, como texto
/// canónico, con la suma sin redondear y el promedio a los decimales de su pregunta; y los ajustes guardados se leen sin lo que ya no
/// está en la versión activa.
/// </summary>
public sealed class FormDashboardBuilderTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    [Fact]
    public void Days_go_from_the_first_to_the_last_with_the_empty_ones()
    {
        Assert.Equal([Day(2026, 11, 30), Day(2026, 12, 1), Day(2026, 12, 2)],
            FormDashboardBuilder.Periods(Day(2026, 11, 30), Day(2026, 12, 2), FormDashboardPeriod.Day));
    }

    [Fact]
    public void Weeks_go_from_monday_to_sunday_and_months_start_on_the_first()
    {
        // El miércoles 2 de diciembre está en la semana del lunes 30 de noviembre; el domingo 13, en la del lunes 7.
        Assert.Equal([Day(2026, 11, 30), Day(2026, 12, 7)],
            FormDashboardBuilder.Periods(Day(2026, 12, 2), Day(2026, 12, 13), FormDashboardPeriod.Week));
        Assert.Equal(Day(2026, 12, 14), FormDashboardBuilder.PeriodStart(Day(2026, 12, 14), FormDashboardPeriod.Week));
        Assert.Equal(Day(2026, 12, 14), FormDashboardBuilder.PeriodStart(Day(2026, 12, 20), FormDashboardPeriod.Week));
        Assert.Equal([Day(2026, 1, 1), Day(2026, 2, 1), Day(2026, 3, 1)],
            FormDashboardBuilder.Periods(Day(2026, 1, 15), Day(2026, 3, 2), FormDashboardPeriod.Month));
    }

    [Fact]
    public void More_than_366_periods_keep_the_last_366_and_the_edges_of_the_calendar_do_not_break()
    {
        var days = FormDashboardBuilder.Periods(Day(2020, 1, 1), Day(2026, 12, 31), FormDashboardPeriod.Day);
        Assert.Equal(FormLimits.MaxDashboardBuckets, days.Count);
        Assert.Equal(Day(2025, 12, 31), days[0]);
        Assert.Equal(Day(2026, 12, 31), days[^1]);

        var months = FormDashboardBuilder.Periods(DateOnly.MinValue, Day(2026, 12, 31), FormDashboardPeriod.Month);
        Assert.Equal(FormLimits.MaxDashboardBuckets, months.Count);
        Assert.Equal(Day(1996, 7, 1), months[0]);

        Assert.Equal([DateOnly.MinValue, Day(1, 1, 8)],
            FormDashboardBuilder.Periods(DateOnly.MinValue, Day(1, 1, 10), FormDashboardPeriod.Week));
        Assert.Equal([Day(9999, 12, 1)], FormDashboardBuilder.Periods(DateOnly.MaxValue, DateOnly.MaxValue, FormDashboardPeriod.Month));
        // Un primer día posterior al último deja solo el último.
        Assert.Equal([Day(2026, 12, 2)], FormDashboardBuilder.Periods(Day(2026, 12, 5), Day(2026, 12, 2), FormDashboardPeriod.Day));
    }

    [Fact]
    public void Six_rows_show_as_they_are_and_seven_show_five_and_others()
    {
        int[] six = [6, 5, 4, 3, 2, 1];
        var (rows, hasOthers) = FormDashboardBuilder.Shown(six);
        Assert.Equal(six, rows);
        Assert.False(hasOthers);

        int[] seven = [7, 6, 5, 4, 3, 2, 1];
        (rows, hasOthers) = FormDashboardBuilder.Shown(seven);
        Assert.Equal([7, 6, 5, 4, 3], rows);
        Assert.True(hasOthers);
    }

    [Fact]
    public void Shares_round_to_two_decimals_away_from_zero_and_are_null_without_a_base()
    {
        Assert.Equal(0.13m, FormDashboardBuilder.Share(1, 8));
        Assert.Equal(0.67m, FormDashboardBuilder.Share(2, 3));
        Assert.Equal(1m, FormDashboardBuilder.Share(3, 3));
        Assert.Null(FormDashboardBuilder.Share(0, 0));

        var liters = Guid.NewGuid();
        var hours = Guid.NewGuid();
        var row = FormDashboardBuilder.Row("Sí", 2, 3, [liters, hours],
            new Dictionary<Guid, decimal> { [liters] = 900000.5000m },
            new Dictionary<Guid, decimal> { [liters] = 1217381m });
        Assert.Equal(0.67m, row.Share);
        // La suma, sin redondear y sin ceros de más; la de una pregunta que nadie respondió, en cero y sin base.
        Assert.Equal("900000.5", row.Sums[liters]);
        Assert.Equal("0", row.Sums[hours]);
        Assert.Equal(0.74m, row.SumShares[liters]);
        Assert.Null(row.SumShares[hours]);
    }

    [Fact]
    public void A_number_card_keeps_the_sum_and_rounds_the_average_to_its_decimals_away_from_zero()
    {
        var question = Question(FormQuestionType.Number, decimals: 1);
        var card = FormDashboardBuilder.NumberCard(question, new FormDashboardNumberRow(question.FieldId, 2, 0.50m, 0.10m, 0.40m),
            [(Day(2026, 12, 1), 0.10m), (Day(2026, 12, 2), 0m), (Day(2026, 12, 3), 0.40m)]);

        Assert.Equal("0.5", card.Sum);
        // 0,25 va a 0,3, no a 0,2.
        Assert.Equal("0.3", card.Average);
        Assert.Equal(("0.1", "0.4"), (card.Min, card.Max));
        Assert.Equal(["0.1", "0", "0.4"], card.Buckets.Select(bucket => bucket.Total));

        var empty = FormDashboardBuilder.NumberCard(question, null, []);
        Assert.Equal("0", empty.Sum);
        Assert.Null(empty.Average);
        Assert.Null(empty.Min);
        Assert.Null(empty.Max);
    }

    [Fact]
    public void Saved_settings_ignore_the_cards_and_sums_that_left_the_active_version()
    {
        var (liters, retiredNumber, urgent, retiredChoice) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var (v1, v2) = (Guid.NewGuid(), Guid.NewGuid());
        var schema = FormRecordColumnsBuilder.Build(new FormRecordSchemaSourceRow(Guid.NewGuid(), "Visita", "VIS", v2,
        [
            new FormRecordVersionSnapshotRow(v1, 1, "Visita", Serialize(
                Question(FormQuestionType.Number, retiredNumber), Question(FormQuestionType.Choice, retiredChoice))),
            new FormRecordVersionSnapshotRow(v2, 2, "Visita", Serialize(
                Question(FormQuestionType.Number, liters), Question(FormQuestionType.YesNo, urgent))),
        ], [], new Dictionary<Guid, FormRecordCatalogSummaryRow>()));
        var stored = new FormDashboardSettingsData(
            ["received", $"number:{liters:D}", $"number:{retiredNumber:D}", $"choice:{retiredChoice:D}", "respondents", "otra"],
            new Dictionary<string, string>
            {
                [$"choice:{urgent:D}"] = $"sum:{liters:D}",
                ["respondents"] = $"sum:{retiredNumber:D}",
                [$"choice:{retiredChoice:D}"] = "count",
                [$"number:{liters:D}"] = "count",
            });

        var settings = FormDashboardBuilder.Settings(schema, stored);

        Assert.Equal(["received", $"number:{liters:D}", "respondents"], settings.HiddenCards);
        Assert.Equal(new Dictionary<string, string> { [$"choice:{urgent:D}"] = $"sum:{liters:D}" }, settings.CountBy);
    }

    private static DateOnly Day(int year, int month, int day) => new(year, month, day);

    private static FormRecordSchemaQuestion Question(FormQuestionType type, int decimals) =>
        new($"field:{Guid.NewGuid():D}", Guid.NewGuid(), "Litros", type, Retired: false, Sortable: true, decimals, null,
            new HashSet<Guid>(), []);

    private static FormDraftQuestion Question(FormQuestionType type, Guid fieldId) =>
        new(fieldId, type, type.ToString(), Help: null, Required: false, MaxLength: null,
            Decimals: type == FormQuestionType.Number ? 0 : null, MinSelections: null, MaxSelections: null, CatalogId: null,
            Presentation: null, Options: type == FormQuestionType.Choice ? [new FormDraftChoice(Guid.NewGuid(), "Abierto")] : []);

    private static string Serialize(params FormDraftQuestion[] questions) => JsonSerializer.Serialize(questions, JsonOptions);
}
