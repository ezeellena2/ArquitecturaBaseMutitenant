using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Forms;

public sealed class FormPersonDataValuesTests
{
    private static readonly Guid Zone = Guid.CreateVersion7();
    private static readonly Guid Notes = Guid.CreateVersion7();
    private static readonly Guid Center = Guid.CreateVersion7();

    [Fact]
    public void A_delta_keeps_the_absent_values_and_null_clears_one()
    {
        var row = FormPersonDataValues.Create(Guid.CreateVersion7());
        Assert.Equal("{}", row.Values);
        Assert.IsAssignableFrom<ITenantOwned>(row);
        Assert.IsAssignableFrom<IVersioned>(row);

        Assert.True(row.Apply(new Dictionary<Guid, string?> { [Zone] = Center.ToString(), [Notes] = "Turno mañana" }));
        Assert.True(row.Apply(new Dictionary<Guid, string?> { [Notes] = null }));

        Assert.Equal(new Dictionary<Guid, string> { [Zone] = Center.ToString() }, row.ReadValues());
    }

    [Fact]
    public void Saving_the_same_values_does_not_touch_the_column()
    {
        var row = FormPersonDataValues.Create(Guid.CreateVersion7());
        row.Apply(new Dictionary<Guid, string?> { [Zone] = Center.ToString(), [Notes] = "Turno mañana" });
        var saved = row.Values;

        Assert.False(row.Apply(new Dictionary<Guid, string?> { [Notes] = "Turno mañana", [Guid.CreateVersion7()] = null }));
        Assert.False(row.Apply(new Dictionary<Guid, string?>()));
        Assert.Same(saved, row.Values);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void An_empty_or_too_long_value_is_a_bug_of_whoever_calls(string value)
    {
        var row = FormPersonDataValues.Create(Guid.CreateVersion7());

        Assert.Throws<ArgumentException>(() => row.Apply(new Dictionary<Guid, string?> { [Notes] = value }));
        Assert.Throws<ArgumentException>(() => row.Apply(new Dictionary<Guid, string?> { [Notes] = new string('a', 301) }));
        Assert.Throws<ArgumentException>(() => FormPersonDataValues.Create(Guid.Empty));
        Assert.Equal("{}", row.Values);
    }

    [Fact]
    public void A_recipient_filter_is_fixed_with_its_value_or_by_recipient_with_its_data_item()
    {
        var field = Guid.CreateVersion7();

        Assert.Equal(new FormRecipientFilter(field, FormRecipientFilterMode.Fixed, null, "frio"), FormRecipientFilter.Fixed(field, "frio"));
        Assert.Equal(new FormRecipientFilter(field, FormRecipientFilterMode.Recipient, Zone, null), FormRecipientFilter.Recipient(field, Zone));
        Assert.Throws<ArgumentException>(() => FormRecipientFilter.Fixed(field, " "));
        Assert.Throws<ArgumentException>(() => FormRecipientFilter.Fixed(Guid.Empty, "frio"));
        Assert.Throws<ArgumentException>(() => FormRecipientFilter.Recipient(field, Guid.Empty));
    }
}
