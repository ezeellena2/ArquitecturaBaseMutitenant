using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.OrganizationUsers;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.Services.OrganizationUsers;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Common;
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
    private static readonly FormPersonDataActiveRow Zone = new(Guid.NewGuid(), "Zona", FormPersonDataType.Catalog, Zones, "zona") { Version = 7 };
    private static readonly FormPersonDataActiveRow File = new(Guid.NewGuid(), "Legajo", FormPersonDataType.Text, null, "legajo") { Version = 9 };
    private static readonly FormPersonDataChoiceRow North = new(Guid.NewGuid(), "Norte");
    private static readonly FormPersonDataChoiceRow NorthWest = new(Guid.NewGuid(), "Norte y oeste");
    private static readonly OrganizationUserRow Ana = new(Guid.NewGuid(), Guid.NewGuid(), "Ana Pérez", null, false,
        OrganizationUserState.Active, null, null, null, [], [], 3, new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc), null);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static AssistantActionDefinition Create => FormPersonDataActionSource.Actions.Single(action => action.Id == "formpersondata.create");

    private static AssistantActionDefinition Values => FormPersonDataActionSource.Actions.Single(action => action.Id == "formpersondata.values.edit");

    [Theory]
    [InlineData("name", "\"Nueva zona\"", false)]
    [InlineData("type", "\"Text\"", true)]
    [InlineData("type", "\"Catalog\"", false)]
    [InlineData("isActive", "false", true)]
    [InlineData("catalog", "\"Otras zonas\"", true)]
    public async Task Definition_edits_check_loss_of_values_at_resolution_and_review(string key, string input, bool screen)
    {
        var source = Source();
        var edit = source.Definitions.Single(action => action.Id == "formpersondata.edit");
        var draft = new AssistantActionDraft(edit, "Zona", [new(key, JsonSerializer.Deserialize<JsonElement>(input))]);
        var resolution = (await source.ResolveAsync(draft, Ct)).Value;
        var review = (await source.ReviewAsync(resolution, Ct)).Value;
        Assert.Equal(screen, resolution.NeedsScreen);
        Assert.Equal(screen, review.NeedsScreen);
        if (key == "name") Assert.Equal("Zona", Assert.Single(review.Values).Before);
        if (key == "catalog") Assert.Equal("Zonas", Assert.Single(review.Values).Before);
    }

    [Fact]
    public async Task Clearing_a_value_rechecks_if_there_is_now_something_to_erase()
    {
        var draft = new AssistantActionDraft(Values, "Ana", [new("zona", Json(""))]);
        var blank = (await Source().ResolveAsync(draft, Ct)).Value;
        Assert.False(blank.NeedsScreen);
        var loaded = Source(stored: North.Id);
        Assert.True((await loaded.ResolveAsync(draft, Ct)).Value.NeedsScreen);
        var review = (await loaded.ReviewAsync(blank, Ct)).Value;
        Assert.True(review.NeedsScreen);
        Assert.Equal("Norte", Assert.Single(review.Values).Before);
    }

    [Theory]
    [InlineData(8, false)]
    [InlineData(9, true)]
    public async Task A_person_change_has_room_for_eight_fields(int count, bool screen)
    {
        FormPersonDataActiveRow[] fields = [.. Enumerable.Range(1, count)
            .Select(i => new FormPersonDataActiveRow(Guid.NewGuid(), $"Dato {i}", FormPersonDataType.Text, null, $"campo{i}"))];
        var source = Source(fields: fields);
        var draft = new AssistantActionDraft(Values, "Ana", [.. fields.Select(item => new AssistantActionInput(item.Key, Json("A")))]);
        var proposed = (await source.ResolveAsync(draft, Ct)).Value;
        Assert.Equal(screen, proposed.NeedsScreen);
        Assert.Equal(screen, (await source.ReviewAsync(proposed, Ct)).Value.NeedsScreen);
    }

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
    public async Task The_values_resolve_by_identity_and_a_single_exact_option_wins_over_other_similar_ones()
    {
        var source = Source();
        var draft = new AssistantActionDraft(Values, "Ana", [new("zona", Json("norte")), new("legajo", Json("  A-12  "))]);

        var resolved = await source.ResolveAsync(draft, Ct);

        Assert.True(resolved.IsSuccess, resolved.IsFailure ? resolved.Error.Code : null);
        Assert.Equal((Ana.MemberId, (uint?)5), (resolved.Value.TargetId, resolved.Value.BaseVersion));
        Assert.Equal([Zone.Id.ToString("D"), File.Id.ToString("D")], resolved.Value.Values.Select(value => value.Field));
        Assert.Equal(North.Id.ToString("D"), resolved.Value.Values[0].Resolved!.Value.GetString());
        Assert.Null(resolved.Value.Values[0].Doubt);
        Assert.Equal("A-12", resolved.Value.Values[1].Resolved!.Value.GetString());
        Assert.Equal([Ana.UserId!.Value], resolved.Value.SubjectUserIds);

        var review = await source.ReviewAsync(resolved.Value, Ct);

        Assert.True(review.IsSuccess, review.IsFailure ? review.Error.Code : null);
        Assert.Equal((Ana.MemberId, "Ana Pérez", 5u), (review.Value.Target!.Id, review.Value.Target.Label, review.Value.Target.Version));
        var zone = review.Value.Values[0];
        Assert.Equal("Zona", zone.FieldName);
        Assert.Equal([new AssistantActionReference("personData", Zone.Id, 7), new("personData", File.Id, 9),
            new("catalog", Zones, 11)], resolved.Value.References);
        Assert.Equal(resolved.Value.References, review.Value.References);
        Assert.Equal((Zone.Id.ToString("D"), North.Id.ToString("D"), "Norte"), (zone.Field, zone.Value.GetString(), zone.Label));
        Assert.True((await ValidateAsync(source, resolved.Value, Ct)).IsSuccess);

        // El guardado del servidor recibe el mismo pedido que manda la pestaña, con la versión que mostró la propuesta.
        var saved = await PrepareAsync(source, resolved.Value, 5u);
        var request = Assert.IsType<UpdateMemberPersonDataRequest>(saved.Value.Request);
        Assert.Equal((Ana.MemberId, (uint?)5), (request.MemberId, request.Version));
        Assert.Equal(new Dictionary<Guid, string?> { [Zone.Id] = North.Id.ToString("D"), [File.Id] = "A-12" }, request.Values);
        var older = await PrepareAsync(source, resolved.Value with { BaseVersion = 4 }, 4u);
        Assert.Equal(RequestErrors.ConcurrencyConflict, older.Error);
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

        var refused = await ValidateAsync(Source(northActive: false), resolution, Ct);
        var kept = await ValidateAsync(Source(northActive: false, stored: North.Id), resolution, Ct);

        var errors = Assert.IsType<ValidationError>(refused.Error).Errors;
        Assert.Equal([FormPersonDataErrors.ValueInvalidCode], Assert.Single(errors, error => error.Key == "zona").Value);
        Assert.True(kept.IsSuccess, kept.IsFailure ? kept.Error.Code : null);
    }

    private static JsonElement Json(string value) => JsonSerializer.SerializeToElement(value);

    private static Task<Result> ValidateAsync<T>(T source, AssistantActionResolution resolution, CancellationToken ct)
        where T : IAssistantActionSaveSource => source.ValidateAsync(resolution, ct);

    private static Task<Result<AssistantActionSaveRequest>> PrepareAsync<T>(T source, AssistantActionResolution resolution, uint version)
        where T : IAssistantActionSaveSource => source.ValidateAsync(resolution, version, Ct);

    private static FormPersonDataActionSource Source(bool northActive = true, Guid? stored = null, FormPersonDataActiveRow[]? fields = null)
    {
        IReadOnlyList<FormPersonDataActiveRow> active = fields ?? [Zone, File];
        var definition = new FormPersonDataRow(Zone.Id, Zone.Key, Zone.Name, Zone.Type, Zones, "Zonas", true, [], 0, 1, 9);
        var other = Guid.NewGuid();
        var values = stored is { } id
            ? new Dictionary<Guid, FormPersonDataValueResponse> { [Zone.Id] = new(id.ToString("D"), "Norte", !northActive) }
            : [];
        var personData = InterfaceStub.Of<IFormPersonDataReader>(new()
        {
            [nameof(IFormPersonDataReader.ListActiveAsync)] = _ => Task.FromResult(active),
            [nameof(IFormPersonDataReader.ListAsync)] = _ => Task.FromResult(new PagedResult<FormPersonDataRow>([definition], 1, 10, 1)),
            [nameof(IFormPersonDataReader.FindAsync)] = _ => Task.FromResult<FormPersonDataRow?>(definition),
            [nameof(IFormPersonDataReader.ListCatalogsAsync)] = _ =>
                Task.FromResult(new PagedResult<FormPersonDataCatalogRow>([new(other, "Otras zonas", 1)], 1, 10, 1)),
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
            [nameof(IFormCatalogReader.ListEntryCatalogsAsync)] = args => Task.FromResult<IReadOnlyList<FormEntryCatalogRow>>(
                [.. ((IReadOnlyCollection<Guid>)args[0]!).Select(id => new FormEntryCatalogRow(
                    new(id, id == Zones ? "Zonas" : "Otras zonas", null, FormCatalogSource.Manual, FormCatalogValueType.Text,
                        null, true, 1, 1, new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc), null, 11), null))]),
            [nameof(IFormCatalogReader.ListFieldSourcesAsync)] = _ => Task.FromResult<IReadOnlyList<FormCatalogFieldSourceRow>>(
                [new(other, "Otras zonas", FormCatalogSource.Manual, true)]),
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
