using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Forms;

public sealed class FormTemplateTests
{
    private static readonly DateTime FirstPublicationUtc = DateTime.UnixEpoch.AddDays(1);

    [Fact]
    public void The_first_publish_seals_the_draft_and_an_unchanged_republication_keeps_the_version()
    {
        var category = Guid.CreateVersion7();
        var operatorId = Guid.CreateVersion7();
        var template = FormTemplate.Create("  Visita a cliente  ", category).Value;
        Assert.Equal("Visita a cliente", template.Name);
        Assert.Equal(FormTemplateState.Draft, template.State);
        Assert.True(template.HasUnpublishedChanges);
        Assert.Equal(FormTemplateErrors.NotPublished, template.Retire("Retiro previo", operatorId, FirstPublicationUtc).Error);
        Assert.Equal(FormTemplateErrors.ReasonRequired, template.Publish(null, " ", operatorId, FirstPublicationUtc).Error);

        var first = template.Publish(null, " Primera publicación ", operatorId, FirstPublicationUtc).Value;
        var sealedVersion = Assert.IsType<FormTemplateVersion>(first.VersionToAdd);
        Assert.Equal(1, first.Number);
        Assert.Equal("Primera publicación", sealedVersion.Reason);
        Assert.Equal(operatorId, sealedVersion.PublishedByUserId);
        Assert.Equal(sealedVersion.Id, template.PublishedVersionId);
        Assert.False(template.HasUnpublishedChanges);
        Assert.Equal(FormTemplateState.Published, template.State);
        Assert.Equal(FormTemplateErrors.NothingToPublish,
            template.Publish(sealedVersion, "El mismo borrador", operatorId, FirstPublicationUtc).Error);

        var retirementUtc = FirstPublicationUtc.AddDays(1);
        Assert.True(template.Retire(" Cambio de política ", operatorId, retirementUtc).IsSuccess);
        Assert.Equal(FormTemplateState.Retired, template.State);
        Assert.Equal(retirementUtc, template.RetiredAtUtc);
        Assert.Equal(operatorId, template.RetiredByUserId);
        Assert.Equal("Cambio de política", template.RetirementReason);
        Assert.Equal(sealedVersion.Id, template.PublishedVersionId);

        var republishedAtUtc = retirementUtc.AddDays(1);
        var republished = template.Republish(sealedVersion, "La volvemos a ofrecer", operatorId, republishedAtUtc).Value;
        Assert.Equal(FormTemplateState.Published, template.State);
        Assert.Equal(sealedVersion.Number, republished.Number);
        Assert.Null(republished.VersionToAdd);
        Assert.Equal(sealedVersion.Id, template.PublishedVersionId);
        Assert.Equal(republishedAtUtc, template.LastPublishedAtUtc);
        Assert.Equal(FirstPublicationUtc, sealedVersion.PublishedAtUtc);
        Assert.Null(template.RetiredAtUtc);
        Assert.Null(template.RetirementReason);
    }

    [Fact]
    public void Changing_a_package_marks_the_draft_and_reverting_it_clears_the_flag_without_a_new_version()
    {
        var category = Guid.CreateVersion7();
        var operatorId = Guid.CreateVersion7();
        var template = FormTemplate.Create("Visita", category).Value;
        var draft = FormTemplatePackage.Read("""
            {"format":1,"name":"Visita","catalogs":[{"name":"Precio","items":[{"value":12.0,"code":"A"}]}]}
            """);
        Assert.True(template.SaveDraft(draft, category, null, FirstPublicationUtc).IsSuccess);
        var published = Assert.IsType<FormTemplateVersion>(template.Publish(null, "Primera versión", operatorId, FirstPublicationUtc)
            .Value.VersionToAdd);

        var changed = FormTemplatePackage.Read("""{"format":1,"name":"Visita anual"}""");
        Assert.True(template.SaveDraft(changed, category, published, FirstPublicationUtc).IsSuccess);
        Assert.True(template.HasUnpublishedChanges);
        Assert.Equal(2, template.NextVersionNumber(published));
        Assert.Equal("Visita", published.Name);

        var reordered = FormTemplatePackage.Read("""
            {"catalogs":[{"items":[{"code":"A","value":12}],"name":"Precio"}],"name":"Visita","format":1}
            """);
        Assert.Equal(draft.ContentHash, reordered.ContentHash);
        Assert.True(template.SaveDraft(reordered, category, published, FirstPublicationUtc).IsSuccess);
        Assert.False(template.HasUnpublishedChanges);
        Assert.Equal(1, template.NextVersionNumber(published));

        Assert.True(template.SaveDraft(changed, category, published, FirstPublicationUtc).IsSuccess);
        Assert.True(template.Retire("Cambió el contenido", operatorId, FirstPublicationUtc.AddDays(1)).IsSuccess);
        var next = Assert.IsType<FormTemplateVersion>(template.Republish(published, "Nuevo contenido", operatorId,
            FirstPublicationUtc.AddDays(2)).Value.VersionToAdd);
        Assert.Equal(2, next.Number);
        Assert.Equal("Visita anual", next.Name);
        Assert.NotEqual(published.Id, next.Id);
        Assert.NotEqual(published.ContentHash, next.ContentHash);
    }

    [Fact]
    public void Publishing_and_retiring_keep_the_moment_the_draft_was_saved()
    {
        var category = Guid.CreateVersion7();
        var operatorId = Guid.CreateVersion7();
        var template = FormTemplate.Create("Visita", category).Value;
        Assert.Null(template.DraftSavedAtUtc);
        var saved = FirstPublicationUtc.AddHours(-1);
        Assert.True(template.SaveDraft(FormTemplatePackage.Read(template.Draft), category, null, saved).IsSuccess);
        Assert.True(template.Publish(null, "Primera versión", operatorId, FirstPublicationUtc).IsSuccess);
        Assert.True(template.Retire("Pausa", operatorId, FirstPublicationUtc.AddDays(1)).IsSuccess);

        Assert.Equal(saved, template.DraftSavedAtUtc);
    }

    [Fact]
    public void Changing_only_the_category_requires_publishing_and_returning_to_the_original_clears_the_flag()
    {
        var original = Guid.CreateVersion7();
        var alternative = Guid.CreateVersion7();
        var operatorId = Guid.CreateVersion7();
        var template = FormTemplate.Create("Visita", original).Value;
        var draft = FormTemplatePackage.Read(template.Draft);
        var published = Assert.IsType<FormTemplateVersion>(template.Publish(null, "Primera versión", operatorId, FirstPublicationUtc)
            .Value.VersionToAdd);

        Assert.True(template.SaveDraft(draft, alternative, published, FirstPublicationUtc).IsSuccess);
        Assert.Equal(original, template.PublishedCategoryId);
        Assert.True(template.HasUnpublishedChanges);
        Assert.Equal(2, template.NextVersionNumber(published));

        Assert.True(template.SaveDraft(draft, original, published, FirstPublicationUtc).IsSuccess);
        Assert.False(template.HasUnpublishedChanges);
        Assert.Equal(1, template.NextVersionNumber(published));

        Assert.True(template.SaveDraft(draft, alternative, published, FirstPublicationUtc).IsSuccess);
        Assert.Equal(2, template.Publish(published, "Nueva categoría", operatorId, FirstPublicationUtc.AddDays(1)).Value.Number);
        Assert.Equal(alternative, template.PublishedCategoryId);
        Assert.False(template.HasUnpublishedChanges);
    }

    [Fact]
    public void A_template_use_keeps_its_source_and_the_ordinary_form_copy_is_independent()
    {
        var templateId = Guid.CreateVersion7();
        var draft = FormDraft.Empty() with { AppOnly = true };
        var form = FormDefinition.CreateFromTemplate("Visita propia", "VIS", draft, templateId, 3).Value;
        Assert.False(form.AppOnly);
        Assert.False(form.ReadDraft().AppOnly);
        Assert.Equal(templateId, form.SourceTemplateId);
        Assert.Equal(3, form.SourceTemplateVersion);

        var duplicate = FormDefinition.CreateCopy("Copia", "VIS2", form.ReadDraft()).Value;
        Assert.Null(duplicate.SourceTemplateId);
        Assert.Null(duplicate.SourceTemplateVersion);
    }

    [Fact]
    public void Categories_trim_names_and_swap_positions_without_renumbering()
    {
        var first = FormTemplateCategory.Create("  Logística  ", 1).Value;
        var second = FormTemplateCategory.Create("Ventas", 3).Value;
        Assert.Equal("Logística", first.Name);
        Assert.Equal(FormTemplateErrors.Incomplete, first.Rename(" ").Error);
        Assert.True(first.Rename(" Operaciones ").IsSuccess);
        first.SwapPosition(second);
        Assert.Equal("Operaciones", first.Name);
        Assert.Equal(3, first.Position);
        Assert.Equal(1, second.Position);
    }
}
