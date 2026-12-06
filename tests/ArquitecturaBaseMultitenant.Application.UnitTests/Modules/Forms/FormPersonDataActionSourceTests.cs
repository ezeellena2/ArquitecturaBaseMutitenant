using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.OrganizationUsers;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.Services.OrganizationUsers;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using FluentValidation;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>
/// Las acciones de los datos de las personas (B13 de la E16): el modelo nombra cada dato de una persona por su clave, la tarjeta y
/// la pestaña «Datos» lo leen por su identidad, y una opción de un catálogo se elige entre las activas de su fuente, con su duda
/// si hay varias parecidas. Un catálogo no va con un dato de texto.
/// </summary>
public sealed class FormPersonDataActionSourceTests
{
    private static readonly Guid Zones = Guid.NewGuid();
    private static readonly FormPersonDataActiveRow Zone = new(Guid.NewGuid(), "Zona", FormPersonDataType.Catalog, Zones, "zona");
    private static readonly FormPersonDataActiveRow File = new(Guid.NewGuid(), "Legajo", FormPersonDataType.Text, null, "legajo");
    private static readonly FormPersonDataChoiceRow North = new(Guid.NewGuid(), "Norte");
    private static readonly FormPersonDataChoiceRow NorthWest = new(Guid.NewGuid(), "Norte y oeste");
    private static readonly OrganizationUserRow Ana = new(Guid.NewGuid(), Guid.NewGuid(), "Ana Pérez", null, false,
        OrganizationUserState.Active, null, null, null, [], [], 3, new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc), null);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static AssistantActionDefinition Create => FormPersonDataActionSource.Actions.Single(action => action.Id == "formpersondata.create");

    private static AssistantActionDefinition Values => FormPersonDataActionSource.Actions.Single(action => action.Id == "formpersondata.values.edit");

    [Fact]
    public async Task The_fields_of_a_person_are_the_active_data_by_key_with_a_text_limit_and_a_catalog_as_a_record()
    {
        var fields = await Source().ReadTargetFieldsAsync(Values, "Ana", Ct);

        Assert.True(fields.IsSuccess, fields.IsFailure ? fields.Error.Code : null);
        Assert.Equal(["zona", "legajo"], fields.Value.Select(field => field.Name));
        Assert.Equal((AssistantActionFieldType.Record, (int?)null), (fields.Value[0].Type, fields.Value[0].MaxLength));
        Assert.Equal((AssistantActionFieldType.Text, (int?)FormsTextLimits.PersonDataText), (fields.Value[1].Type, fields.Value[1].MaxLength));
        Assert.All(fields.Value, field => Assert.False(field.Required));
    }

    [Fact]
    public async Task A_catalog_for_a_text_data_goes_back_to_the_model_without_reading_the_catalogs()
    {
        var draft = new AssistantActionDraft(Create, null,
        [
            new(FormPersonDataActionSource.NameField, Json("Legajo")),
            new(FormPersonDataActionSource.CodeField, Json("legajo")),
            new(FormPersonDataActionSource.TypeField, Json("Texto")),
            new(FormPersonDataActionSource.CatalogField, Json("Zonas")),
        ]);

        // El lector de catálogos no contesta ListCatalogsAsync: leerlo rompería la prueba.
        var resolved = await Source().ResolveAsync(draft, Ct);

        Assert.True(resolved.IsFailure);
        var errors = Assert.IsType<ValidationError>(resolved.Error).Errors;
        Assert.Equal([FormPersonDataErrors.SourceInvalidCode], Assert.Single(errors, error => error.Key == FormPersonDataActionSource.CatalogField).Value);
        Assert.Single(errors);
    }

    [Fact]
    public async Task The_values_resolve_by_the_identity_of_each_data_and_an_option_among_similar_ones_is_doubtful()
    {
        var source = Source();
        var draft = new AssistantActionDraft(Values, "Ana", [new("zona", Json("norte")), new("legajo", Json("  A-12  "))]);

        var resolved = await source.ResolveAsync(draft, Ct);

        Assert.True(resolved.IsSuccess, resolved.IsFailure ? resolved.Error.Code : null);
        Assert.Equal((Ana.MemberId, (uint?)5), (resolved.Value.TargetId, resolved.Value.BaseVersion));
        Assert.Equal([Zone.Id.ToString("D"), File.Id.ToString("D")], resolved.Value.Values.Select(value => value.Field));
        // «Norte» es la igual, y «Norte y oeste» también se parece: queda la igual y la persona la revisa.
        Assert.Equal((North.Id.ToString("D"), AssistantActionDoubts.Similar),
            (resolved.Value.Values[0].Resolved!.Value.GetString(), resolved.Value.Values[0].Doubt));
        Assert.Equal("A-12", resolved.Value.Values[1].Resolved!.Value.GetString());
        Assert.Equal([Ana.UserId!.Value], resolved.Value.SubjectUserIds);

        var review = await source.ReviewAsync(resolved.Value, Ct);

        Assert.True(review.IsSuccess, review.IsFailure ? review.Error.Code : null);
        Assert.Equal((Ana.MemberId, "Ana Pérez", 5u), (review.Value.Target!.Id, review.Value.Target.Label, review.Value.Target.Version));
        var zone = review.Value.Values[0];
        Assert.Equal((Zone.Id.ToString("D"), North.Id.ToString("D"), "Norte"), (zone.Field, zone.Value.GetString(), zone.Label));
        Assert.True((await source.ValidateAsync(resolved.Value, Ct)).IsSuccess);
    }

    [Fact]
    public async Task A_blank_value_clears_the_data_and_an_unknown_key_goes_back_to_the_model()
    {
        var source = Source();

        var cleared = await source.ResolveAsync(new AssistantActionDraft(Values, "Ana", [new("legajo", Json("   "))]), Ct);
        var unknown = await source.ResolveAsync(new AssistantActionDraft(Values, "Ana", [new("sucursal", Json("Centro"))]), Ct);

        Assert.True(cleared.IsSuccess, cleared.IsFailure ? cleared.Error.Code : null);
        Assert.Equal(JsonValueKind.Null, Assert.Single(cleared.Value.Values).Resolved!.Value.ValueKind);
        var errors = Assert.IsType<ValidationError>(unknown.Error).Errors;
        Assert.Equal([FormPersonDataErrors.ValueInvalidCode], Assert.Single(errors, error => error.Key == "sucursal").Value);
    }

    [Fact]
    public async Task An_option_that_was_deactivated_after_the_proposal_is_refused_unless_the_person_already_had_it()
    {
        var resolution = new AssistantActionResolution(Values, Ana.MemberId, 5,
            [new(Zone.Id.ToString("D"), Json("Norte"), Json(North.Id.ToString("D")), null)]);

        var refused = await Source(northActive: false).ValidateAsync(resolution, Ct);
        var kept = await Source(northActive: false, stored: North.Id).ValidateAsync(resolution, Ct);

        var errors = Assert.IsType<ValidationError>(refused.Error).Errors;
        Assert.Equal([FormPersonDataErrors.ValueInvalidCode], Assert.Single(errors, error => error.Key == "zona").Value);
        Assert.True(kept.IsSuccess, kept.IsFailure ? kept.Error.Code : null);
    }

    private static JsonElement Json(string value) => JsonSerializer.SerializeToElement(value);

    private static FormPersonDataActionSource Source(bool northActive = true, Guid? stored = null)
    {
        IReadOnlyList<FormPersonDataActiveRow> active = [Zone, File];
        var values = stored is { } id
            ? new Dictionary<Guid, FormPersonDataValueResponse> { [Zone.Id] = new(id.ToString("D"), "Norte", !northActive) }
            : [];
        var personData = InterfaceStub.Of<IFormPersonDataReader>(new()
        {
            [nameof(IFormPersonDataReader.ListActiveAsync)] = _ => Task.FromResult(active),
            [nameof(IFormPersonDataReader.FindMemberAsync)] = args => Task.FromResult<FormMemberPersonDataResponse?>(
                (Guid)args[0]! == Ana.MemberId ? new([], values, 5) : null),
            [nameof(IFormPersonDataReader.ListChoicesAsync)] = args =>
            {
                FormPersonDataChoiceRow[] found = (Guid)args[0]! == Zones ? [North, NorthWest] : [];
                return Task.FromResult(new PagedResult<FormPersonDataChoiceRow>(found, 1, AssistantActionLimits.Candidates, found.Length));
            },
        });
        var catalogs = InterfaceStub.Of<IFormCatalogReader>(new()
        {
            [nameof(IFormCatalogReader.ListOptionsByIdsAsync)] = args => Task.FromResult<IReadOnlyList<FormCatalogOptionRow>>(
                [.. ((IReadOnlyCollection<Guid>)args[1]!).Where(id => id == North.Id).Select(id => new FormCatalogOptionRow(id, "N", "n", "Norte", 0, northActive))]),
        });
        var users = InterfaceStub.Of<IOrganizationUserReader>(new()
        {
            [nameof(IOrganizationUserReader.ListAsync)] = _ => Task.FromResult(new PagedResult<OrganizationUserRow>([Ana], 1, 1, 1)),
            [nameof(IOrganizationUserReader.FindByIdAsync)] = args => Task.FromResult<OrganizationUserRow?>((Guid)args[0]! == Ana.MemberId ? Ana : null),
        });
        return new FormPersonDataActionSource(personData, catalogs, new MemberActionResolver(users, new FakeTimeProvider()),
            Array.Empty<IValidator<CreateFormPersonDataRequest>>(), Array.Empty<IValidator<UpdateFormPersonDataRequest>>(),
            Array.Empty<IValidator<UpdateMemberPersonDataRequest>>());
    }
}
