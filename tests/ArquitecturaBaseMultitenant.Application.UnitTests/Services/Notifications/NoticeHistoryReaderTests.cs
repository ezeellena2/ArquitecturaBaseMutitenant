using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Notifications;

/// <summary>El número visible se busca entero: «82» no trae la 182 ni la 820.</summary>
public sealed class NoticeHistoryReaderTests
{
    [Theory]
    [InlineData("82", "S-000082", true)]
    [InlineData("82", "V-000082", true)]
    [InlineData("S-82", "S-000082", true)]
    [InlineData("s-000082", "S-000082", true)]
    [InlineData("S-82", "V-000082", false)]
    [InlineData("82", "S-000182", false)]
    [InlineData("82", "S-000820", false)]
    public void A_number_matches_its_series_without_leading_zeros(string search, string label, bool found) =>
        Assert.Equal(found, Regex.IsMatch(label, NoticeHistoryReader.NumberPattern(search)!, RegexOptions.IgnoreCase));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Solicitud 82")]
    [InlineData("0")]
    [InlineData("S-(.*)")]
    public void Anything_else_is_searched_as_text(string? search) => Assert.Null(NoticeHistoryReader.NumberPattern(search));
}
