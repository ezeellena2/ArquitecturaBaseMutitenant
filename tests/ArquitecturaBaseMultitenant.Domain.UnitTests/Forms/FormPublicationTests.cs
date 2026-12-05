using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Forms;

public sealed class FormPublicationTests
{
    private static readonly DateTime NowUtc = new(2026, 12, 3, 15, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Publication_transitions_through_preparing_activation_and_published_updating_active_version()
    {
        var definitionId = Guid.CreateVersion7();
        var versionId = Guid.CreateVersion7();
        var actorId = Guid.CreateVersion7();
        var state = FormDefinitionState.Create(definitionId);
        var publication = FormPublication.Create(definitionId, versionId, actorId, NowUtc);

        Assert.Equal(FormPublicationState.Accepted, publication.State);
        Assert.True(publication.IsOpen);
        Assert.IsAssignableFrom<ITenantOwned>(publication);
        Assert.IsAssignableFrom<IVersioned>(publication);
        Assert.False(typeof(IAuditable).IsAssignableFrom(typeof(FormPublication)));

        Assert.True(publication.BeginPreparing().IsSuccess);
        Assert.Equal(FormPublicationState.Preparing, publication.State);

        publication.SetFlowName("Visita a cliente · v1 · ab63a1f9");
        Assert.True(publication.MarkPublishing().IsSuccess);
        Assert.Equal(FormPublicationState.Publishing, publication.State);

        Assert.True(publication.PublishAndActivate(state, NowUtc.AddSeconds(10)).IsSuccess);
        Assert.Equal(FormPublicationState.Published, publication.State);
        Assert.False(publication.IsOpen);
        Assert.Equal(versionId, state.ActiveVersionId);
        Assert.Equal(NowUtc.AddSeconds(10), publication.CompletedAtUtc);
    }

    [Fact]
    public void Needs_review_resolves_once_as_published_or_failed_and_rejects_other_states()
    {
        var definitionId = Guid.CreateVersion7();
        var versionId = Guid.CreateVersion7();
        var actorId = Guid.CreateVersion7();
        var resolverId = Guid.CreateVersion7();
        var state = FormDefinitionState.Create(definitionId);
        var publication = FormPublication.Create(definitionId, versionId, actorId, NowUtc);

        // Fuera de NeedsReview devuelve NotResolvable.
        Assert.Equal(FormPublicationErrors.NotResolvable, publication.Resolve(published: true, state, resolverId, NowUtc).Error);

        Assert.True(publication.BeginPreparing().IsSuccess);
        Assert.True(publication.RequireReview("WhatsApp.Flow.Uncertain").IsSuccess);
        Assert.Equal(FormPublicationState.NeedsReview, publication.State);
        Assert.Equal(FormPublicationErrors.NotDiscardable, publication.Discard(resolverId, NowUtc).Error);

        Assert.True(publication.Resolve(published: true, state, resolverId, NowUtc.AddMinutes(2)).IsSuccess);
        Assert.Equal(FormPublicationState.Published, publication.State);
        Assert.Equal(versionId, state.ActiveVersionId);
        Assert.Equal(resolverId, publication.ResolvedByUserId);
        Assert.Equal(NowUtc.AddMinutes(2), publication.ResolvedAtUtc);

        // El segundo intento sobre una ya resuelta da NotResolvable.
        Assert.Equal(FormPublicationErrors.NotResolvable, publication.Resolve(published: false, state, resolverId, NowUtc.AddMinutes(3)).Error);

        // «No salió» la deja en Failed sin cambiar la versión activa.
        var secondVersionId = Guid.CreateVersion7();
        var failedReview = FormPublication.Create(definitionId, secondVersionId, actorId, NowUtc);
        Assert.True(failedReview.BeginPreparing().IsSuccess);
        Assert.True(failedReview.RequireReview(null).IsSuccess);
        Assert.True(failedReview.Resolve(published: false, state, resolverId, NowUtc.AddMinutes(4)).IsSuccess);
        Assert.Equal(FormPublicationState.Failed, failedReview.State);
        Assert.Equal(versionId, state.ActiveVersionId);
        Assert.Equal(resolverId, failedReview.ResolvedByUserId);
    }

    [Fact]
    public void Unconfirmed_can_be_discarded_and_other_states_reject_discard()
    {
        var definitionId = Guid.CreateVersion7();
        var versionId = Guid.CreateVersion7();
        var actorId = Guid.CreateVersion7();
        var discarderId = Guid.CreateVersion7();
        var publication = FormPublication.Create(definitionId, versionId, actorId, NowUtc);

        Assert.Equal(FormPublicationErrors.NotDiscardable, publication.Discard(discarderId, NowUtc).Error);

        Assert.True(publication.BeginPreparing().IsSuccess);
        Assert.True(publication.MarkUnconfirmed("WhatsApp.Flow.Uncertain").IsSuccess);
        Assert.Equal(FormPublicationState.Unconfirmed, publication.State);
        Assert.Equal(FormPublicationErrors.NotResolvable,
            publication.Resolve(published: true, FormDefinitionState.Create(definitionId), discarderId, NowUtc).Error);

        Assert.True(publication.Discard(discarderId, NowUtc.AddMinutes(1)).IsSuccess);
        Assert.Equal(FormPublicationState.Failed, publication.State);
        Assert.False(publication.IsOpen);
        Assert.Equal(discarderId, publication.ResolvedByUserId);
        Assert.Equal(NowUtc.AddMinutes(1), publication.ResolvedAtUtc);
        Assert.Equal(FormPublicationErrors.NotDiscardable, publication.Discard(discarderId, NowUtc.AddMinutes(2)).Error);
    }

    [Fact]
    public void Publication_work_claims_leases_and_backs_off_from_fifteen_seconds_up_to_fifteen_minutes()
    {
        var publicationId = Guid.CreateVersion7();
        var tenantId = Guid.CreateVersion7();
        var actorId = Guid.CreateVersion7();
        var work = FormPublicationWork.Create(publicationId, tenantId, actorId, "es-AR", "America/Argentina/Buenos_Aires");

        Assert.False(typeof(ITenantOwned).IsAssignableFrom(typeof(FormPublicationWork)));
        Assert.True(work.Claim(NowUtc, TimeSpan.FromMinutes(2)));
        Assert.Equal(FormPublicationWorkStatus.Running, work.Status);
        Assert.False(work.Claim(NowUtc.AddSeconds(30), TimeSpan.FromMinutes(2)));
        Assert.True(work.Claim(NowUtc.AddMinutes(2), TimeSpan.FromMinutes(2)));

        work.ScheduleNextCheck(NowUtc);
        Assert.Equal(1, work.Attempts);
        Assert.Equal(FormPublicationWorkStatus.Pending, work.Status);
        Assert.Equal(NowUtc.AddSeconds(15), work.NextCheckAtUtc);

        Assert.Equal(TimeSpan.FromSeconds(15), FormPublicationWork.NextDelay(1));
        Assert.Equal(TimeSpan.FromSeconds(30), FormPublicationWork.NextDelay(2));
        Assert.Equal(TimeSpan.FromMinutes(15), FormPublicationWork.NextDelay(10));
        Assert.Equal(TimeSpan.FromMinutes(15), FormPublicationWork.NextDelay(50));

        work.Complete();
        Assert.Equal(FormPublicationWorkStatus.Completed, work.Status);
        Assert.Null(work.LeaseExpiresAtUtc);
        Assert.Null(work.NextCheckAtUtc);
        Assert.False(work.Claim(NowUtc.AddHours(1), TimeSpan.FromMinutes(2)));
    }

    [Fact]
    public void Publication_work_is_held_only_by_the_claim_whose_last_lease_it_still_carries()
    {
        var work = FormPublicationWork.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), "es-AR",
            "America/Argentina/Buenos_Aires");
        Assert.True(work.Claim(NowUtc, TimeSpan.FromMinutes(2)));
        var claimed = work.LeaseExpiresAtUtc!.Value;
        Assert.True(work.IsHeldBy(claimed));
        Assert.True(work.IsLeasedAt(claimed.AddTicks(-1)));
        Assert.False(work.IsLeasedAt(claimed));

        // La renovación cambia el testigo: vale el último vencimiento, no el del reclamo.
        Assert.True(work.Renew(claimed, NowUtc.AddSeconds(40), TimeSpan.FromMinutes(2)));
        var renewed = work.LeaseExpiresAtUtc!.Value;
        Assert.False(work.IsHeldBy(claimed));
        Assert.True(work.IsHeldBy(renewed));

        // Vencido, otra copia la retoma: la primera ya no la tiene, ni después de que se cierre.
        Assert.True(work.Claim(renewed, TimeSpan.FromMinutes(2)));
        Assert.False(work.IsHeldBy(renewed));
        var reclaimed = work.LeaseExpiresAtUtc!.Value;
        work.Complete();
        Assert.False(work.IsHeldBy(reclaimed));
        Assert.False(work.IsLeasedAt(NowUtc));
    }

    [Fact]
    public void Form_records_and_typed_values_enforce_respondent_and_value_invariants()
    {
        var definitionId = Guid.CreateVersion7();
        var versionId = Guid.CreateVersion7();
        var memberUserId = Guid.CreateVersion7();
        var companyId = Guid.CreateVersion7();
        var contactId = Guid.CreateVersion7();

        var memberRecord = FormRecord.CreateMember(definitionId, versionId, 1, "whatsapp:s1", "whatsapp",
            memberUserId, [companyId], NowUtc, NowUtc.AddSeconds(1));
        Assert.Equal(FormRespondentKind.Member, memberRecord.RespondentKind);
        Assert.Equal(memberUserId, memberRecord.RespondentUserId);
        Assert.Null(memberRecord.RespondentContactId);
        Assert.Equal([companyId], memberRecord.RespondentCompanyIds);

        memberRecord.ForgetRespondent();
        Assert.Null(memberRecord.RespondentUserId);
        Assert.Equal(FormRespondentKind.Member, memberRecord.RespondentKind);

        var contactRecord = FormRecord.CreateContact(definitionId, versionId, 2, "whatsapp:s2", "whatsapp",
            contactId, NowUtc, NowUtc.AddSeconds(2));
        Assert.Equal(FormRespondentKind.Contact, contactRecord.RespondentKind);
        Assert.Equal(contactId, contactRecord.RespondentContactId);
        Assert.Null(contactRecord.RespondentUserId);
        Assert.Empty(contactRecord.RespondentCompanyIds);

        var fieldId = Guid.CreateVersion7();
        var choiceId = Guid.CreateVersion7();
        var catalogId = Guid.CreateVersion7();
        var textVal = FormRecordValue.ForText(memberRecord.Id, fieldId, FormQuestionType.ShortText, "Hola");
        var numberVal = FormRecordValue.ForNumber(memberRecord.Id, fieldId, 1234.56789m);
        var dateVal = FormRecordValue.ForDate(memberRecord.Id, fieldId, new DateOnly(2026, 12, 3));
        var boolVal = FormRecordValue.ForYesNo(memberRecord.Id, fieldId, false);
        var choiceVal = FormRecordValue.ForChoice(memberRecord.Id, fieldId, FormQuestionType.MultiChoice, 2,
            choiceId, "Opción", catalogId, "COD", "Detalle", "42", "[{\"key\":\"cuit\",\"value\":\"20123\"}]");

        Assert.Equal("Hola", textVal.TextValue);
        Assert.Equal(1234.56789m, numberVal.NumberValue);
        Assert.Throws<ArgumentOutOfRangeException>(() => FormRecordValue.ForNumber(memberRecord.Id, fieldId, 1_000_000_000_000_000_000m));
        Assert.Throws<ArgumentOutOfRangeException>(() => FormRecordValue.ForNumber(memberRecord.Id, fieldId, 0.12345678901m));
        Assert.Equal(new DateOnly(2026, 12, 3), dateVal.DateValue);
        Assert.Equal(false, boolVal.BoolValue);
        Assert.Equal((short)2, choiceVal.Position);
        Assert.Equal(choiceId, choiceVal.ChoiceId);
        Assert.Equal(catalogId, choiceVal.CatalogId);
    }
}
