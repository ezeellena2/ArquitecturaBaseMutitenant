using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

/// <summary>El nombre completo y la opción elegida prevalecen sobre el emoji en cada superficie del canal.</summary>
public sealed class WhatsAppFormLabelBuilderTests
{
    private const string Icon = "👩🏽‍💻";

    [Theory]
    [InlineData("es-AR", false)]
    [InlineData("en-US", false)]
    [InlineData("es-AR", true)]
    [InlineData("en-US", true)]
    public void Choice_titles_obey_their_own_limit_without_renumbering(string culture, bool list)
    {
        var limit = list ? WhatsAppOutboundMessage.MaxListRowTitle : WhatsAppOutboundMessage.MaxListButton;
        var name = new string('a', limit - Icon.Length - 1);
        var message = new StructuredDocumentMessage(Guid.NewGuid(), list
            ? StructuredDocumentMessageKind.ChooseUnknown : StructuredDocumentMessageKind.ChooseRecognition, [name, name + "b"])
        { ChoiceIcons = [Icon, Icon] };
        var options = WhatsAppFormLabelBuilder.Options(message, list, culture)!;
        Assert.Equal([Icon + " " + name, name + "b", WhatsAppTexts.Get("Document.Other", culture)], options.Select(row => row.Title));
        Assert.Equal(new[] { 1, 2, 0 }.Select(i => WhatsAppDocumentChoicePayload.Create(message.DocumentId, i)), options.Select(row => row.Id));
        var longName = new string('z', limit - 1);
        var clipped = message with { Choices = [longName + Icon, name], ChoiceIcons = [Icon, null] };
        Assert.Equal(longName, WhatsAppFormLabelBuilder.Options(clipped, list, culture)![0].Title);
        Assert.Equal(name, WhatsAppFormLabelBuilder.Options(message with { ChoiceIcons = null }, list, culture)![0].Title);
        Assert.Equal(name, WhatsAppFormLabelBuilder.Options(message with { ChoiceIcons = [Icon] }, list, culture)![0].Title);
    }

    [Theory]
    [InlineData("es-AR")]
    [InlineData("en-US")]
    public void Spreadsheet_and_prefill_include_all_variables_before_deciding_on_the_icon(string culture)
    {
        var row = new StructuredDocumentBatchRow(2, 12);
        const string Name = "Pedidos";
        const string Explanation = "Detalle";
        var plain = WhatsAppFormLabelBuilder.Spreadsheet(culture, row, Name, null, Explanation);
        var space = WhatsAppTextLimits.FlowMessageBody - plain.Length - Icon.Length - 1;
        var note = Explanation + new string('x', space);
        var exact = WhatsAppFormLabelBuilder.Spreadsheet(culture, row, Name, Icon, note);
        Assert.Equal(WhatsAppTextLimits.FlowMessageBody, exact.Length);
        Assert.Contains(Icon + " " + Name, exact, StringComparison.Ordinal);
        Assert.Equal(plain + new string('x', space + 1), WhatsAppFormLabelBuilder.Spreadsheet(culture, row, Name, Icon, note + "x"));
        var length = WhatsAppFormLabelBuilder.Prefill(culture, "x", Name, null).Length;
        var fields = new string('x', WhatsAppTextLimits.FlowMessageBody - length - Icon.Length);
        var filled = WhatsAppFormLabelBuilder.Prefill(culture, fields, Name, Icon);
        Assert.Equal(WhatsAppTextLimits.FlowMessageBody, filled.Length);
        Assert.Contains(Icon + " " + Name, filled, StringComparison.Ordinal);
        Assert.Equal(WhatsAppFormLabelBuilder.Prefill(culture, fields + "x", Name, null),
            WhatsAppFormLabelBuilder.Prefill(culture, fields + "x", Name, Icon));
    }

    [Theory]
    [InlineData("es-AR", false)]
    [InlineData("en-US", false)]
    [InlineData("es-AR", true)]
    [InlineData("en-US", true)]
    public void Localized_flow_preserves_the_full_name_and_explanation(string culture, bool assistant)
    {
        var note = assistant ? "Detalle" : null;
        string Body(string name, string? icon) => WhatsAppFormLabelBuilder.Message(culture, name, icon, assistant, note);
        var available = WhatsAppTextLimits.FlowMessageBody - Body("X", null).Length + 1;
        var exact = new string('n', available - Icon.Length - 1);
        var rendered = Body(exact, Icon);
        Assert.Equal(WhatsAppTextLimits.FlowMessageBody, rendered.Length);
        Assert.Contains(Icon + " " + exact, rendered, StringComparison.Ordinal);
        var longer = exact + "n";
        var fallback = Body(longer, Icon);
        Assert.Equal(Body(longer, null), fallback);
        Assert.Contains(longer, fallback, StringComparison.Ordinal);
        if (note is not null) Assert.EndsWith("\n" + note, fallback, StringComparison.Ordinal);
    }
}
