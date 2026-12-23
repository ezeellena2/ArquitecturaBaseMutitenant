using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed class WhatsAppFlowPublicationAttemptTests
{
    [Theory]
    [InlineData(false, WhatsAppFlowHttpOutcome.Success, WhatsAppFlowRemoteStatus.Published)]
    [InlineData(true, WhatsAppFlowHttpOutcome.DefinitiveFailure, null)]
    [InlineData(true, WhatsAppFlowHttpOutcome.ValidationFailed, null)]
    [InlineData(false, WhatsAppFlowHttpOutcome.ValidationFailed, null)]
    [InlineData(false, WhatsAppFlowHttpOutcome.Uncertain, null)]
    [InlineData(true, WhatsAppFlowHttpOutcome.Success, WhatsAppFlowRemoteStatus.Pending)]
    [InlineData(false, WhatsAppFlowHttpOutcome.Success, WhatsAppFlowRemoteStatus.Draft)]
    [InlineData(true, WhatsAppFlowHttpOutcome.Success, WhatsAppFlowRemoteStatus.Published)]
    public async Task Concurrent_verifications_report_the_first_terminal_result_even_when_the_worker_returns_last(
        bool publishedFirst, WhatsAppFlowHttpOutcome lateOutcome, WhatsAppFlowRemoteStatus? lateStatus)
    {
        var now = TimeProvider.System.GetUtcNow().UtcDateTime;
        var binding = WhatsAppFlowBinding.Create(Guid.NewGuid(), Guid.NewGuid(), "7211", "Visita", WhatsAppFlowLimits.PrefillProfile,
            new string('a', 64), "[]", now);
        binding.RecordMetaFlowId("883002", now);
        binding.MarkUncertain(WhatsAppFlowPublicationStep.Publish, null, now);
        var row = new WhatsAppFlowBindingRow(binding.Id, binding.PublicationId, binding.VersionId, binding.WabaId, binding.MetaFlowId,
            binding.FlowName, binding.Step, binding.State, binding.Profile, binding.FlowJsonHash, binding.FieldMap, binding.ErrorCode);
        var repository = InterfaceStub.Of<IWhatsAppFlowBindingRepository>(new()
        {
            ["GetForUpdateAsync"] = _ => Task.FromResult(binding),
        });
        var service = new WhatsAppFlowPublicationService(repository, null!, null!, new FakeUnitOfWork(), TimeProvider.System,
            NullLogger<WhatsAppFlowPublicationService>.Instance);
        var workerReply = new TaskCompletionSource<WhatsAppFlowVerifyResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var manualReply = publishedFirst
            ? new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.Success, WhatsAppFlowRemoteStatus.Published, binding.FlowJsonHash)
            : new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.DefinitiveFailure, ErrorCode: WhatsAppErrors.FlowProviderRejectedCode);
        var calls = 0;
        var channel = new WhatsAppStructuredFormChannel(
            InterfaceStub.Of<IWhatsAppAccountReader>(new()
            {
                ["ListTemplateAccountsAsync"] = _ => Task.FromResult<IReadOnlyList<WhatsAppTemplateAccountRow>>(
                    [new(Guid.NewGuid(), binding.WabaId, [1])]),
            }),
            InterfaceStub.Of<IWhatsAppTokenProtector>(new() { ["TryUnprotect"] = _ => "test" }),
            InterfaceStub.Of<IWhatsAppFlowClient>(new()
            {
                ["VerifyAsync"] = _ => ++calls == 1 ? workerReply.Task : Task.FromResult(manualReply),
            }),
            InterfaceStub.Of<IWhatsAppFlowBindingReader>(new()
            {
                ["ListByPublicationAsync"] = _ => Task.FromResult<IReadOnlyList<WhatsAppFlowBindingRow>>([row]),
            }),
            service, null!, TimeProvider.System, resolution: null!);

        var ct = TestContext.Current.CancellationToken;
        var worker = channel.GetPublicationAsync(binding.PublicationId, ct);
        Assert.False(worker.IsCompleted);
        var manual = await channel.GetPublicationAsync(binding.PublicationId, ct);
        workerReply.SetResult(new(lateOutcome, lateStatus, publishedFirst ? new string('b', 64) : binding.FlowJsonHash));
        var late = await worker;
        Assert.Equal(publishedFirst ? StructuredPublicationState.Published : StructuredPublicationState.Failed, manual.State);
        Assert.Equal(manual.State, late.State);
        Assert.Equal(manual.ErrorCode, late.ErrorCode);
        Assert.False(late.RequiresReview);
        Assert.Empty(late.Issues);
        Assert.Equal(publishedFirst ? WhatsAppFlowBindingState.Published : WhatsAppFlowBindingState.Failed, binding.State);
        Assert.Equal(2, calls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Late_verification_does_not_reopen_a_resolved_binding(bool published)
    {
        var clock = TimeProvider.System;
        var now = clock.GetUtcNow().UtcDateTime;
        var binding = WhatsAppFlowBinding.Create(Guid.NewGuid(), Guid.NewGuid(), "7211", "Visita", WhatsAppFlowLimits.Profile,
            new string('a', 64), "[]", now);
        binding.RecordMetaFlowId("883002", now);
        if (published) binding.MarkPublished(now);
        else binding.MarkFailed(WhatsAppFlowPublicationStep.Publish, null, now);
        var repository = InterfaceStub.Of<IWhatsAppFlowBindingRepository>(new()
        {
            ["GetForUpdateAsync"] = _ => Task.FromResult(binding),
        });
        var service = new WhatsAppFlowPublicationService(repository, null!, null!, new FakeUnitOfWork(), clock,
            NullLogger<WhatsAppFlowPublicationService>.Instance);
        var late = new WhatsAppFlowStepCompletion(WhatsAppFlowPublicationStep.Verify, WhatsAppFlowBindingState.Uncertain);
        await service.CompleteStepAsync(binding.Id, late, TestContext.Current.CancellationToken);
        Assert.Equal(published ? WhatsAppFlowBindingState.Published : WhatsAppFlowBindingState.Failed, binding.State);
        Assert.True(binding.MayBePublishedInMeta);
    }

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
            InterfaceStub.Of<IWhatsAppFlowSessionReader>([]), TimeProvider.System, resolution: null!);

        var outcome = await channel.PublishAsync(new StructuredPublicationRequest(row.PublicationId, version),
            TestContext.Current.CancellationToken);
        Assert.Equal(StructuredPublicationState.Pending, outcome.State);
    }
}
