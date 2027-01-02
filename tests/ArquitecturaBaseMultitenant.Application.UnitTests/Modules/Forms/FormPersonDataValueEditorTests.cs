using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>
/// Guardar los valores de una persona por delta (E16, B4): ausente conserva, <c>null</c> limpia, un texto hasta 300 y una opción
/// activa de la fuente; la que ya tenía se conserva dada de baja. Los bloqueos van en el orden de la precisión 6 y la versión se
/// compara antes de cualquier regla.
/// </summary>
public sealed class FormPersonDataValueEditorTests
{
    private static readonly Guid Zones = Guid.NewGuid();
    private static readonly Guid North = Guid.NewGuid();
    private static readonly Guid South = Guid.NewGuid();
    private static readonly Guid Member = Guid.NewGuid();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_absent_value_is_kept_null_and_a_blank_text_clear_and_a_text_is_cleaned_in_the_locks_order()
    {
        var setup = new Setup();
        var stored = setup.Stored((setup.Zone.Id, North.ToString("D")), (setup.Branch.Id, "Planta"));

        var saved = await setup.SaveAsync(stored.Version, (setup.Branch.Id, null), (setup.Area.Id, "  Frío​ "));

        Assert.Same(stored, saved.Value);
        Assert.Equal(new Dictionary<Guid, string> { [setup.Zone.Id] = North.ToString("D"), [setup.Area.Id] = "Frío" }, saved.Value.ReadValues());
        Assert.Equal(["lock values", "member", "definitions", "lock sources", "row"], setup.Calls);
        Assert.Equal(new[] { setup.Branch.Id, setup.Area.Id }.Order(), setup.LockedData.Order());
        Assert.Empty(setup.LockedSources);
        Assert.False(setup.Added);
    }

    [Fact]
    public async Task The_first_save_creates_the_row_with_the_option_by_its_canonical_identity_and_locks_its_source()
    {
        var setup = new Setup();

        var saved = await setup.SaveAsync(null, (setup.Zone.Id, South.ToString("D").ToUpperInvariant()), (setup.Branch.Id, "   "));

        Assert.True(setup.Added);
        Assert.Equal(Member, saved.Value.MemberId);
        Assert.Equal(new Dictionary<Guid, string> { [setup.Zone.Id] = South.ToString("D") }, saved.Value.ReadValues());
        Assert.Equal([Zones], setup.LockedSources);
        Assert.Equal([[South]], setup.OptionReads);
    }

    [Fact]
    public async Task A_first_save_that_keeps_nothing_neither_adds_an_empty_row_nor_audits_it()
    {
        var setup = new Setup();

        var blank = await setup.SaveAsync(null, (setup.Branch.Id, "   "));
        var cleared = await setup.SaveAsync(null, (setup.Zone.Id, null));
        var empty = await setup.SaveAsync(null);

        Assert.False(setup.Added);
        Assert.All(new[] { blank, cleared, empty }, saved => Assert.Empty(saved.Value.ReadValues()));
    }

    [Fact]
    public async Task A_stored_option_that_was_deactivated_is_kept_without_reading_it_and_a_new_one_has_to_be_active()
    {
        var setup = new Setup();
        var stored = setup.Stored((setup.Zone.Id, North.ToString("D")));

        Assert.True((await setup.SaveAsync(stored.Version, (setup.Zone.Id, North.ToString("D")))).IsSuccess);
        Assert.Empty(setup.OptionReads);

        var other = new Setup();
        var invalid = await other.SaveAsync(null, (other.Zone.Id, North.ToString("D")));
        Assert.Equal([$"values.{other.Zone.Id:D}"], ((ValidationError)invalid.Error).Errors.Keys);
        Assert.False(other.Added);
    }

    [Fact]
    public async Task Every_value_that_does_not_fit_is_marked_in_its_field_at_once_and_nothing_changes()
    {
        var setup = new Setup();
        var stored = setup.Stored((setup.Branch.Id, "Planta"));
        var unknown = Guid.NewGuid();

        var invalid = await setup.SaveAsync(stored.Version, (setup.Branch.Id, new string('a', FormsTextLimits.PersonDataText + 1)),
            (setup.Zone.Id, "Norte"), (setup.Old.Id, "x"), (unknown, null), (setup.Area.Id, "Frío"));

        Assert.Equal(FormPersonDataErrors.ValueInvalidCode, invalid.Error.Code);
        Assert.Equal(new[] { setup.Branch.Id, setup.Zone.Id, setup.Old.Id, unknown }.Select(id => $"values.{id:D}").Order(),
            ((ValidationError)invalid.Error).Errors.Keys.Order());
        Assert.Equal(new Dictionary<Guid, string> { [setup.Branch.Id] = "Planta" }, stored.ReadValues());
        Assert.True((await setup.SaveAsync(stored.Version, (setup.Branch.Id, new string('a', FormsTextLimits.PersonDataText)))).IsSuccess);
    }

    [Fact]
    public async Task The_version_is_compared_before_any_rule_also_without_changes()
    {
        var withRow = new Setup();
        var stored = withRow.Stored((withRow.Branch.Id, "Planta"));
        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => withRow.SaveAsync(stored.Version + 1));
        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => withRow.SaveAsync(null, (withRow.Branch.Id, new string('a', 400))));
        Assert.Equal("Planta", (await withRow.SaveAsync(stored.Version, (withRow.Branch.Id, "Planta"))).Value.ReadValues()[withRow.Branch.Id]);

        var withoutRow = new Setup();
        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => withoutRow.SaveAsync(3, (withoutRow.Branch.Id, "Planta")));
        Assert.False(withoutRow.Added);
    }

    [Fact]
    public async Task A_person_who_is_not_in_the_organization_is_not_found_before_reading_anything_else()
    {
        var setup = new Setup { IsMember = false };

        var missing = await setup.SaveAsync(null, (setup.Branch.Id, "Planta"));

        Assert.Equal(FormPersonDataErrors.MemberNotFoundCode, missing.Error.Code);
        Assert.Equal(["lock values", "member"], setup.Calls);
    }

    /// <summary>
    /// Los datos de la organización («Zona», de catálogo, «Sucursal» y «Rubro», de texto, y «Viejo», dado de baja), la fila de la
    /// persona y las opciones de «Zonas» (Norte dada de baja y Sur activa), como los leen el repositorio y los lectores.
    /// </summary>
    private sealed class Setup
    {
        private FormPersonDataValues? _row;

        public Setup()
        {
            List<FormPersonDataDefinition> organization = [];
            FormPersonDataDefinition Add(string name, FormPersonDataType type, Guid? catalogId)
            {
                var created = FormPersonDataDefinition.Create(name, null, type, catalogId, organization).Value;
                organization.Add(created);
                return created;
            }

            Zone = Add("Zona", FormPersonDataType.Catalog, Zones);
            Branch = Add("Sucursal", FormPersonDataType.Text, null);
            Area = Add("Rubro", FormPersonDataType.Text, null);
            Old = Add("Viejo", FormPersonDataType.Text, null);
            Old.Deactivate();
            Definitions = organization;
        }

        public FormPersonDataDefinition Zone { get; }
        public FormPersonDataDefinition Branch { get; }
        public FormPersonDataDefinition Area { get; }
        public FormPersonDataDefinition Old { get; }
        public IReadOnlyList<FormPersonDataDefinition> Definitions { get; }
        public bool IsMember { get; init; } = true;
        public bool Added { get; private set; }
        public List<string> Calls { get; } = [];
        public List<Guid> LockedData { get; } = [];
        public List<Guid> LockedSources { get; } = [];
        public List<Guid[]> OptionReads { get; } = [];

        public FormPersonDataValues Stored(params (Guid DataId, string Value)[] values)
        {
            _row = FormPersonDataValues.Create(Member);
            _row.Apply(values.ToDictionary(pair => pair.DataId, pair => (string?)pair.Value));
            return _row;
        }

        public Task<Result<FormPersonDataValues>> SaveAsync(uint? version, params (Guid DataId, string? Value)[] values) =>
            new FormPersonDataValueEditor(Repository(), Reader(), Catalogs(), InterfaceStub.Of<IDurableIdempotencyWriter>(new() { ["BindReceipt"] = _ => null }))
                .SaveAsync(new UpdateMemberPersonDataRequest(Member, values.ToDictionary(pair => pair.DataId, pair => pair.Value), version), Ct);

        private IFormPersonDataRepository Repository() => InterfaceStub.Of<IFormPersonDataRepository>(new()
        {
            ["LockForValuesAsync"] = args =>
            {
                Calls.Add("lock values");
                LockedData.AddRange((IReadOnlyCollection<Guid>)args[0]!);
                Assert.Equal(Member, args[1]);
                return Task.CompletedTask;
            },
            ["ListAllAsync"] = _ =>
            {
                Calls.Add("definitions");
                return Task.FromResult(Definitions);
            },
            ["LockSourcesAsync"] = args =>
            {
                Calls.Add("lock sources");
                LockedSources.AddRange((IReadOnlyCollection<Guid>)args[0]!);
                return Task.CompletedTask;
            },
            ["GetValuesAsync"] = _ =>
            {
                Calls.Add("row");
                return Task.FromResult(_row);
            },
            ["AddValues"] = args =>
            {
                Added = true;
                _row = (FormPersonDataValues)args[0]!;
                return null;
            },
        });

        private IFormPersonDataReader Reader() => InterfaceStub.Of<IFormPersonDataReader>(new()
        {
            ["IsMemberAsync"] = args =>
            {
                Calls.Add("member");
                Assert.Equal(Member, args[0]);
                return Task.FromResult(IsMember);
            },
        });

        private IFormCatalogReader Catalogs() => InterfaceStub.Of<IFormCatalogReader>(new()
        {
            ["ListOptionsByIdsAsync"] = args =>
            {
                Assert.Equal(Zones, args[0]);
                var ids = ((IReadOnlyCollection<Guid>)args[1]!).ToArray();
                OptionReads.Add(ids);
                FormCatalogOptionRow[] options = [new(North, "N", "N", "Norte", 0, IsActive: false), new(South, "S", "S", "Sur", 1, IsActive: true)];
                return Task.FromResult<IReadOnlyList<FormCatalogOptionRow>>([.. options.Where(option => ids.Contains(option.Id))]);
            },
        });
    }
}
