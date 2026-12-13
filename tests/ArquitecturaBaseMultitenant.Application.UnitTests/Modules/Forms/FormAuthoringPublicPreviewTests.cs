using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormAuthoringPublicPreviewTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Projects_public_enums_and_names_without_changing_sealed_content(bool canRead)
    {
        var catalog = Guid.NewGuid();
        var question = new FormQuestionResponse(Guid.NewGuid(), FormQuestionType.Choice, "Zona", null, true, null, null,
            null, null, catalog, null, []);
        var form = new FormAuthoringFormContent("Visita", "VIS", "Enviar", FormAudience.Employees, [question], [], null, null);
        var stored = FormAuthoringJson.Write(form);
        var proposal = new AssistantMessageProposalResponse(Guid.NewGuid(), AssistantProposalKind.Form, null, null, AssistantProposalState.New)
        {
            Content = stored,
            ChangedQuestionIds = [question.FieldId],
            CatalogNames = new Dictionary<Guid, string> { [catalog] = "Zonas" },
        };
        var authoring = new FormStructuredAuthoring(null!, null!, null!, null!, null!, null!);
        var available = new StructuredAuthoringAvailability(proposal.Id) { CanReadCatalogNames = canRead };

        var shown = proposal.PresentPublic(available, authoring);
        var wire = shown.Content!.Value;

        Assert.Equal("Employees", wire.GetProperty("audience").GetString());
        Assert.Equal("Choice", wire.GetProperty("questions")[0].GetProperty("type").GetString());
        Assert.Equal(canRead, wire.GetProperty("questions")[0].TryGetProperty("catalogName", out var name));
        if (canRead) Assert.Equal("Zonas", name.GetString());
        Assert.Equal("employees", stored.GetProperty("audience").GetString());
        Assert.Equal("choice", stored.GetProperty("questions")[0].GetProperty("type").GetString());
        Assert.False(stored.GetProperty("questions")[0].TryGetProperty("catalogName", out _));
        Assert.Equal(question.FieldId, Assert.Single(shown.ChangedQuestionIds!));
        Assert.Null(shown.CatalogNames);

        var revoked = proposal.PresentPublic(available with { Unavailable = StructuredAuthoringUnavailable.Permission }, authoring);
        Assert.Null(revoked.Content);
        Assert.Null(revoked.ChangedQuestionIds);
        Assert.Null(revoked.CatalogNames);
    }
}
