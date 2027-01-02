using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

/// <summary>Lo que escribe la persona señala una sola opción de las que se le mostraron, o ninguna.</summary>
public sealed class WhatsAppPersonChoiceTests
{
    private static readonly LinkedPersonChoice[] Companies =
        [new(Guid.NewGuid(), "Delta Norte S.A."), new(Guid.NewGuid(), "Delta Sur S.R.L."), new(Guid.NewGuid(), "Panadería Ñandú")];

    [Theory]
    [InlineData("1", 0)]
    [InlineData(" norte ", 0)]
    [InlineData("¿Delta Sur?", 1)]
    [InlineData("PANADERIA", 2)]
    [InlineData("Delta Norte S.A.", 0)]
    public void A_number_or_a_name_that_points_to_one_option_chooses_it(string text, int expected) =>
        Assert.Equal(Companies[expected], WhatsAppPersonContextResolver.Choose(Companies, text));

    [Theory]
    [InlineData("0")]
    [InlineData("4")]
    [InlineData("delta")]
    [InlineData("s")]
    [InlineData("¿Cuántas facturas vencen hoy?")]
    public void An_ambiguous_or_foreign_text_is_another_message(string text) => Assert.Null(WhatsAppPersonContextResolver.Choose(Companies, text));

    [Theory]
    [InlineData("no")]
    [InlineData("si")]
    [InlineData("nor")]
    public void Part_of_a_word_never_chooses(string text) =>
        Assert.Null(WhatsAppPersonContextResolver.Choose([new(Guid.NewGuid(), "Norte"), new(Guid.NewGuid(), "Sigma")], text));

    [Theory]
    [InlineData(1024, 3, false)]
    [InlineData(1025, 3, true)]
    [InlineData(20, 11, true)]
    public void Options_that_do_not_fit_as_buttons_are_listed_with_their_number(int length, int count, bool listed)
    {
        var choices = Enumerable.Range(1, count).Select(number => new LinkedPersonChoice(Guid.NewGuid(), $"Empresa {number}")).ToArray();
        var text = WhatsAppPersonTextBuilder.Offer(new string('x', length), choices);
        Assert.Equal(listed ? 0 : count, text.Choices.Count);
        Assert.Equal(listed, text.Phone.EndsWith($"\n{count}. Empresa {count}", StringComparison.Ordinal));
        Assert.Equal(choices[1], WhatsAppPersonContextResolver.Choose(choices, "2"));
    }

    [Fact]
    public void Titles_that_look_the_same_after_cutting_them_carry_their_number()
    {
        LinkedPersonChoice[] similar = [new(Guid.NewGuid(), "Distribuidora del Litoral Norte"), new(Guid.NewGuid(), "Distribuidora del Litoral Sur")];
        var titles = WhatsAppPersonTextBuilder.Titles(similar, 20);
        Assert.Equal(2, titles.Distinct().Count());
        Assert.All(titles, title => Assert.InRange(title.Length, 1, 20));
        Assert.Equal(similar[1], WhatsAppPersonContextResolver.Choose(similar, titles[1]));
    }
}
