using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormDocumentOfferExplanationTests
{
    [Fact]
    public void The_explanation_is_saved_only_by_its_extraction_and_returned_only_for_the_same_offer()
    {
        var now = new DateTime(2026, 12, 12, 20, 0, 0, DateTimeKind.Utc);
        var definition = Guid.NewGuid();
        var version = Guid.NewGuid();
        var channel = Guid.NewGuid();
        var document = FormDocument.Receive(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), FormDocumentInbox.Customers,
            null, Guid.NewGuid(), now);
        var classification = JsonSerializer.Serialize(new StructuredDocumentClassification([definition], "Ejemplo ficticio", null),
            JsonSerializerOptions.Web);
        Assert.True(document.BeginRead("[]", now));
        Assert.True(document.FinishClassified(new string('a', 64), classification, [definition], null, now));
        var operation = Assert.IsType<Guid>(document.ChooseReadCandidate(definition, version, now));
        const string explanation = "Leí el importe y la fecha.";
        var sealedRead = FormDocumentReadingWriter.SealExplanation(document.Read, version, channel, now, explanation);

        Assert.False(document.FinishExtracted(Guid.NewGuid(), "[]", now, updatedRead: sealedRead));
        Assert.Equal(classification, document.Read);
        Assert.True(document.FinishExtracted(operation, "[]", now, updatedRead: sealedRead));

        Assert.Equal("Ejemplo ficticio", FormDocumentReadingWriter.ReadClassification(document.Read)?.ReadText);
        Assert.Equal(explanation, FormDocumentOfferSource.ExplanationOf(document.Read, version, channel, now));
        Assert.Null(FormDocumentOfferSource.ExplanationOf(document.Read, Guid.NewGuid(), channel, now));
        Assert.Null(FormDocumentOfferSource.ExplanationOf(document.Read, version, Guid.NewGuid(), now));
        Assert.Null(FormDocumentOfferSource.ExplanationOf(document.Read, version, channel, now.AddSeconds(1)));
        Assert.Null(FormDocumentOfferSource.ExplanationOf(classification, version, channel, now));
    }
}
