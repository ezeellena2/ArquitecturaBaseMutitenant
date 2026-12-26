using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Forms;

/// <summary>Un solo emoji, también los compuestos, y nunca texto: se ve en el menú de toda la organización.</summary>
public sealed class FormIconTests
{
    [Theory]
    [InlineData("📁")]
    [InlineData("📦")]
    [InlineData("🚚")]
    [InlineData("🏢")]
    [InlineData("🛠️")]
    [InlineData("1️⃣")]
    [InlineData("#️⃣")]
    [InlineData("❤️")]
    [InlineData("👨‍👩‍👧‍👦")]
    [InlineData("\u00A9\uFE0F")]
    [InlineData("\u00AE\uFE0F")]
    [InlineData("\u2122\uFE0F")]
    [InlineData("\u2139\uFE0F")]
    [InlineData("\u25FD")]
    [InlineData("\u25FE")]
    public void Accepts_valid_single_emojis(string icon) => Assert.True(FormIcon.IsValid(icon));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("A")]
    [InlineData("Ventas")]
    [InlineData("📁📦")]
    [InlineData("📁 ")]
    [InlineData("1")]
    [InlineData("->")]
    [InlineData("📁\0")]
    [InlineData("\u00A9")]
    [InlineData("\u00AE")]
    [InlineData("\u2122")]
    [InlineData("\u2139")]
    [InlineData("\u25FB")]
    [InlineData("A\uFE0F")]
    public void Rejects_non_emoji_empty_or_multiple_elements(string? icon) => Assert.False(FormIcon.IsValid(icon));

    [Fact]
    public void Rejects_strings_exceeding_max_length()
    {
        var oversized = "📁" + new string('\u200D', FormIcon.MaxLength);
        Assert.False(FormIcon.IsValid(oversized));
    }
}
