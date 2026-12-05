using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Forms;

public sealed class FormRecordsReadDomainTests
{
    private static readonly DateTime NowUtc = new(2026, 12, 4, 14, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Dashboard_settings_accepts_hidden_cards_count_and_sum_up_to_100_keys_and_replaces_cleanly()
    {
        var userId = Guid.NewGuid();
        var definitionId = Guid.NewGuid();
        var choiceFieldId = Guid.NewGuid();
        var sumFieldId = Guid.NewGuid();

        var created = FormDashboardSettings.Create(
            userId,
            definitionId,
            ["received", $"choice:{choiceFieldId:D}", "received"],
            new Dictionary<string, string>
            {
                ["respondents"] = "count",
                [$"choice:{choiceFieldId:D}"] = $"sum:{sumFieldId:N}",
            },
            NowUtc);

        Assert.True(created.IsSuccess);
        var entity = created.Value;
        Assert.Equal(userId, entity.UserId);
        Assert.Equal(definitionId, entity.DefinitionId);
        Assert.Equal(NowUtc, entity.UpdatedAtUtc);

        var data = entity.ReadSettings();
        Assert.Equal(["received", $"choice:{choiceFieldId:D}"], data.HiddenCards);
        Assert.Equal("count", data.CountBy["respondents"]);
        Assert.Equal($"sum:{sumFieldId:D}", data.CountBy[$"choice:{choiceFieldId:D}"]);

        var laterUtc = NowUtc.AddMinutes(5);
        var replaced = entity.Replace(["respondents"], new Dictionary<string, string>(), laterUtc);
        Assert.True(replaced.IsSuccess);
        Assert.Equal(laterUtc, entity.UpdatedAtUtc);
        Assert.Equal(["respondents"], entity.ReadSettings().HiddenCards);
        Assert.Empty(entity.ReadSettings().CountBy);
    }

    [Fact]
    public void Dashboard_settings_rejects_more_than_100_combined_keys_or_invalid_count_by_values()
    {
        var userId = Guid.NewGuid();
        var definitionId = Guid.NewGuid();
        var hidden = Enumerable.Range(1, 60).Select(i => $"choice:{i:00000000-0000-0000-0000-000000000000}").ToArray();
        var countBy = Enumerable.Range(1, 41).ToDictionary(
            i => $"card-{i}",
            _ => "count");

        var tooMany = FormDashboardSettings.Create(userId, definitionId, hidden, countBy, NowUtc);
        Assert.True(tooMany.IsFailure);
        Assert.Equal(FormDashboardErrors.SettingsInvalidCode, tooMany.Error.Code);

        var badCountBy = FormDashboardSettings.Create(
            userId,
            definitionId,
            [],
            new Dictionary<string, string> { ["respondents"] = "avg:123" },
            NowUtc);
        Assert.True(badCountBy.IsFailure);
        Assert.Equal(FormDashboardErrors.SettingsInvalidCode, badCountBy.Error.Code);

        var emptyGuidSum = FormDashboardSettings.Create(
            userId,
            definitionId,
            [],
            new Dictionary<string, string> { ["respondents"] = $"sum:{Guid.Empty:D}" },
            NowUtc);
        Assert.True(emptyGuidSum.IsFailure);
        Assert.Equal(FormDashboardErrors.SettingsInvalidCode, emptyGuidSum.Error.Code);
    }

    [Fact]
    public void Record_catalog_field_validates_and_trims_sealed_metadata()
    {
        var definitionId = Guid.NewGuid();
        var fieldId = Guid.NewGuid();
        var catalogFieldId = Guid.NewGuid();

        var sealedField = FormRecordCatalogField.Create(
            definitionId,
            fieldId,
            catalogFieldId,
            " cuit ",
            " CUIT ",
            FormCatalogFieldType.Text,
            2);

        Assert.Equal(definitionId, sealedField.DefinitionId);
        Assert.Equal(fieldId, sealedField.FieldId);
        Assert.Equal(catalogFieldId, sealedField.CatalogFieldId);
        Assert.Equal("cuit", sealedField.Key);
        Assert.Equal("CUIT", sealedField.Name);
        Assert.Equal(FormCatalogFieldType.Text, sealedField.Type);
        Assert.Equal(2, sealedField.Position);

        Assert.Throws<ArgumentOutOfRangeException>(() => FormRecordCatalogField.Create(
            definitionId, fieldId, catalogFieldId, "cuit", "CUIT", FormCatalogFieldType.Text, -1));
    }

    [Fact]
    public void Work_lease_assigns_catalogs_and_records_lanes_and_rejects_mismatched_lane_and_kind()
    {
        var userId = Guid.NewGuid();

        Assert.Equal(FormWorkLeaseLane.Catalogs, FormWorkLease.LaneOf(FormWorkLeaseKind.Preview));
        Assert.Equal(FormWorkLeaseLane.Catalogs, FormWorkLease.LaneOf(FormWorkLeaseKind.Apply));
        Assert.Equal(FormWorkLeaseLane.Catalogs, FormWorkLease.LaneOf(FormWorkLeaseKind.Export));
        Assert.Equal(FormWorkLeaseLane.Records, FormWorkLease.LaneOf(FormWorkLeaseKind.RecordExport));

        var exportLease = FormWorkLease.RecordExport(userId, NowUtc);
        Assert.Equal(FormWorkLeaseLane.Records, exportLease.Lane);
        Assert.Equal(FormWorkLeaseKind.RecordExport, exportLease.Kind);

        Assert.Throws<ArgumentException>(() =>
            FormWorkLease.Create(userId, FormWorkLeaseLane.Catalogs, FormWorkLeaseKind.RecordExport, NowUtc));
        Assert.Throws<ArgumentException>(() =>
            FormWorkLease.Create(userId, FormWorkLeaseLane.Records, FormWorkLeaseKind.Preview, NowUtc));
    }
}
