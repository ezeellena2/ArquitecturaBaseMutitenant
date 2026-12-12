using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Phones;
using ArquitecturaBaseMultitenant.Infrastructure.ReferenceData;
using ArquitecturaBaseMultitenant.Infrastructure.Time;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>
/// E15 · B8 («El Excel»): la hoja «Respuestas» («Responses») con los encabezados fijos en el idioma del pedido y «Es cliente» solo si
/// alguna fila es de un cliente (206); números, fechas, fecha y hora y sí/no como tipos de Excel; un número de 16 cifras como texto;
/// un texto con <c>=</c> tal cual (lo protege el adaptador); «elegir varias» unida con «; »; la columna «pregunta · valor» de un
/// catálogo tipado y los campos sellados con su tipo; vacía sin respuesta y «—» si la pregunta no existía; todas las preguntas o solo
/// las visibles; y el archivo con la fecha de hoy en la zona de quien exporta.
/// </summary>
public sealed class FormRecordSheetBuilderTests
{
    private const string Zone = "America/Argentina/Buenos_Aires";
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 1, 30, 0, TimeSpan.Zero);

    private static readonly Guid V1 = Guid.NewGuid();
    private static readonly Guid V2 = Guid.NewGuid();
    private static readonly Guid CatalogId = Guid.NewGuid();
    private static readonly Guid Name = Guid.NewGuid();
    private static readonly Guid Liters = Guid.NewGuid();
    private static readonly Guid Visit = Guid.NewGuid();
    private static readonly Guid Urgent = Guid.NewGuid();
    private static readonly Guid Faults = Guid.NewGuid();
    private static readonly Guid Customer = Guid.NewGuid();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Headers_follow_the_language_of_the_request_and_add_is_customer_only_with_a_customer()
    {
        var spanish = await SheetAsync("es-AR", withCustomer: true);
        Assert.Equal("Respuestas", spanish.Layout.Name);
        Assert.Equal(
        [
            "N°", "Recibida", "Cargó", "Es cliente", "Canal", "Estado", "Empresas", "Nombre", "Litros", "Visita", "Urgente", "Fallas", "Cliente",
            "Cliente · Valor", "Cliente · CUIT", "Cliente · Cupo", "Cliente · Alta", "Cliente · Activo",
        ], spanish.Layout.Headers);

        var english = await SheetAsync("en-US", withCustomer: false);
        Assert.Equal("Responses", english.Layout.Name);
        Assert.Equal(["No.", "Received", "Submitted by", "Channel", "Status", "Companies"], english.Layout.Headers.Take(6).ToArray());
        Assert.Contains("Cliente · Value", english.Layout.Headers);
    }

    [Fact]
    public async Task Cells_keep_their_excel_type_and_long_numbers_go_as_text()
    {
        var sheet = await SheetAsync("es-AR", withCustomer: true);
        var cells = Cells(sheet, sheet.Row(FullRow()));

        Assert.Equal("VIS-7", cells["N°"].Text);
        // Las 22 UTC son las 19 en Buenos Aires.
        Assert.Equal(new DateTime(2026, 12, 4, 19, 0, 0), cells["Recibida"].Timestamp);
        Assert.Equal("dd/mm/yyyy\\, hh:mm", cells["Recibida"].Format);
        Assert.Equal("Ana", cells["Cargó"].Text);
        Assert.Equal("—", cells["Es cliente"].Text);
        Assert.Equal("WhatsApp", cells["Canal"].Text);
        Assert.Equal("Norte; Sur", cells["Empresas"].Text);
        Assert.Equal("=SUMA(A1)", cells["Nombre"].Text);
        Assert.Equal(("1234567890123456", (decimal?)null), (cells["Litros"].Text, cells["Litros"].Number));
        Assert.Equal((new DateOnly(2026, 3, 31), "dd/mm/yyyy"), (cells["Visita"].Date!.Value, cells["Visita"].Format));
        Assert.True(cells["Urgente"].Boolean);
        Assert.Equal("Frío; Ruido", cells["Fallas"].Text);
        Assert.Equal("Frigorífico", cells["Cliente"].Text);
        Assert.Equal((1500m, "#,##0"), (cells["Cliente · Valor"].Number!.Value, cells["Cliente · Valor"].Format));
        Assert.Equal("30-1", cells["Cliente · CUIT"].Text);
        Assert.Equal((1500.5m, "#,##0.0"), (cells["Cliente · Cupo"].Number!.Value, cells["Cliente · Cupo"].Format));
        Assert.Equal(new DateOnly(2026, 1, 2), cells["Cliente · Alta"].Date);
        Assert.False(cells["Cliente · Activo"].Boolean);

        var english = await SheetAsync("en-US", withCustomer: true);
        var inEnglish = Cells(english, english.Row(FullRow()));
        Assert.Equal("mm/dd/yyyy\\, h:mm AM/PM", inEnglish["Received"].Format);
        Assert.Equal("mm/dd/yyyy", inEnglish["Visita"].Format);
    }

    [Fact]
    public async Task An_unanswered_question_is_blank_and_one_that_did_not_exist_is_a_dash()
    {
        var sheet = await SheetAsync("es-AR", withCustomer: true);
        var cells = Cells(sheet, sheet.Row(OldRow(name: null)));

        Assert.Equal("Cliente", cells["Cargó"].Text);
        Assert.Equal("Sí", cells["Es cliente"].Text);
        Assert.Equal(FormRecordCell.Blank, cells["Empresas"]);
        Assert.Equal(FormRecordCell.Blank, cells["Nombre"]);
        Assert.Equal("—", cells["Litros"].Text);
        // La opción elegida no tenía cupo: vacía, porque la pregunta sí existía.
        Assert.Equal(FormRecordCell.Blank, cells["Cliente · Cupo"]);
        Assert.Equal("30-2", cells["Cliente · CUIT"].Text);
        Assert.Equal("12.5", FormCatalogValueText.Number(Cells(sheet, sheet.Row(FullRow(liters: "12.5")))["Litros"].Number!.Value));

        var member = Cells(sheet, sheet.Row(FullRow() with
        {
            Respondent = new FormRecordRespondentResponse(FormRespondentKind.Member, Guid.NewGuid(), null),
        }));
        Assert.Equal("Persona sin información", member["Cargó"].Text);
    }

    [Fact]
    public async Task Location_exports_three_numeric_columns_and_preserves_old_version_dashes()
    {
        var fieldId = Guid.NewGuid();
        var schema = FormRecordColumnsBuilder.Build(new FormRecordSchemaSourceRow(Guid.NewGuid(), "Visita", "VIS", V2,
            [new FormRecordVersionSnapshotRow(V1, 1, "Visita", "v1"), new FormRecordVersionSnapshotRow(V2, 2, "Visita", "v2")], [],
            new Dictionary<Guid, FormRecordCatalogSummaryRow>()),
            questionsJson => questionsJson == "v2" ? [Question(fieldId, FormQuestionType.Location, "GPS")] : []);
        var sheet = await SheetAsync("es-AR", withCustomer: false, schema: schema);
        var point = new FormRecordLocationValueResponse(-34.603722m, -58.381592m, 9.125m);
        var answer = FullRow() with { Values = new Dictionary<Guid, FormRecordValueResponse?> { [fieldId] = point } };
        var numeric = Cells(sheet, sheet.Row(answer));
        Assert.Equal(point.Latitude, numeric["GPS · Latitud"].Number);
        Assert.Equal(point.Longitude, numeric["GPS · Longitud"].Number);
        Assert.Equal(point.AccuracyMeters, numeric["GPS · Precisión (m)"].Number);

        var unanswered = Cells(sheet, sheet.Row(answer with
        {
            Values = new Dictionary<Guid, FormRecordValueResponse?> { [fieldId] = null },
        }));
        var old = Cells(sheet, sheet.Row(OldRow(name: null)));
        foreach (var label in new[] { "GPS · Latitud", "GPS · Longitud", "GPS · Precisión (m)" })
        {
            Assert.Equal(FormRecordCell.Blank, unanswered[label]);
            Assert.Equal("—", old[label].Text);
        }
    }

    [Fact]
    public async Task Visible_columns_follow_the_keys_and_unknown_keys_add_nothing()
    {
        var sheet = await SheetAsync("es-AR", withCustomer: false, FormRecordExportColumns.Visible,
            ["channel", $"field:{Liters:D}", $"field:{Customer:D}:cupo", "field:otra", "number"]);

        Assert.Equal(["N°", "Canal", "Estado", "Litros", "Cliente · Cupo"], sheet.Layout.Headers);
        Assert.Equal(5, sheet.Row(FullRow()).Count);
    }

    [Fact]
    public async Task All_questions_bring_the_filter_fields_and_only_the_visible_ones_follow_columns()
    {
        // E16: la planilla oculta por defecto la subcolumna de un filtro, pero «Todas las preguntas» la trae como a cualquier campo.
        var zone = new FormCatalogField(Guid.NewGuid(), "zona", "Zona", FormCatalogFieldType.Text, null, false, false, null, null, null, 0,
            true, FormCatalogFieldRole.Filter);
        var schema = FormRecordColumnsBuilder.Build(new FormRecordSchemaSourceRow(Guid.NewGuid(), "Visita", "VIS", V2,
            [new FormRecordVersionSnapshotRow(V2, 2, "Visita técnica", "v2")], [],
            new Dictionary<Guid, FormRecordCatalogSummaryRow>
            {
                [CatalogId] = new(CatalogId, "Clientes", FormCatalogSource.Manual, FormCatalogValueType.Text, [zone]),
            }), _ => [Question(Customer, FormQuestionType.Choice, "Cliente", catalogId: CatalogId)]);
        var row = FullRow() with
        {
            Values = new Dictionary<Guid, FormRecordValueResponse?>
            {
                [Customer] = new FormRecordChoicesValueResponse([Choice("Frigorífico", null,
                    Field("zona", FormCatalogFieldType.Text, "\"Norte\"") with { Role = FormCatalogFieldRole.Filter })]),
            },
        };

        var all = await SheetAsync("es-AR", withCustomer: false, schema: schema);
        Assert.Equal(["Cliente", "Cliente · Zona"], all.Layout.Headers.Skip(6));
        Assert.Equal("Norte", Cells(all, all.Row(row))["Cliente · Zona"].Text);

        var visible = await SheetAsync("es-AR", withCustomer: false, FormRecordExportColumns.Visible, [$"field:{Customer:D}"], schema: schema);
        Assert.Equal(["N°", "Estado", "Cliente"], visible.Layout.Headers);
    }

    [Fact]
    public async Task The_file_is_named_after_the_form_with_today_in_the_exporter_zone()
    {
        Assert.Equal("Visita técnica-2026-12-04.xlsx", (await SheetAsync("es-AR", withCustomer: false)).FileName);
        Assert.Equal("Visita técnica-2026-12-05.xlsx", (await SheetAsync("es-AR", withCustomer: false, zone: TimeZoneInfo.Utc.Id)).FileName);
    }

    [Fact]
    public void The_budget_lives_within_the_barrier()
    {
        Assert.Equal(TimeSpan.FromSeconds(30), new FormsOptions().RecordExports.Budget);
        Assert.False(FormsOptions.IsValid(new FormsOptions { RecordExports = new FormRecordExportOptions { Budget = TimeSpan.Zero } }));
        Assert.False(FormsOptions.IsValid(new FormsOptions
        {
            RecordExports = new FormRecordExportOptions { Budget = FormWorkLease.MaxDuration + TimeSpan.FromSeconds(1) },
        }));
    }

    private static async Task<FormRecordSheet> SheetAsync(string culture, bool withCustomer,
        FormRecordExportColumns columns = FormRecordExportColumns.All, IReadOnlyCollection<string>? visibleKeys = null, string zone = Zone,
        FormRecordSchema? schema = null)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var catalog = new JsonReferenceDataCatalog();
            var clock = new FakeTimeProvider(Now);
            var zones = new TimeZoneService(clock);
            var formatter = new DisplayFormatter(catalog, catalog, catalog, catalog, catalog, new LibPhoneNumberDisplayFormatter(), zones, clock);
            return await new FormRecordSheetBuilder(formatter, zones, clock)
                .CreateAsync(schema ?? Schema(), columns, visibleKeys, withCustomer, zone, [], Ct);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    private static Dictionary<string, FormRecordCell> Cells(FormRecordSheet sheet, IReadOnlyList<FormRecordCell> row) =>
        sheet.Layout.Headers.Select((header, index) => (header, index)).ToDictionary(pair => pair.header, pair => row[pair.index]);

    // v1 tenía solo «Nombre» y «Cliente»; la v2, activa, suma litros, la visita, urgente y fallas. «Cliente» es de un catálogo de
    // valor entero, con cuatro campos sellados.
    private static FormRecordSchema Schema()
    {
        var customer = Question(Customer, FormQuestionType.Choice, "Cliente", catalogId: CatalogId);
        Dictionary<string, IReadOnlyList<FormDraftQuestion>> versions = new(StringComparer.Ordinal)
        {
            ["v1"] = [Question(Name, FormQuestionType.ShortText, "Nombre"), customer],
            ["v2"] =
            [
                Question(Name, FormQuestionType.ShortText, "Nombre"),
                Question(Liters, FormQuestionType.Number, "Litros"),
                Question(Visit, FormQuestionType.Date, "Visita"),
                Question(Urgent, FormQuestionType.YesNo, "Urgente"),
                Question(Faults, FormQuestionType.MultiChoice, "Fallas"),
                customer,
            ],
        };
        return FormRecordColumnsBuilder.Build(new FormRecordSchemaSourceRow(Guid.NewGuid(), "Visita", "VIS", V2,
            [new FormRecordVersionSnapshotRow(V1, 1, "Visita", "v1"), new FormRecordVersionSnapshotRow(V2, 2, "Visita técnica", "v2")],
            [
                new FormRecordSealedCatalogFieldRow(Customer, Guid.NewGuid(), "cuit", "CUIT", FormCatalogFieldType.Text, 0),
                new FormRecordSealedCatalogFieldRow(Customer, Guid.NewGuid(), "cupo", "Cupo", FormCatalogFieldType.DecimalNumber, 1),
                new FormRecordSealedCatalogFieldRow(Customer, Guid.NewGuid(), "alta", "Alta", FormCatalogFieldType.Date, 2),
                new FormRecordSealedCatalogFieldRow(Customer, Guid.NewGuid(), "activo", "Activo", FormCatalogFieldType.YesNo, 3),
            ],
            new Dictionary<Guid, FormRecordCatalogSummaryRow>
            {
                [CatalogId] = new(CatalogId, "Clientes", FormCatalogSource.Manual, FormCatalogValueType.WholeNumber, []),
            }), json => versions[json]);
    }

    private static FormRecordRowResponse FullRow(string liters = "1234567890123456") => new(Guid.NewGuid(), "VIS-7", 2,
        new DateTime(2026, 12, 4, 22, 0, 0, DateTimeKind.Utc), "whatsapp",
        new FormRecordRespondentResponse(FormRespondentKind.Member, Guid.NewGuid(), " Ana "),
        [new FormRecordCompanyResponse(Guid.NewGuid(), "Norte"), new FormRecordCompanyResponse(Guid.NewGuid(), "Sur")],
        new Dictionary<Guid, FormRecordValueResponse?>
        {
            [Name] = new FormRecordTextValueResponse("=SUMA(A1)"),
            [Liters] = new FormRecordNumberValueResponse(liters),
            [Visit] = new FormRecordDateValueResponse(new DateOnly(2026, 3, 31)),
            [Urgent] = new FormRecordBoolValueResponse(true),
            [Faults] = new FormRecordChoicesValueResponse([Choice("Frío"), Choice("Ruido")]),
            [Customer] = new FormRecordChoicesValueResponse([Choice("Frigorífico", "1500",
                Field("cuit", FormCatalogFieldType.Text, "\"30-1\""),
                Field("cupo", FormCatalogFieldType.DecimalNumber, "\"1500.5\""),
                Field("alta", FormCatalogFieldType.Date, "\"2026-01-02\""),
                Field("activo", FormCatalogFieldType.YesNo, "false"))]),
        });

    // Una respuesta de la v1, de un cliente sin nombre: sin litros (no existía) y sin el cupo en su opción.
    private static FormRecordRowResponse OldRow(string? name) => new(Guid.NewGuid(), "VIS-1", 1,
        new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc), "whatsapp",
        new FormRecordRespondentResponse(FormRespondentKind.Contact, Guid.NewGuid(), name), [],
        new Dictionary<Guid, FormRecordValueResponse?>
        {
            [Name] = null,
            [Customer] = new FormRecordChoicesValueResponse([Choice("Sur", "200", Field("cuit", FormCatalogFieldType.Text, "\"30-2\""))]),
        });

    private static FormRecordChoiceResponse Choice(string label, string? value = null, params FormRecordChoiceFieldResponse[] fields) =>
        new(Guid.NewGuid(), label, null, null, value, value is null ? null : "Clientes", fields);

    private static FormRecordChoiceFieldResponse Field(string key, FormCatalogFieldType type, string json) =>
        new(key, key, type, JsonDocument.Parse(json).RootElement.Clone());

    private static FormDraftQuestion Question(Guid fieldId, FormQuestionType type, string label, Guid? catalogId = null) =>
        new(fieldId, type, label, Help: null, Required: false, MaxLength: null, Decimals: null, MinSelections: null, MaxSelections: null,
            catalogId, Presentation: null, Options: []);
}
