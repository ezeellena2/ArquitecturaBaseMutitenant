using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>El Asistente muestra una propuesta de edición en la app sin asumir permiso de otro canal.</summary>
public sealed class FormIconActionSourceTests
{
    private static readonly Guid Id = Guid.CreateVersion7();
    private static readonly DateTime Now = new(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    private uint version = 9;
    private bool active = true;
    private readonly FormIconActionSource source;

    public FormIconActionSourceTests()
    {
        var forms = InterfaceStub.Of<IFormReader>(new()
        {
            ["FindAsync"] = args => Task.FromResult((Guid)args[0]! == Id
                ? new FormStoredDetailRow(Id, "Pedido", "PED", false, FormAudience.Both, "{}", null, null, Now, null, version,
                    active ? null : Now, null, 0)
                { Icon = "📌" }
                : null),
        });
        var catalogs = InterfaceStub.Of<IFormCatalogReader>(new()
        {
            ["FindAsync"] = args => Task.FromResult((Guid)args[0]! == Id
                ? new FormCatalogStoredRow(Id, "Zonas", null, FormCatalogSource.Manual, FormCatalogValueType.Text, null,
                    active, 1, 1, Now, null, version)
                { Icon = "📌" }
                : null),
        });
        source = new FormIconActionSource(forms, catalogs,
            [new ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation.ChangeFormIconRequestValidator()]);
    }

    [Fact]
    public async Task Icon_changes_do_not_discover_choices_or_dynamic_fields()
    {
        var ct = TestContext.Current.CancellationToken;
        foreach (var action in source.Definitions)
        {
            Assert.True((await source.ListChoicesAsync(new(action, "icon", null, 1, null), ct)).IsFailure);
            Assert.True((await source.ReadTargetFieldsAsync(action, "Pedido", ct)).IsFailure);
        }
    }

    [Theory]
    [InlineData("forms.icon.edit@1", "es-AR", "Sin emoji")]
    [InlineData("formcatalogs.icon.edit@1", "en-US", "No emoji")]
    public async Task Removal_has_a_readable_value_before_opening_the_dialog(string key, string culture, string expected)
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            var ct = TestContext.Current.CancellationToken;
            var action = source.Definitions.Single(row => row.Key == key);
            var input = new AssistantActionInput("remove", JsonSerializer.SerializeToElement(true));
            var draft = new AssistantActionDraft(action, null, [input]) { TargetId = Id };
            var proposal = (await source.ResolveAsync(draft, ct)).Value;
            var review = (await source.ReviewAsync(proposal, ct)).Value;
            var value = Assert.Single(review.Values);
            Assert.Equal(expected, value.Label);
            Assert.True(value.Value.GetBoolean());
            Assert.Equal("📌", value.Before);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [Theory]
    [InlineData("forms.icon.edit@1", "Pedido", "icon")]
    [InlineData("formcatalogs.icon.edit@1", "Zonas", "remove")]
    public async Task Only_the_app_can_review_the_current_target(string key, string label, string field)
    {
        var action = source.Definitions.Single(row => row.Key == key);
        Assert.True(action.Exposure.Allows(CapabilityChannel.Assistant, Access.Business));
        Assert.False(action.Exposure.Allows(CapabilityChannel.Mcp, Access.Business));
        Assert.False(action.Exposure.Allows(CapabilityChannel.WhatsApp, Access.Business));
        Assert.Equal(AssistantActionConfirmIn.Screen, action.ConfirmIn);
        var input = new AssistantActionInput(field, field == "icon" ? JsonSerializer.SerializeToElement("👩🏽‍💻") : JsonSerializer.SerializeToElement(true));
        var draft = new AssistantActionDraft(action, null, [input]) { TargetId = Id };
        var proposal = (await source.ResolveAsync(draft, CancellationToken.None)).Value;
        Assert.Equal(version, proposal.BaseVersion);
        var preview = (await source.ReviewAsync(proposal, CancellationToken.None)).Value;
        Assert.True(preview.RequiresWriteGuard);
        Assert.Equal(label, preview.Target!.Label);
        Assert.Equal("📌", Assert.Single(preview.Values).Before);
        Assert.True((await source.ValidateAsync(proposal, CancellationToken.None)).IsSuccess);
        version++;
        Assert.True((await source.ValidateAsync(proposal, CancellationToken.None)).IsFailure);
        Assert.Equal(version, (await source.ReviewAsync(proposal, CancellationToken.None)).Value.Target!.Version);
        active = false;
        Assert.True((await source.ReviewAsync(proposal, CancellationToken.None)).IsFailure);
        Assert.True((await source.ResolveAsync(draft, CancellationToken.None)).IsFailure);
        Assert.True((await source.ResolveAsync(draft with { TargetId = Guid.CreateVersion7() }, CancellationToken.None)).IsFailure);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Only_the_owner_after_the_proposal_can_claim_the_current_revision(bool isCatalog)
    {
        var owner = Guid.CreateVersion7();
        var locked = false;
        IAssistantActionWriteGuard guard = isCatalog
            ? new CatalogIconWriteGuard(InterfaceStub.Of<IFormCatalogRepository>(new()
            {
                ["LockAsync"] = _ => { locked = true; return Task.CompletedTask; },
            }), InterfaceStub.Of<IFormCatalogReader>(new()
            {
                ["FindAsync"] = _ => Task.FromResult(new FormCatalogStoredRow(Id, "Zonas", null, FormCatalogSource.Manual,
                    FormCatalogValueType.Text, null, active, 0, 0, Now, owner, version)),
            }))
            : new FormIconWriteGuard(InterfaceStub.Of<IFormDefinitionRepository>(new()
            {
                ["LockStateAsync"] = _ => { locked = true; return Task.FromResult(FormDefinitionState.Create(Id)); },
            }), InterfaceStub.Of<IFormReader>(new()
            {
                ["FindAsync"] = _ => Task.FromResult(new FormStoredDetailRow(Id, "Pedido", "PED", false, FormAudience.Both,
                    "{}", null, null, Now, owner, version, active ? null : Now, null, 0)),
            }));

        var before = Now.AddSeconds(-1);
        Assert.True(await guard.CheckAsync(Id, 8, 9, owner, before, [], CancellationToken.None));
        Assert.True(locked);
        Assert.False(await guard.CheckAsync(Id, 8, 9, Guid.CreateVersion7(), before, [], CancellationToken.None));
        Assert.False(await guard.CheckAsync(Id, 8, 9, owner, Now, [], CancellationToken.None));
        Assert.False(await guard.CheckAsync(Id, 9, 9, owner, before, [], CancellationToken.None));
        Assert.False(await guard.CheckAsync(Id, 8, 10, owner, before, [], CancellationToken.None));
        Assert.False(await guard.CheckAsync(Guid.CreateVersion7(), 8, 9, owner, before, [], CancellationToken.None));
        active = false;
        Assert.False(await guard.CheckAsync(Id, 8, 9, owner, before, [], CancellationToken.None));
    }

    [Fact]
    public async Task Omission_invalid_values_conflicting_instructions_and_no_change_cannot_authorize_a_write()
    {
        var remove = new AssistantActionInput("remove", JsonSerializer.SerializeToElement(true));
        var value = new AssistantActionInput("icon", JsonSerializer.SerializeToElement("✅"));
        AssistantActionInput[][] invalid =
        [
            [], [value, remove], [value, value], [new("icon", JsonSerializer.SerializeToElement("📌"))],
            [new("icon", JsonSerializer.SerializeToElement("✅✅"))], [new("remove", JsonSerializer.SerializeToElement(false))],
            [new("icon", JsonSerializer.SerializeToElement<string?>(null))], [new("expectedIcon", value.Value)],
        ];
        foreach (var action in source.Definitions)
        {
            foreach (var inputs in invalid)
            {
                var draft = new AssistantActionDraft(action, null, inputs) { TargetId = Id };
                Assert.True((await source.ResolveAsync(draft, CancellationToken.None)).IsFailure);
            }
        }
    }
}
