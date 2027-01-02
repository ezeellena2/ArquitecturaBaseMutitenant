using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

/// <summary>Qué se contesta junto: lo escrito de corrido, sin lo de antes ni lo que ya es de otra pregunta.</summary>
public sealed class WhatsAppPersonBurstPolicyTests
{
    private static readonly DateTime Now = new(2027, 1, 2, 12, 0, 0, DateTimeKind.Utc);
    private static readonly ConversationTurnMessage Trigger = new(Guid.CreateVersion7(), Now, true, ConversationInputKind.Text, "fin");

    [Fact]
    public void A_pause_separates_bursts_and_a_photo_in_the_middle_does_not() =>
        Assert.Equal(["tres", "dos", "fin"], Texts([Line(-30, "uno"), Line(-11, "tres"), Line(-7, null), Line(-3, "dos"), Line(2, "después")]));

    [Fact]
    public void It_never_lasts_more_than_a_burst() =>
        Assert.Equal(["b", "c", "d", "fin"], Texts([Line(-20, "x"), Line(-16, "b"), Line(-12, "c"), Line(-8, "d"), Line(-4, " ")]));

    [Fact]
    public void What_belongs_to_another_question_ends_it()
    {
        var asked = Line(-4, "anterior");
        Assert.Equal(["fin"], Texts([Line(-6, "antes"), asked], asked.Id));
    }

    [Fact]
    public void What_does_not_fit_stays_out_instead_of_being_cut() =>
        Assert.Equal(["corto", "fin"], Texts([Line(-4, new string('x', TextLimits.AssistantMessage)), Line(-2, "corto")]));

    private static WhatsAppInboundRow Line(int seconds, string? text) => new(Guid.CreateVersion7(), Now.AddSeconds(seconds), false, text);

    private static IEnumerable<string> Texts(WhatsAppInboundRow[] lines, params Guid[] asked) =>
        WhatsAppPersonBurstPolicy.Select(lines, Trigger, asked.ToHashSet()).Select(message => message.Text);
}
