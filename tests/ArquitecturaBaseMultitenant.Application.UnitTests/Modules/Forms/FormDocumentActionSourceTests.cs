using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>La reapertura muestra el plazo vigente del documento o deriva a la pantalla si falta.</summary>
public sealed class FormDocumentActionSourceTests
{
    [Theory]
    [InlineData("es-AR", 1, "1 día más")]
    [InlineData("es-AR", 37, "37 días más")]
    [InlineData("en-US", 1, "1 day.")]
    [InlineData("en-US", 37, "37 days.")]
    [InlineData("es-AR", null, null)]
    public async Task Reopening_uses_the_current_window_or_requires_the_screen(string language, int? days, string? expected)
    {
        var id = Guid.NewGuid();
        var source = new FormDocumentActionSource(InterfaceStub.Of<IFormDocumentActionReader>(new()
        {
            [nameof(IFormDocumentActionReader.FindAsync)] = args =>
            {
                Assert.Equal(id, args[0]);
                Assert.Equal(false, args[1]);
                Assert.Equal(true, args[3]);
                return Task.FromResult<FormDocumentActionTargetRow?>(new(id, "Recibo", 3, days));
            },
        }));
        var action = source.Definitions.Single(item => item.Key == FormDocumentActionSource.ReopenActionKey);
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
            var result = await source.ReviewAsync(new(action, id, 3, []), TestContext.Current.CancellationToken);
            Assert.True(result.IsSuccess);
            Assert.Equal(days is null, result.Value!.NeedsScreen);
            Assert.Equal("Recibo", result.Value.Target!.Label);
            if (expected is null) Assert.Null(result.Value.Effect);
            else Assert.Contains(expected, result.Value.Effect, StringComparison.Ordinal);
        }
        finally { CultureInfo.CurrentUICulture = previous; }
    }
}
