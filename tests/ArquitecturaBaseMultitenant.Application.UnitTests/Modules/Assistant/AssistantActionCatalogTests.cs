using System.Globalization;
using System.Resources;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Configuration.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Actions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.Extensions.Options;
using Stub = ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant.AssistantAccessPolicyTests.Stub;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

/// <summary>
/// ADR 0068 §6 y §7: el registro filtra por acceso, módulo, requisito, calificación y modelo del turno, con una lectura de
/// permisos por llamada; las tres herramientas devuelven datos sin registros ni personas, y lo rechazado vuelve como dato.
/// </summary>
public sealed class AssistantActionCatalogTests
{
    private const string FakeModel = "fake-chat-model";
    private const string Permission = "things.manage";
    private static readonly Guid UserId = Guid.CreateVersion7();
    private static readonly Guid PersonId = Guid.CreateVersion7();
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-AR");
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Only_a_known_creation_can_be_acknowledged_by_its_attempt_key()
    {
        const string route = "/api/things";
        Assert.True(AssistantProposalBuilder.SavedBy(Invite, route, []));
        Assert.False(AssistantProposalBuilder.SavedBy(Invite, "/api/roles", []));
        Assert.False(AssistantProposalBuilder.SavedBy(null, route, []));
        foreach (var kind in Enum.GetValues<AssistantActionKind>().Where(kind => kind != AssistantActionKind.Create))
            Assert.False(AssistantProposalBuilder.SavedBy(Invite with { Kind = kind }, route, []));
    }

    private static readonly AssistantActionDefinition Invite = new()
    {
        Id = "things.invite",
        Version = 1,
        Kind = AssistantActionKind.Create,
        Requirement = AssistantActionRequirement.Organization(Permission),
        SaveRoute = "POST api/things",
        Confirmation = AssistantActionConfirmation.Dialog,
        ConfirmIn = AssistantActionConfirmIn.Chat,
        Exposure = CapabilityExposure.Organization,
        Screen = "business.users",
        Fields =
        [
            new() { Name = "email", Type = AssistantActionFieldType.Email, Required = true, MaxLength = 254 },
            new() { Name = "roles", Type = AssistantActionFieldType.Choices, MaxItems = 5 },
            new() { Name = "terms", Type = AssistantActionFieldType.Consent },
        ],
    };

    private static readonly AssistantActionDefinition Modular = Invite with { Id = "things.modular", Module = "things" };

    // Lo armado como dato (0068 «Consecuencias»): las opciones de un catálogo, con los campos de su definición.
    private static readonly AssistantActionDefinition Option = Invite with
    {
        Id = "things.option",
        FieldsFromTarget = true,
        Target = null,
        Fields = [],
    };

    [Fact]
    public async Task Without_qualification_no_action_is_offered()
    {
        var catalog = Catalog([], out _);

        Assert.Empty(await catalog.ListAsync(FakeModel, Ct));
        Assert.Empty(await catalog.ListAsync(null, Ct));
        Assert.Empty(catalog.Seal([Invite], FakeModel));
    }

    [Fact]
    public async Task With_the_fake_model_qualification_the_action_is_offered_only_with_that_model()
    {
        var catalog = Catalog([Qualified(Invite)], out _);

        Assert.Equal(new[] { Invite.Key }, (await catalog.ListAsync(FakeModel, Ct)).Select(action => action.Key));
        Assert.Equal(new[] { Invite.Key }, (await catalog.ListAsync(null, Ct)).Select(action => action.Key));
        Assert.Empty(await catalog.ListAsync("another-model", Ct));
        Assert.Equal(new[] { Invite.Key }, catalog.Seal([Invite], FakeModel));
        Assert.Empty(catalog.Seal([Invite], "another-model"));
    }

    [Theory]
    [InlineData("granted", true)]
    [InlineData("missing", false)]
    [InlineData("consumer", false)]
    [InlineData("module-off", false)]
    public async Task Access_requirement_and_module_filter_with_one_permission_read(string situation, bool offered)
    {
        var catalog = Catalog([Qualified(Invite), Qualified(Modular)], out var reads,
            permissions: situation == "missing" ? [] : [Permission],
            access: situation == "consumer" ? Access.Consumer : Access.Business,
            moduleOn: situation != "module-off");

        var keys = (await catalog.ListAsync(FakeModel, Ct)).Select(action => action.Key).ToArray();

        Assert.Equal(offered, keys.Contains(Modular.Key));
        Assert.Equal(situation is "granted" or "module-off", keys.Contains(Invite.Key));
        Assert.True(reads.Count <= 1, "The catalog reads the permissions once per call.");
    }

    [Fact]
    public void An_action_declared_twice_fails_when_the_catalog_is_built() =>
        Assert.Throws<InvalidOperationException>(() => Catalog([], out _, sources: [new FakeSource(Invite), new FakeSource(Invite)]));

    [Fact]
    public async Task An_action_outside_the_seal_is_rejected_as_data()
    {
        var tools = new AssistantActionTools(Catalog([Qualified(Invite)], out _));

        var data = await tools.ProposeAsync(Propose(Invite.Key), new AssistantActionTurn([], FakeModel, false), Ct);

        Assert.Equal((AssistantActionToolData.Rejected, AssistantErrors.ActionNotAvailableCode), (data.Outcome, data.Code));
        Assert.Null(data.ProposalId);
    }

    [Fact]
    public async Task A_second_proposal_in_the_turn_is_rejected_as_data()
    {
        var tools = new AssistantActionTools(Catalog([Qualified(Invite)], out _));

        var data = await tools.ProposeAsync(Propose(Invite.Key), new AssistantActionTurn([Invite.Key], FakeModel, true), Ct);

        Assert.Equal((AssistantActionToolData.Rejected, AssistantErrors.ActionOnePerTurnCode), (data.Outcome, data.Code));
    }

    [Fact]
    public async Task What_goes_to_the_provider_has_no_records_or_people()
    {
        var source = new FakeSource(Invite);
        var tools = new AssistantActionTools(Catalog([Qualified(Invite)], out _, sources: [source]));
        var turn = new AssistantActionTurn([Invite.Key], FakeModel, false);

        var accepted = await tools.ProposeAsync(Propose(Invite.Key), turn, Ct);
        var list = await tools.ListAsync(turn, Spanish, Ct);
        var fields = await tools.ReadAsync(Json(new { action = Invite.Key }), turn, Spanish, Ct);
        var choices = await tools.ReadAsync(Json(new { action = Invite.Key, field = "roles" }), turn, Spanish, Ct);

        Assert.Equal(AssistantActionToolData.Accepted, accepted.Outcome);
        Assert.NotNull(accepted.ProposalId);
        Assert.NotNull(accepted.Resolution);
        Assert.Equal(new[] { "Vendedora" }, choices.Choices!);
        Assert.Equal(new[] { Invite.Key }, list.Actions!.Select(row => row.Action));
        Assert.DoesNotContain(fields.Action!.Fields, field => field.Type == AssistantActionFieldType.Consent);
        foreach (var data in new[] { accepted, list, fields, choices })
        {
            var sent = Serialize(data);
            Assert.DoesNotContain(PersonId.ToString(), sent, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(FakeSource.RoleId.ToString(), sent, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Ana Pérez", sent, StringComparison.Ordinal);
            Assert.DoesNotContain("ana@example.com", sent, StringComparison.Ordinal);
        }
    }

    /// <summary>ADR 0068 §12: 20 opciones por página, de una constante del núcleo, aunque la fuente traiga más.</summary>
    [Fact]
    public async Task Read_action_gives_at_most_the_choices_of_one_page_even_if_the_source_brings_more()
    {
        var source = new FakeSource(Invite) { ChoiceCount = AssistantActionLimits.ChoicesPerPage + 5 };
        var tools = new AssistantActionTools(Catalog([Qualified(Invite)], out _, sources: [source]));

        var choices = await tools.ReadAsync(Json(new { action = Invite.Key, field = "roles" }), new AssistantActionTurn([Invite.Key], FakeModel, false), Spanish, Ct);

        Assert.Equal(AssistantActionLimits.ChoicesPerPage, choices.Choices!.Count);
        Assert.True(choices.HasMore);
    }

    [Fact]
    public async Task Read_action_allows_a_declared_record_inside_a_row_and_rejects_other_paths()
    {
        var definition = Invite with
        {
            Fields =
            [
                new()
                {
                    Name = "cases", Type = AssistantActionFieldType.Items, ItemKey = "name", MaxItems = 2,
                    ItemFields =
                    [
                        new() { Name = "name", Type = AssistantActionFieldType.Text },
                        new() { Name = "form", Type = AssistantActionFieldType.Record },
                    ],
                },
            ],
        };
        var source = new FakeSource(definition);
        var tools = new AssistantActionTools(Catalog([Qualified(definition)], out _, sources: [source]));
        var turn = new AssistantActionTurn([definition.Key], FakeModel, false);
        var allowed = await tools.ReadAsync(Json(new { action = definition.Key, field = "cases.form" }), turn, Spanish, Ct);
        var rejected = await tools.ReadAsync(Json(new { action = definition.Key, field = "cases.form.secret" }), turn, Spanish, Ct);

        Assert.NotEmpty(allowed.Choices!);
        Assert.Equal(AssistantErrors.ActionInvalidCode, rejected.Code);
    }

    [Fact]
    public async Task A_rule_of_the_source_comes_back_with_its_path_without_cutting_the_turn()
    {
        var source = new FakeSource(Invite)
        {
            Validation = new ValidationError(new Dictionary<string, string[]> { ["email"] = ["Users.Invitation.AlreadyMember"] }),
        };
        var tools = new AssistantActionTools(Catalog([Qualified(Invite)], out _, sources: [source]));

        var data = await tools.ProposeAsync(Propose(Invite.Key), new AssistantActionTurn([Invite.Key], FakeModel, false), Ct);

        Assert.Equal((AssistantActionToolData.Rejected, AssistantErrors.ActionInvalidCode), (data.Outcome, data.Code));
        Assert.Equal(new[] { new AssistantActionToolError("email", "Users.Invitation.AlreadyMember") }, data.Errors!);
    }

    [Fact]
    public async Task The_schema_rejects_unknown_fields_consents_and_missing_required_ones_with_their_paths()
    {
        var tools = new AssistantActionTools(Catalog([Qualified(Invite)], out _));
        var arguments = Json(new { action = Invite.Key, values = new object[] { new { field = "terms", value = "sí" }, new { field = "tenantId", value = "x" } } });

        var data = await tools.ProposeAsync(arguments, new AssistantActionTurn([Invite.Key], FakeModel, false), Ct);

        Assert.Equal(AssistantErrors.ActionInvalidCode, data.Code);
        Assert.Equal(new[] { "terms", "tenantId", "email" }, data.Errors!.Select(error => error.Path));
    }

    [Fact]
    public async Task Fields_from_the_target_come_with_their_type_and_limits()
    {
        var source = new FakeSource(Option);
        var tools = new AssistantActionTools(Catalog([Qualified(Option)], out _, sources: [source]));
        var turn = new AssistantActionTurn([Option.Key], FakeModel, false);

        var withTarget = await tools.ReadAsync(Json(new { action = Option.Key, target = "Talles" }), turn, Spanish, Ct);
        var withoutTarget = await tools.ReadAsync(Json(new { action = Option.Key }), turn, Spanish, Ct);

        var field = Assert.Single(withTarget.Action!.Fields);
        Assert.Equal(("size", AssistantActionFieldType.Text, 20), (field.Name, field.Type, field.MaxLength));
        Assert.True(withTarget.Action.HasTarget);
        Assert.Equal("Talles", source.TargetRead);
        Assert.Equal(AssistantErrors.ActionNotAvailableCode, withoutTarget.Code);
    }

    /// <summary>
    /// KAN-177: lo que escribe el modelo entra limpio, como un pedido HTTP: un invisible como U+200B no pasa como un valor escrito
    /// y falla recién al guardar. Un texto que queda vacío llega como "" (la fuente lo rechaza si es obligatorio) y no como null.
    /// </summary>
    [Fact]
    public async Task A_proposal_reaches_the_source_with_its_texts_cleaned_like_an_http_request()
    {
        var source = new FakeSource(Invite, Option);
        var tools = new AssistantActionTools(Catalog([Qualified(Invite), Qualified(Option)], out _, sources: [source]));
        var invite = Json(new
        {
            action = Invite.Key,
            values = new object[]
            {
                new { field = "email", value = " ana@example.com\uFEFF " },
                new { field = "roles", value = new object[] { "Vende\u200Bdora", new { op = "remove", value = "\u200B" } } },
            },
        });
        var option = Json(new { action = Option.Key, target = " Talles\u200B ", values = new object[] { new { field = "size", value = "M\u200B" } } });

        var accepted = await tools.ProposeAsync(invite, new AssistantActionTurn([Invite.Key], FakeModel, false), Ct);
        var fromTarget = await tools.ProposeAsync(option, new AssistantActionTurn([Option.Key], FakeModel, false), Ct);

        Assert.Equal(AssistantActionToolData.Accepted, accepted.Outcome);
        var written = accepted.Resolution!.Values.ToDictionary(value => value.Field, value => value.Written.GetRawText());
        Assert.Equal("\"ana@example.com\"", written["email"]);
        Assert.Equal("""["Vendedora",{"op":"remove","value":""}]""", written["roles"]);
        Assert.Equal(AssistantActionToolData.Accepted, fromTarget.Outcome);
        Assert.Equal("Talles", source.TargetRead);
        Assert.Equal("Talles", fromTarget.WrittenTarget);
        Assert.Equal("\"M\"", Assert.Single(fromTarget.Resolution!.Values).Written.GetRawText());
    }

    /// <summary>KAN-218: una acción de un módulo se nombra con los textos que declara su fuente, nunca con la clave cruda.</summary>
    [Fact]
    public async Task A_module_action_is_named_with_the_texts_its_source_declares()
    {
        var texts = new FixedTexts(new Dictionary<string, string>
        {
            [ActionTexts.NameKey(Modular)] = "Cambiar algo del módulo",
            [ActionTexts.DescriptionKey(Modular)] = "Lo que hace la acción del módulo.",
            [ActionTexts.FieldKey(Modular, "email")] = "Correo del módulo",
        });
        var tools = new AssistantActionTools(Catalog([Qualified(Modular)], out _, sources: [new FakeSource(Modular) { Texts = texts }]));
        var turn = new AssistantActionTurn([Modular.Key], FakeModel, false);

        var list = await tools.ListAsync(turn, Spanish, Ct);
        var read = await tools.ReadAsync(Json(new { action = Modular.Key }), turn, Spanish, Ct);

        Assert.Equal("Cambiar algo del módulo", Assert.Single(list.Actions!).Name);
        Assert.Equal(("Cambiar algo del módulo", "Lo que hace la acción del módulo."), (read.Action!.Name, read.Action.Description));
        Assert.Equal("Correo del módulo", read.Action.Fields.Single(field => field.Name == "email").Label);
    }

    [Fact]
    public void Action_tool_data_is_a_closed_projection_without_subjects()
    {
        Assert.Equal(Array.Empty<Guid>(), AssistantTurnToolBuilder.SubjectsOf(new AssistantActionToolData()));
        Assert.Equal(Array.Empty<Guid>(), AssistantTurnToolBuilder.SubjectsOf(AssistantActionToolData.Reject(AssistantErrors.ActionInvalidCode)));
        Assert.Null(AssistantTurnToolBuilder.SubjectsOf(new UnknownToolData()));
    }

    [Fact]
    public void The_qualified_actions_file_is_an_empty_list_with_its_shape()
    {
        Assert.Empty(AssistantActionQualifications.Load().Rows);
        var row = Assert.Single(AssistantActionQualifications.Parse(Stream("""
            [{"action":"users.invite","version":1,"providerModelId":"claude-x","qualifiedOn":"2026-12-01","measuredCost":{"amount":0.0123,"currency":"USD"}}]
            """)));
        Assert.Equal(("users.invite@1", "claude-x", 0.0123m), (row.Key, row.ProviderModelId, row.MeasuredCost.Amount));
        Assert.Throws<InvalidOperationException>(() => AssistantActionQualifications.Parse(Stream("""
            [{"action":"users.invite","version":1,"providerModelId":"claude-x","qualifiedOn":"2026-12-01"}]
            """)));
    }

    private sealed record UnknownToolData : AssistantToolData;

    /// <summary>Los recursos de un módulo de prueba: solo los textos que trae.</summary>
    private sealed class FixedTexts(IReadOnlyDictionary<string, string> texts) : ResourceManager
    {
        public override string? GetString(string name, CultureInfo? culture) => texts.GetValueOrDefault(name);
    }

    private static AssistantActionQualification Qualified(AssistantActionDefinition action) =>
        new(action.Id, action.Version, FakeModel, new DateOnly(2026, 11, 26), new Money(0.01m, CurrencyCode.Create("USD").Value));

    private static AssistantActionCatalog Catalog(IReadOnlyList<AssistantActionQualification> qualified, out List<Guid> reads,
        IReadOnlyList<IAssistantActionSource>? sources = null, IReadOnlyList<string>? permissions = null,
        Access access = Access.Business, bool moduleOn = true)
    {
        var counted = new List<Guid>();
        reads = counted;
        var granted = new BusinessPermissions(permissions ?? [Permission], new Dictionary<Guid, IReadOnlyList<string>>(), []);
        return new AssistantActionCatalog(sources ?? [new FakeSource(Invite, Modular, Option)], new AssistantActionQualifications(qualified),
            Stub.Of<ICurrentUser>(new()
            {
                ["get_UserId"] = _ => (Guid?)UserId,
                ["get_Access"] = _ => (Access?)access,
            }),
            Stub.Of<IFeatureService>(new() { ["IsEnabledAsync"] = _ => Task.FromResult(moduleOn) }),
            Stub.Of<IPermissionService>(new()
            {
                ["GetBusinessPermissionsAsync"] = arguments =>
                {
                    counted.Add((Guid)arguments[0]!);
                    return Task.FromResult(granted);
                },
            }),
            Stub.Of<IPlatformPermissionService>(new()));
    }

    [Fact]
    public async Task Several_similar_roles_require_a_choice_before_any_proposal()
    {
        var source = new FakeSource(Invite) { AmbiguousRoles = true };
        var tools = new AssistantActionTools(Catalog([Qualified(Invite)], out _, sources: [source]));
        var data = await tools.ProposeAsync(Propose(Invite.Key), new AssistantActionTurn([Invite.Key], FakeModel, false), Ct);

        Assert.Equal(AssistantActionToolData.Rejected, data.Outcome);
        Assert.Null(data.ProposalId);
        Assert.Equal(new AssistantActionToolError("roles", AssistantActionDoubts.Similar), Assert.Single(data.Errors!));
        Assert.DoesNotContain(PersonId.ToString(), Serialize(data), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_ambiguous_dynamic_field_uses_its_input_name_instead_of_the_persistent_id()
    {
        var source = new FakeSource(Invite) { AmbiguousRoles = true, DynamicKey = PersonId.ToString("D") };
        var tools = new AssistantActionTools(Catalog([Qualified(Invite)], out _, sources: [source]));
        var data = await tools.ProposeAsync(Propose(Invite.Key), new AssistantActionTurn([Invite.Key], FakeModel, false), Ct);
        Assert.Null(data.ProposalId);
        Assert.Equal("roles", Assert.Single(data.Errors!).Path);
        Assert.DoesNotContain(PersonId.ToString("D"), Serialize(data), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_applied_limit_keeps_the_authorized_original_number_but_not_the_new_value_or_a_label()
    {
        var action = Invite with
        {
            Kind = AssistantActionKind.Edit,
            Fields = [new() { Name = "limit", Type = AssistantActionFieldType.WholeNumber }],
        };
        var stored = new AssistantProposalValues("Nombre privado", [new("limit", Json(12), null, null)]);
        var seal = new
        {
            turnId = Guid.NewGuid(),
            action = action.Key,
            targetId = PersonId,
            baseVersion = 7,
            needsScreen = false,
            references = Array.Empty<AssistantActionReference>(),
            previousNumbers = new { limit = 8 }
        };
        var row = AssistantProposal.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), UserId, action.Id, action.Version,
            AssistantTurnJson.Serialize(stored), PersonId, 7, DateTime.UnixEpoch, AssistantTurnJson.Serialize(seal));
        row.MarkApplied(null, DateTime.UnixEpoch.AddMinutes(1));
        var review = new AssistantActionReview(new(PersonId, "Privado", 9), [new("limit", Json(12), null, null) { Before = "17" }]);
        var view = await Builder(new(null, action, review)).BuildAsync(row, Ct);
        var history = AssistantProposalHistoryBuilder.RenderAction(row, view);
        using var entry = JsonDocument.Parse(history);
        Assert.Equal("applied", entry.RootElement.GetProperty("state").GetString());
        Assert.Equal(8, entry.RootElement.GetProperty("before").GetProperty("limit").GetInt32());
        Assert.DoesNotContain("17", history, StringComparison.Ordinal);
        Assert.DoesNotContain("Privado", history, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(PersonId.ToString(), history, StringComparison.Ordinal);

        var denied = await Builder(new(AssistantProposalUnavailableReason.Permission, action, null)).BuildAsync(row, Ct);
        Assert.Equal("{\"state\":\"applied\"}", AssistantProposalHistoryBuilder.RenderAction(row, denied));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task Review_follows_the_turn_that_read_external_content_and_checks_the_role_again(bool before, bool after)
    {
        var rows = new List<AssistantProposal>();
        var repo = Stub.Of<IAssistantProposalRepository>(new()
        {
            ["ExistsForMessageAsync"] = _ => Task.FromResult(false),
            ["LockNewAsync"] = _ => Task.FromResult<IReadOnlyList<AssistantProposalBase>>(rows),
            ["Add"] = args => { rows.Add(Assert.IsType<AssistantProposal>(args[0])); return null; },
        });
        var user = Stub.Of<ICurrentUser>(new() { ["get_UserId"] = _ => (Guid?)UserId, ["get_Access"] = _ => (Access?)Access.Business });
        var proposals = new AssistantProposalWriter(repo, user, null!, null!, TimeProvider.System, null!, null!, null!);
        var writer = new AssistantToolResultWriter(proposals, null!, user, TimeProvider.System);
        var role = new AssistantActionReference("role", FakeSource.RoleId, 7);
        var conversation = Guid.NewGuid();
        var first = await SaveInvitationAsync(writer, conversation, role, "ana@example.com", before);
        if (after) Assert.True((await writer.SaveOf(new("{}", []), true)!(first, Ct)).IsSuccess);
        await SaveInvitationAsync(writer, conversation, role, "pedro@example.com", false);

        Assert.Equal(2, rows.Count);
        var review = new AssistantActionReview(null,
            [new("email", Json("ana@example.com"), null, null) { FieldName = "Correo" },
             new("roles", Json("add"), "Ventas", null) { FieldName = "Roles" }])
        { References = [role] };
        var outcome = new AssistantActionReviewOutcome(null, Invite, review) { Title = "Invitar" };
        var current = Builder(outcome);
        Assert.Equal(before || after ? "screen" : "chat", (await current.BuildAsync(rows[0], Ct)).Response.ConfirmIn);
        Assert.Equal("chat", (await current.BuildAsync(rows[1], Ct)).Response.ConfirmIn);
        var changed = Builder(outcome with { Review = review with { References = [role with { Version = 8 }] } });
        var denied = (await changed.BuildAsync(rows[0], Ct)).Response;
        Assert.Equal(AssistantProposalState.Unavailable, denied.State);
        Assert.Empty(denied.Values);
        Assert.Null(denied.Button);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_confirmation_without_a_user_or_access_does_not_lock_any_proposal(bool hasUser)
    {
        var user = Stub.Of<ICurrentUser>(new()
        {
            ["get_UserId"] = _ => hasUser ? UserId : (Guid?)null,
            ["get_Access"] = _ => (Access?)null,
        });
        var writer = new AssistantProposalConfirmationWriter(null!, null!, user, null!, TimeProvider.System, []);
        var id = Guid.NewGuid();
        Assert.Equal(AssistantErrors.ProposalNotFoundCode, (await writer.AttemptAsync(id, Invite, Ct)).Error.Code);
        Assert.Equal(AssistantErrors.ProposalNotFoundCode, (await writer.ApplyAsync(id, new(1), null!, Ct)).Error.Code);
    }

    [Fact]
    public async Task An_attempt_waits_for_the_finished_turn_and_rechecks_references_inside_the_lock()
    {
        var user = Stub.Of<ICurrentUser>(new() { ["get_UserId"] = _ => (Guid?)UserId, ["get_Access"] = _ => (Access?)Access.Business });
        var turn = AssistantTurn.Create(Guid.NewGuid(), DateTime.UnixEpoch);
        turn.Bind(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var role = new AssistantActionReference("role", FakeSource.RoleId, 7);
        var seal = new AssistantProposalSeal(turn.Id, Invite.Key, null, null, false, [role]);
        var values = new AssistantProposalValues(null, [new("roles", Json("Ventas"), Json(role.Id), null)]);
        var row = AssistantProposal.Create(Guid.NewGuid(), turn.ConversationId, turn.AssistantMessageId, UserId, Invite.Id, Invite.Version,
            AssistantTurnJson.Serialize(values), null, null, TimeProvider.System.GetUtcNow().UtcDateTime, AssistantTurnJson.Serialize(seal));
        var repo = Stub.Of<IAssistantProposalRepository>(new() { ["LockAsync"] = _ => Task.FromResult<AssistantProposalBase?>(row) });
        var turns = Stub.Of<IAssistantTurnRepository>(new() { ["GetAsync"] = _ => Task.FromResult<IAssistantTurn?>(turn) });
        AssistantProposalConfirmationWriter Writer(uint version)
        {
            var review = new AssistantActionReview(null, [new("roles", Json("add"), "Ventas", null) { FieldName = "Roles" }])
            { References = [role with { Version = version }] };
            var builder = Builder(new AssistantActionReviewOutcome(null, Invite, review) { Title = "Invitar" });
            return new(repo, builder, user, turns, TimeProvider.System, []);
        }

        Assert.True((await Writer(7).AttemptAsync(row.Id, Invite, Ct)).IsFailure);
        turn.Finish("Complete");
        Assert.True((await Writer(8).AttemptAsync(row.Id, Invite, Ct)).IsFailure);
        Assert.Empty(row.ReadAttemptKeys());
        Assert.True((await Writer(7).AttemptAsync(row.Id, Invite, Ct)).IsSuccess);
        Assert.Single(row.ReadAttemptKeys());
    }

    private static async Task<AssistantTurn> SaveInvitationAsync(AssistantToolResultWriter writer, Guid conversation,
        AssistantActionReference role, string email, bool needsScreen)
    {
        var turn = AssistantTurn.Create(conversation, DateTime.UnixEpoch);
        turn.Bind(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var data = new AssistantActionToolData
        {
            Outcome = AssistantActionToolData.Accepted,
            ProposalId = Guid.NewGuid(),
            Resolution = new AssistantActionResolution(Invite, null, null,
                [new("email", Json(email), Json(email), null), new("roles", Json("Ventas"), Json(role.Id), null)])
            { References = [role] },
        };
        var saved = await writer.SaveOf(new("{}", []) { Action = data }, needsScreen)!(turn, Ct);
        Assert.True(saved.IsSuccess);
        return turn;
    }

    [Theory]
    [InlineData(2, 3, "chat")]
    [InlineData(3, 3, "screen")]
    public async Task The_row_budget_is_shared_by_all_choice_fields(int own, int company, string expected)
    {
        var roles = Invite.Fields.Single(field => field.Name == "roles");
        var action = Invite with { Fields = [roles, roles with { Name = "other" }] };
        var seal = new AssistantProposalSeal(Guid.NewGuid(), action.Key, null, null, false, []);
        var values = new AssistantProposalValues(null,
            [new("roles", Json("Ventas"), null, null), new("other", Json("Compras"), null, null)]);
        var row = AssistantProposal.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), UserId, action.Id, action.Version,
            AssistantTurnJson.Serialize(values), null, null, TimeProvider.System.GetUtcNow().UtcDateTime, AssistantTurnJson.Serialize(seal));
        var fields = Enumerable.Range(0, own + company).Select(index =>
            new AssistantActionValueView(index < own ? "roles" : "other", Json("add"), "Lectura", null) { FieldName = "Roles" });
        var builder = Builder(new AssistantActionReviewOutcome(null, action, new(null, [.. fields])) { Title = "Invitar" });
        Assert.Equal(expected, (await builder.BuildAsync(row, Ct)).Response.ConfirmIn);
    }

    private static AssistantProposalBuilder Builder(AssistantActionReviewOutcome outcome)
    {
        var scope = Stub.Of<ICapabilityReadOnlyScope>(new() { ["RunAsync"] = _ => Task.FromResult(outcome) });
        var repo = Stub.Of<IAssistantProposalRepository>(new() { ["ListSubjectsAsync"] = _ => Task.FromResult<IReadOnlyList<Guid>>([]) });
        var accounts = Stub.Of<IUserStatusReader>(new()
        {
            ["ListDeletionStatesAsync"] = _ => Task.FromResult(Result.Success<IReadOnlyList<UserDeletionStateRow>>([new(UserId, false)])),
        });
        return new(scope, null!, repo, new AssistantSnapshotPrivacyGuard(accounts), Options.Create(new IdempotencyOptions()), TimeProvider.System);
    }

    private static JsonElement Propose(string action) => Json(new
    {
        action,
        values = new object[] { new { field = "email", value = "ana@example.com" }, new { field = "roles", value = new[] { "Vendedora" } } },
    });

    private static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);

    private static MemoryStream Stream(string json) => new(Encoding.UTF8.GetBytes(json));

    private static string Serialize(AssistantToolData data) => JsonSerializer.Serialize(data, data.GetType(), AssistantTurnJson.Options);

    /// <summary>Una fuente de prueba: resuelve a ids y nombres de personas, que nunca tienen que llegar al proveedor.</summary>
    private sealed class FakeSource(params AssistantActionDefinition[] actions) : IAssistantActionSource
    {
        internal static readonly Guid RoleId = Guid.CreateVersion7();
        internal Error? Validation { get; init; }
        internal string? TargetRead { get; private set; }
        internal int ChoiceCount { get; init; } = 1;
        internal bool AmbiguousRoles { get; init; }
        internal string? DynamicKey { get; init; }
        public ResourceManager Texts { get; init; } = ActionTexts.ResourceManager;

        public IReadOnlyList<AssistantActionDefinition> Definitions => actions;

        public Task<Result<PagedResult<AssistantActionChoiceRow>>> ListChoicesAsync(AssistantActionChoiceRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(Result.Success(new PagedResult<AssistantActionChoiceRow>(
                [.. Enumerable.Range(0, ChoiceCount).Select(index => new AssistantActionChoiceRow(RoleId.ToString(), index == 0 ? "Vendedora" : $"Vendedora {index}"))],
                1, ChoiceCount, ChoiceCount)));

        public Task<Result<AssistantActionResolution>> ResolveAsync(AssistantActionDraft draft, CancellationToken cancellationToken) =>
            Task.FromResult(Result.Success(new AssistantActionResolution(draft.Action, PersonId, 3,
                draft.Values.Select(value => new AssistantActionResolvedValue(value.Field == "roles" ? DynamicKey ?? value.Field : value.Field, value.Value,
                    JsonSerializer.SerializeToElement(new { id = PersonId, name = "Ana Pérez" }),
                    AmbiguousRoles && value.Field == "roles" ? AssistantActionDoubts.Similar : null)).ToArray())));

        public Task<Result<IReadOnlyList<AssistantActionField>>> ReadTargetFieldsAsync(AssistantActionDefinition action, string target, CancellationToken cancellationToken)
        {
            TargetRead = target;
            return Task.FromResult(Result.Success<IReadOnlyList<AssistantActionField>>(
                [new AssistantActionField { Name = "size", Type = AssistantActionFieldType.Text, MaxLength = 20 }]));
        }

        public Task<Result<AssistantActionReview>> ReviewAsync(AssistantActionResolution resolution, CancellationToken cancellationToken) =>
            Task.FromResult(Result.Success(new AssistantActionReview(null, [])));

        public Task<Result> ValidateAsync(AssistantActionResolution resolution, CancellationToken cancellationToken) =>
            Task.FromResult(Validation is { } error ? Result.Failure(error) : Result.Success());
    }
}
