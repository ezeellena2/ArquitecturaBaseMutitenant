using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>
/// Pruebas de los colaboradores internos compartidos de Forms: <see cref="FormCatalogFieldValues"/> y
/// <see cref="FormCatalogBatches"/>.
/// </summary>
public sealed class FormCatalogSharedHelpersTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void FormCatalogFieldValues_reads_option_ids_detects_blank_and_builds_unique_keys()
    {
        var id = Guid.CreateVersion7();
        var validId = JsonSerializer.SerializeToElement(id.ToString("D"));
        var emptyId = JsonSerializer.SerializeToElement(Guid.Empty.ToString("D"));
        var invalidId = JsonSerializer.SerializeToElement("not-a-guid");
        var number = JsonSerializer.SerializeToElement(123);
        var blankString = JsonSerializer.SerializeToElement("   ");
        var nullElement = JsonSerializer.SerializeToElement<string?>(null);
        var textElement = JsonSerializer.SerializeToElement("  cuit-1 ");
        var trueElement = JsonSerializer.SerializeToElement(true);
        var falseElement = JsonSerializer.SerializeToElement(false);

        Assert.Equal(id, FormCatalogFieldValues.OptionIdOf(validId));
        Assert.Null(FormCatalogFieldValues.OptionIdOf(emptyId));
        Assert.Null(FormCatalogFieldValues.OptionIdOf(invalidId));
        Assert.Null(FormCatalogFieldValues.OptionIdOf(number));

        var map = new Dictionary<string, JsonElement> { ["zona"] = validId, ["vacia"] = emptyId };
        Assert.Equal(id, FormCatalogFieldValues.StoredOptionId(map, "zona"));
        Assert.Null(FormCatalogFieldValues.StoredOptionId(map, "vacia"));
        Assert.Null(FormCatalogFieldValues.StoredOptionId(map, "otra"));

        Assert.True(FormCatalogFieldValues.IsBlank(null));
        Assert.True(FormCatalogFieldValues.IsBlank(default(JsonElement)));
        Assert.True(FormCatalogFieldValues.IsBlank(nullElement));
        Assert.True(FormCatalogFieldValues.IsBlank(blankString));
        Assert.False(FormCatalogFieldValues.IsBlank(textElement));
        Assert.False(FormCatalogFieldValues.IsBlank(falseElement));

        // Lo que escribe System.Text.Json (escapado) y lo que devuelve Postgres (sin escapar) dicen lo mismo con otro JSON.
        var escaped = JsonSerializer.SerializeToElement("Córdoba & Cía + 'Sur'");
        using var storedDoc = JsonDocument.Parse("""{"v": "Córdoba & Cía + 'Sur'"}""");
        var unescaped = storedDoc.RootElement.GetProperty("v");
        Assert.NotEqual(escaped.GetRawText(), unescaped.GetRawText());
        Assert.True(FormCatalogFieldValues.SameValue(escaped, unescaped));
        Assert.True(FormCatalogFieldValues.SameValue(unescaped, escaped));
        Assert.False(FormCatalogFieldValues.SameValue(unescaped, textElement));
        Assert.True(FormCatalogFieldValues.SameValue(trueElement, JsonSerializer.SerializeToElement(true)));
        Assert.False(FormCatalogFieldValues.SameValue(trueElement, falseElement));

        Assert.Equal("CUIT-1", FormCatalogFieldValues.UniqueKeyOf(textElement));
        Assert.Equal("TRUE", FormCatalogFieldValues.UniqueKeyOf(trueElement));
        Assert.Equal("FALSE", FormCatalogFieldValues.UniqueKeyOf(falseElement));
        Assert.Null(FormCatalogFieldValues.UniqueKeyOf(blankString));
        Assert.Null(FormCatalogFieldValues.UniqueKeyOf(nullElement));
    }

    [Fact]
    public async Task FormCatalogBatches_advances_cursor_by_last_position_until_partial_or_empty_batch()
    {
        (int Position, string Value)[] items = [(10, "a"), (20, "b"), (35, "c"), (40, "d"), (55, "e")];
        var cursors = new List<int?>();

        var all = await FormCatalogBatches.ReadAllAsync(
            batchSize: 2,
            readBatch: (after, size, _) =>
            {
                cursors.Add(after);
                IReadOnlyList<(int Position, string Value)> batch = [.. items.Where(item => after is null || item.Position > after).Take(size)];
                return Task.FromResult(batch);
            },
            positionOf: item => item.Position,
            Ct);

        Assert.Equal(items, all);
        Assert.Equal([null, 20, 40], cursors);
    }

    [Fact]
    public async Task FormCatalogBatches_StreamAsync_stops_cleanly_when_final_batch_is_empty()
    {
        (int Position, string Value)[] items = [(1, "a"), (2, "b")];
        var yielded = new List<int>();

        await foreach (var batch in FormCatalogBatches.StreamAsync(
            batchSize: 2,
            readBatch: (after, size, _) =>
            {
                IReadOnlyList<(int Position, string Value)> slice = [.. items.Where(item => after is null || item.Position > after).Take(size)];
                return Task.FromResult(slice);
            },
            positionOf: item => item.Position,
            Ct))
        {
            yielded.Add(batch.Count);
        }

        Assert.Equal([2], yielded);
    }
}
