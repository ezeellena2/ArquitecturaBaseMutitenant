using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>
/// Guardar un dato de las personas (E16, B3) sigue guardado.md: bloqueos, lecturas, reglas y escrituras. Una regla que frena el
/// guardado deja el dato seguido como estaba: no lo reactiva, no le cambia el nombre ni el tipo y no borra valores.
/// </summary>
public sealed class FormPersonDataEditorTests
{
    private static readonly Guid Zones = Guid.CreateVersion7();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reactivating_with_a_repeated_name_is_a_duplicate_and_leaves_the_item_inactive_and_with_its_name()
    {
        var setup = new Setup();
        setup.Zone.Deactivate();

        var saved = await setup.UpdateAsync(setup.Zone, "Rubro", FormPersonDataType.Text, null, isActive: true);

        Assert.Equal(FormPersonDataErrors.NameDuplicateCode, saved.Error.Code);
        Assert.Equal(("Zona", false), (setup.Zone.Name, setup.Zone.IsActive));
    }

    [Fact]
    public async Task Changing_the_source_without_confirming_counts_the_values_before_touching_the_item_and_removes_none()
    {
        var setup = new Setup();

        var saved = await setup.UpdateAsync(setup.Zone, "Zona de reparto", FormPersonDataType.Catalog, Zones, isActive: true);

        Assert.Equal(FormPersonDataErrors.ValueRemovalNotConfirmedCode, saved.Error.Code);
        Assert.Equal(("Zona", FormPersonDataType.Text, (Guid?)null), (setup.Zone.Name, setup.Zone.Type, setup.Zone.CatalogId));
        Assert.Equal(["lock", "item", "definitions", "usages", "source", "count"], setup.Calls);
    }

    [Fact]
    public async Task Confirming_reads_the_rows_with_the_value_before_writing_and_clears_only_that_value()
    {
        var setup = new Setup();

        var saved = await setup.UpdateAsync(setup.Zone, "Zona", FormPersonDataType.Catalog, Zones, isActive: true, confirm: true);

        Assert.True(saved.IsSuccess);
        Assert.Equal((FormPersonDataType.Catalog, (Guid?)Zones), (setup.Zone.Type, setup.Zone.CatalogId));
        Assert.Equal(["lock", "item", "definitions", "usages", "source", "rows"], setup.Calls);
        Assert.Equal(new Dictionary<Guid, string> { [setup.Area.Id] = "Frío" }, setup.Row.ReadValues());
    }

    private sealed class Setup
    {
        private readonly List<FormPersonDataDefinition> _organization = [];

        public Setup()
        {
            Zone = Add("Zona");
            Area = Add("Rubro");
            Row = FormPersonDataValues.Create(Guid.CreateVersion7());
            Row.Apply(new Dictionary<Guid, string?> { [Zone.Id] = "Centro", [Area.Id] = "Frío" });
        }

        public FormPersonDataDefinition Zone { get; }
        public FormPersonDataDefinition Area { get; }
        public FormPersonDataValues Row { get; }
        public List<string> Calls { get; } = [];

        public Task<Result<FormPersonDataDefinition>> UpdateAsync(FormPersonDataDefinition data, string name, FormPersonDataType type,
            Guid? catalogId, bool isActive, bool confirm = false) =>
            new FormPersonDataEditor(Repository(), Reader(), Catalogs(), InterfaceStub.Of<IDurableIdempotencyWriter>(new() { ["BindReceipt"] = _ => null })).UpdateAsync(
                new UpdateFormPersonDataRequest(data.Id, name, type, catalogId, isActive, data.Version, confirm), canReadForms: true, Ct);

        private FormPersonDataDefinition Add(string name)
        {
            var created = FormPersonDataDefinition.Create(name, null, FormPersonDataType.Text, null, _organization);
            Assert.True(created.IsSuccess);
            _organization.Add(created.Value);
            return created.Value;
        }

        private IFormPersonDataRepository Repository() => InterfaceStub.Of<IFormPersonDataRepository>(new()
        {
            ["LockForDefinitionAsync"] = _ =>
            {
                Calls.Add("lock");
                return Task.CompletedTask;
            },
            ["GetByIdAsync"] = args =>
            {
                Calls.Add("item");
                return Task.FromResult<FormPersonDataDefinition?>(_organization.Single(data => data.Id == (Guid)args[0]!));
            },
            ["ListAllAsync"] = _ =>
            {
                Calls.Add("definitions");
                return Task.FromResult<IReadOnlyList<FormPersonDataDefinition>>(_organization);
            },
            ["ListValuesWithAsync"] = _ =>
            {
                Calls.Add("rows");
                return Task.FromResult<IReadOnlyList<FormPersonDataValues>>([Row]);
            },
        });

        private IFormPersonDataReader Reader() => InterfaceStub.Of<IFormPersonDataReader>(new()
        {
            ["ListUsagesAsync"] = _ =>
            {
                Calls.Add("usages");
                return Task.FromResult<IReadOnlyList<FormPersonDataUsageRow>>([]);
            },
            ["CountValuesAsync"] = _ =>
            {
                Calls.Add("count");
                return Task.FromResult(1);
            },
        });

        private IFormCatalogReader Catalogs() => InterfaceStub.Of<IFormCatalogReader>(new()
        {
            ["ListFieldSourcesAsync"] = _ =>
            {
                Calls.Add("source");
                return Task.FromResult<IReadOnlyList<FormCatalogFieldSourceRow>>(
                    [new FormCatalogFieldSourceRow(Zones, "Zonas", FormCatalogSource.Manual, IsActive: true)]);
            },
        });
    }
}
