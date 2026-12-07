using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>
/// Las acciones de un formulario (E17, B13): dar de baja uno publicado y borrar uno sin respuestas, nombrado por su nombre entre
/// los activos y los dados de baja. Lo que la pantalla no deja (un borrador o uno ya dado de baja, uno con respuestas) vuelve al
/// modelo con su código, y una propuesta guardada deja de resolver cuando ya no se le aplica: así se sabe que se guardó.
/// </summary>
public sealed class FormDefinitionActionSourceTests
{
    private static readonly AssistantActionDefinition Deactivate = FormDefinitionActionSource.Actions.Single(action => action.Id == "forms.deactivate");
    private static readonly AssistantActionDefinition Remove = FormDefinitionActionSource.Actions.Single(action => action.Id == "forms.remove");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Deactivating_resolves_a_published_form_by_its_name_with_the_version_it_shows()
    {
        var reclamos = Form("Reclamos", published: true, version: 7);
        var source = Source(reclamos, Form("Consultas", published: true));

        var resolved = await source.ResolveAsync(new AssistantActionDraft(Deactivate, "reclamos", []), Ct);

        Assert.True(resolved.IsSuccess, resolved.IsFailure ? resolved.Error.Code : null);
        Assert.Equal((reclamos.Id, (uint?)7), (resolved.Value.TargetId, resolved.Value.BaseVersion));
        var review = await source.ReviewAsync(resolved.Value, Ct);
        Assert.True(review.IsSuccess, review.IsFailure ? review.Error.Code : null);
        Assert.Equal(new AssistantActionTargetView(reclamos.Id, "Reclamos", 7), review.Value.Target);
        Assert.Empty(review.Value.Values);
        Assert.True((await source.ValidateAsync(resolved.Value, Ct)).IsSuccess);
    }

    [Theory]
    [InlineData("Borrador", FormDefinitionErrors.NotPublishedCode)]
    [InlineData("De baja", FormDefinitionErrors.AlreadyDeactivatedCode)]
    [InlineData("Reclamo", FormDefinitionErrors.AmbiguousCode)]
    [InlineData("Otra cosa", FormDefinitionErrors.NotFoundCode)]
    public async Task Deactivating_what_the_screen_does_not_offer_goes_back_to_the_model_with_its_code(string target, string code)
    {
        var source = Source(Form("Borrador", published: false), Form("De baja", published: true, deactivated: true),
            Form("Reclamos", published: true), Form("Reclamos mayoristas", published: true));

        var resolved = await source.ResolveAsync(new AssistantActionDraft(Deactivate, target, []), Ct);

        Assert.True(resolved.IsFailure);
        Assert.Equal([code], Assert.Single(Assert.IsType<ValidationError>(resolved.Error).Errors, error => error.Key == "target").Value);
    }

    [Fact]
    public async Task A_value_the_screen_does_not_show_is_rejected()
    {
        var source = Source(Form("Reclamos", published: true));

        var resolved = await source.ResolveAsync(new AssistantActionDraft(Deactivate, "Reclamos",
            [new AssistantActionInput("reason", JsonSerializer.SerializeToElement("porque sí"))]), Ct);

        Assert.True(resolved.IsFailure);
        Assert.Contains("reason", Assert.IsType<ValidationError>(resolved.Error).Errors.Keys);
    }

    [Fact]
    public async Task Removing_finds_a_deactivated_form_and_refuses_one_with_responses()
    {
        var deactivated = Form("Encuesta vieja", published: true, deactivated: true, version: 3);
        var source = Source(deactivated, Form("Pedidos", published: true, records: 12));

        var resolved = await source.ResolveAsync(new AssistantActionDraft(Remove, "Encuesta vieja", []), Ct);
        var withRecords = await source.ResolveAsync(new AssistantActionDraft(Remove, "Pedidos", []), Ct);

        Assert.True(resolved.IsSuccess, resolved.IsFailure ? resolved.Error.Code : null);
        Assert.Equal((deactivated.Id, (uint?)3), (resolved.Value.TargetId, resolved.Value.BaseVersion));
        Assert.Equal([FormDefinitionErrors.HasRecordsCode],
            Assert.Single(Assert.IsType<ValidationError>(withRecords.Error).Errors, error => error.Key == "target").Value);
    }

    // Después de guardar, el destino ya no resuelve: dado de baja, o borrado.
    [Fact]
    public async Task A_saved_proposal_no_longer_resolves_once_it_applies()
    {
        var reclamos = Form("Reclamos", published: true);
        var forms = new List<FormStoredDetailRow> { reclamos };
        var source = new FormDefinitionActionSource(Reader(forms));
        var deactivation = new AssistantActionResolution(Deactivate, reclamos.Id, reclamos.Version, []);
        var removal = new AssistantActionResolution(Remove, reclamos.Id, reclamos.Version, []);

        forms[0] = reclamos with { DeactivatedAtUtc = new DateTime(2026, 12, 7, 10, 0, 0, DateTimeKind.Utc) };
        var afterDeactivation = await source.ReviewAsync(deactivation, Ct);
        forms.Clear();
        var afterRemoval = await source.ReviewAsync(removal, Ct);

        Assert.Equal(FormDefinitionErrors.NotFoundCode, afterDeactivation.Error.Code);
        Assert.Equal(FormDefinitionErrors.NotFoundCode, afterRemoval.Error.Code);
        Assert.Equal(["target"], Assert.IsType<ValidationError>((await source.ValidateAsync(removal, Ct)).Error).Errors.Keys);
    }

    private static FormDefinitionActionSource Source(params FormStoredDetailRow[] forms) => new(Reader([.. forms]));

    // El lector de formularios: busca por nombre entre los activos (All) o los dados de baja, y lee uno por id.
    private static IFormReader Reader(List<FormStoredDetailRow> forms) => InterfaceStub.Of<IFormReader>(new()
    {
        ["ListAsync"] = args =>
        {
            var request = (ListFormsRequest)args[0]!;
            FormSummaryResponse[] found = [.. forms
                .Where(form => (form.DeactivatedAtUtc is not null) == (request.Status == FormStatusFilter.Deactivated))
                .Where(form => request.Search is not { } search || form.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
                .Take(request.PageSize)
                .Select(Summary)];
            return Task.FromResult(new PagedResult<FormSummaryResponse>(found, 1, request.PageSize, found.Length));
        },
        ["FindAsync"] = args => Task.FromResult(forms.SingleOrDefault(form => form.Id == (Guid)args[0]!)),
    });

    private static FormSummaryResponse Summary(FormStoredDetailRow form) => new(form.Id, form.Name, form.Prefix, form.Audience,
        form.ActiveVersion is null ? FormStatus.Draft : FormStatus.Published, 1, form.ModifiedAtUtc, form.ActiveVersion?.Number,
        form.ActiveVersion?.PublishedAtUtc, null, null, null, form.DeactivatedAtUtc, form.HasRecords, null, null);

    private static FormStoredDetailRow Form(string name, bool published, bool deactivated = false, int records = 0, uint version = 1)
    {
        var at = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        return new(Guid.NewGuid(), name, "FRM", published, FormAudience.Both, "{}",
            published ? new FormStoredActiveVersionRow(Guid.NewGuid(), 1, at) : null, null, at, null, version,
            deactivated ? at.AddDays(1) : null, deactivated ? Guid.NewGuid() : null, records);
    }
}
