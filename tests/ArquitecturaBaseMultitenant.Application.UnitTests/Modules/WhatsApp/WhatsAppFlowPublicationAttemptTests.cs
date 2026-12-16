using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed class WhatsAppFlowPublicationAttemptTests
{
    [Theory]
    [InlineData(WhatsAppFlowPublicationStep.Create)]
    [InlineData(WhatsAppFlowPublicationStep.Upload)]
    [InlineData(WhatsAppFlowPublicationStep.Publish)]
    public async Task A_copy_that_loses_the_step_does_not_post_or_mark_the_publication_as_failed(WhatsAppFlowPublicationStep step)
    {
        var question = new StructuredFormQuestion(Guid.NewGuid(), StructuredQuestionType.ShortText, "Cliente", null,
            true, 100, null, null, null, null, null, []);
        var versionId = Guid.NewGuid();
        var version = new StructuredFormVersion(Guid.NewGuid(), versionId, 1, "VIS", "Visita", StructuredFormAudience.Both,
            "Enviar", [question], [], new string('a', 64));
        var built = WhatsAppFlowBuilder.BuildPublishedProfile(version);
        var row = new WhatsAppFlowBindingRow(Guid.NewGuid(), Guid.NewGuid(), versionId, "waba",
            step == WhatsAppFlowPublicationStep.Create ? null : "998877", "Visita", step, WhatsAppFlowBindingState.Accepted,
            built.Profile, built.FlowJsonHash, built.FieldMapJson, null);

        // Después de leer Accepted la otra copia toma el paso. El doble rechaza cualquier POST o cierre inesperado.
        var channel = new WhatsAppStructuredFormChannel(
            InterfaceStub.Of<IWhatsAppChannelReader>(new()
            {
                ["ListTemplateAccountsAsync"] = _ => Task.FromResult<IReadOnlyList<WhatsAppTemplateAccountRow>>(
                    [new(Guid.NewGuid(), row.WabaId, [1])]),
            }),
            InterfaceStub.Of<IWhatsAppTokenProtector>(new() { ["TryUnprotect"] = _ => "test" }),
            InterfaceStub.Of<IWhatsAppFlowClient>(new()
            {
                ["CheckWabaPhonesAsync"] = _ => Task.FromResult(new WhatsAppFlowAccountCheckResult(WhatsAppFlowHttpOutcome.Success)),
            }),
            InterfaceStub.Of<IWhatsAppFlowBindingReader>([]),
            InterfaceStub.Of<IWhatsAppFlowPublicationService>(new()
            {
                ["PrepareAsync"] = _ => Task.FromResult(Result.Success<IReadOnlyList<WhatsAppFlowBindingRow>>([row])),
                ["BeginStepAsync"] = _ => Task.FromResult(Result.Failure(Error.Conflict("WhatsApp.Flow.BindingClosed", "Stale step."))),
            }),
            InterfaceStub.Of<IWhatsAppFlowSessionReader>([]), TimeProvider.System);

        var outcome = await channel.PublishAsync(new StructuredPublicationRequest(row.PublicationId, version),
            TestContext.Current.CancellationToken);
        Assert.Equal(StructuredPublicationState.Pending, outcome.State);
    }
}
