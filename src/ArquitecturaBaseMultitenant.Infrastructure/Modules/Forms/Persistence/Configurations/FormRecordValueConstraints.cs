using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

internal static class FormRecordValueConstraints
{
    public const string SingleValue = """num_nonnulls("TextValue", "NumberValue", "DateValue", "BoolValue", "ChoiceId") = 1 AND ("NumberValue" IS NULL OR "NumberValue" <> 'NaN') AND (("ChoiceId" IS NOT NULL) = ("ChoiceLabel" IS NOT NULL)) AND ("ChoiceId" IS NOT NULL OR ("CatalogId" IS NULL AND "ChoiceCode" IS NULL AND "ChoiceDetail" IS NULL AND "ChoiceValue" IS NULL AND "ChoiceFields" IS NULL))""";
    public const string PositionedValue = SingleValue + """ AND "Position" >= 0 AND ("Type" = 'MultiChoice' OR ("Type" <> 'Location' AND "Position" = 0) OR ("Type" = 'Location' AND "NumberValue" IS NOT NULL AND (("Position" = 0 AND "NumberValue" BETWEEN -90 AND 90) OR ("Position" = 1 AND "NumberValue" BETWEEN -180 AND 180) OR ("Position" = 2 AND "NumberValue" BETWEEN 0 AND 100000))))""";
    public const string Currency = """("Currency" IS NULL OR ("Type" = 'Calculation' AND "Currency" ~ '^[A-Z]{3}$')) AND ("Type" <> 'Calculation' OR "NumberValue" IS NOT NULL)""";
    public static readonly string LogicValue = $"{Currency} AND (\"Type\" <> '{nameof(FormQuestionType.Rows)}' OR (\"NumberValue\" IS NOT NULL AND \"NumberValue\" BETWEEN 1 AND {FormCatalogValueText.Number(FormDraftLogic.MaxRows)} AND \"NumberValue\" = trunc(\"NumberValue\")))";
}
