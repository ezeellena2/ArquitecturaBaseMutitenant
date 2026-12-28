using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Capabilities;

/// <summary>
/// ADR 0074, pilar 2: la consulta de un reporte se valida contra su dataset antes de tocar la base; cada rechazo lleva su código
/// <c>Reports.Query.*</c> y el campo de la consulta, para que el modelo la corrija.
/// </summary>
public sealed class ReportQueryValidatorTests
{
    private static readonly ReportFilterOperator[] Equality = [ReportFilterOperator.Eq, ReportFilterOperator.Neq, ReportFilterOperator.In];

    private static readonly ReportDatasetDefinition Sales = new()
    {
        Key = "sales",
        Version = 1,
        Access = Access.Business,
        Permissions = ["sales.read"],
        Exposure = CapabilityExposure.Organization,
        Routes = [],
        Screen = "business.home",
        CompanyDimension = "company",
        Dimensions =
        [
            new("status", ReportDimensionType.Enum, Equality, Groupable: true, Sortable: true),
            new("name", ReportDimensionType.Text, [ReportFilterOperator.Eq, ReportFilterOperator.Contains], Groupable: false, Sortable: false),
            new("created_at", ReportDimensionType.Date, [.. Enum.GetValues<ReportFilterOperator>().Where(op => op != ReportFilterOperator.Contains)],
                Groupable: true, Sortable: true),
            new("company", ReportDimensionType.Uuid, Equality, Groupable: true, Sortable: true),
            new("paid", ReportDimensionType.Bool, [ReportFilterOperator.Eq], Groupable: true, Sortable: true),
            new("currency", ReportDimensionType.Currency, Equality, Groupable: true, Sortable: true),
        ],
        Metrics =
        [
            new("count", ReportMetricKind.Count),
            new("orders", ReportMetricKind.CountDistinct, Of: "company"),
            new("total", ReportMetricKind.Sum, Of: "amount", Money: "currency"),
        ],
    };

    private readonly ReportQueryPolicy _policy = new([new Source()]);

    [Fact]
    public void A_null_metric_key_is_rejected_before_resolving_dataset_fields()
    {
        var query = Query(metrics: [new("count"), new(Key: null!)]);

        AssertRejected(_policy.CheckShape(query), ReportQueryErrors.UnknownDimensionCode, "metrics.1");
    }

    [Theory]
    [InlineData("status", ReportFilterOperator.Eq, "Active")]
    [InlineData("status", ReportFilterOperator.Neq, "Removed")]
    [InlineData("name", ReportFilterOperator.Eq, "Ana")]
    [InlineData("name", ReportFilterOperator.Contains, "ña")]
    [InlineData("created_at", ReportFilterOperator.Eq, "2026-11-02")]
    [InlineData("created_at", ReportFilterOperator.Neq, "2026-11-02")]
    [InlineData("created_at", ReportFilterOperator.Gt, "2026-11-02")]
    [InlineData("created_at", ReportFilterOperator.Gte, "2026-11-02")]
    [InlineData("created_at", ReportFilterOperator.Lt, "2026-11-02")]
    [InlineData("created_at", ReportFilterOperator.Lte, "2026-11-02")]
    [InlineData("company", ReportFilterOperator.Eq, "6f1c1f8e-2b6a-4f3e-9a41-0d3c8b1e7a55")]
    [InlineData("paid", ReportFilterOperator.Eq, "true")]
    [InlineData("currency", ReportFilterOperator.Eq, "ARS")]
    public void Each_single_value_operator_the_dimension_declares_passes(string dimension, ReportFilterOperator op, string value)
    {
        var result = _policy.Check(Query(filters: [new ReportFilter(dimension, op, Value: value)]));

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        Assert.Same(Sales, result.Value);
    }

    [Fact]
    public void In_and_between_pass_with_their_own_shape()
    {
        var result = _policy.Check(Query(filters:
        [
            new ReportFilter("status", ReportFilterOperator.In, Values: ["Active", "Pending"]),
            new ReportFilter("created_at", ReportFilterOperator.Between, From: "2026-11-01", To: "2026-11-30"),
            new ReportFilter("created_at", ReportFilterOperator.In, Values: ["2026-11-01", "2026-11-08"]),
        ]));

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
    }

    [Theory]
    [InlineData("name", ReportFilterOperator.Gt, "Ana")]          // un rango fuera de una fecha
    [InlineData("status", ReportFilterOperator.Contains, "Act")]  // contains fuera de un texto
    [InlineData("paid", ReportFilterOperator.Neq, "true")]        // lo que la dimensión no declara
    public void An_operator_the_dimension_does_not_allow_is_OperatorNotAllowed(string dimension, ReportFilterOperator op, string value)
    {
        AssertRejected(_policy.Check(Query(filters: [new ReportFilter(dimension, op, Value: value)])),
            ReportQueryErrors.OperatorNotAllowedCode, "filters.0");
    }

    [Theory]
    [InlineData("created_at", "2026-13-01")]
    [InlineData("created_at", "2026-11-02T03:00:00Z")]
    [InlineData("created_at", "9999-12-31")]
    [InlineData("company", "not-a-guid")]
    [InlineData("company", "00000000-0000-0000-0000-000000000000")]
    [InlineData("paid", "yes")]
    [InlineData("currency", "ars")]
    [InlineData("status", "Act ive")]
    [InlineData("name", "   ")]
    public void A_value_that_does_not_read_as_its_type_is_InvalidValue(string dimension, string value)
    {
        AssertRejected(_policy.Check(Query(filters: [new ReportFilter(dimension, ReportFilterOperator.Eq, Value: value)])),
            ReportQueryErrors.InvalidValueCode, "filters.0");
    }

    [Fact]
    public void A_filter_with_the_shape_of_another_operator_is_InvalidValue()
    {
        AssertRejected(_policy.Check(Query(filters:
        [
            new ReportFilter("status", ReportFilterOperator.In, Value: "Active"),
            new ReportFilter("created_at", ReportFilterOperator.Between, From: "2026-11-30", To: "2026-11-01"),
        ])), ReportQueryErrors.InvalidValueCode, "filters.0", "filters.1");
    }

    [Fact]
    public void An_unknown_dimension_metric_or_sort_is_UnknownDimension()
    {
        AssertRejected(_policy.Check(Query(filters: [new ReportFilter("salary", ReportFilterOperator.Eq, Value: "1")],
                groupBy: [new ReportGrouping("country")], metrics: [new ReportMetricSelection("count"), new ReportMetricSelection("profit")],
                sort: [new ReportSort("height")])),
            ReportQueryErrors.UnknownDimensionCode, "filters.0", "groupBy.0", "metrics.1", "sort.0");
    }

    [Fact]
    public void An_unknown_dataset_or_version_is_UnknownDataset()
    {
        Assert.Equal(ReportQueryErrors.UnknownDatasetCode, _policy.Check(Query() with { Dataset = "salaries" }).Error.Code);
        Assert.Equal(ReportQueryErrors.UnknownDatasetCode, _policy.Check(Query() with { Version = 2 }).Error.Code);
    }

    [Fact]
    public void A_date_groups_only_with_a_bucket_and_a_bucket_only_on_a_date()
    {
        Assert.True(_policy.Check(Query(groupBy: [new ReportGrouping("created_at", ReportDateBucket.Week)])).IsSuccess);
        AssertRejected(_policy.Check(Query(groupBy: [new ReportGrouping("created_at"), new ReportGrouping("status", ReportDateBucket.Day)])),
            ReportQueryErrors.InvalidValueCode, "groupBy.0", "groupBy.1");
        AssertRejected(_policy.Check(Query(groupBy: [new ReportGrouping("name")])), ReportQueryErrors.OperatorNotAllowedCode, "groupBy.0");
    }

    [Fact]
    public void A_sort_must_be_a_grouped_dimension_or_a_requested_metric()
    {
        Assert.True(_policy.Check(Query(groupBy: [new ReportGrouping("status")], sort: [new ReportSort("count", Desc: true), new ReportSort("status")]))
            .IsSuccess);
        AssertRejected(_policy.Check(Query(sort: [new ReportSort("status")])), ReportQueryErrors.InvalidValueCode, "sort.0");
        AssertRejected(_policy.Check(Query(sort: [new ReportSort("name")])), ReportQueryErrors.OperatorNotAllowedCode, "sort.0");
    }

    [Fact]
    public void Summing_an_amount_without_one_currency_per_row_is_MixedCurrencies()
    {
        AssertRejected(_policy.Check(Query(metrics: [new ReportMetricSelection("total")])), ReportQueryErrors.MixedCurrenciesCode, "metrics.0");
        AssertRejected(_policy.Check(Query(metrics: [new ReportMetricSelection("total")],
                filters: [new ReportFilter("currency", ReportFilterOperator.In, Values: ["ARS", "USD"])])),
            ReportQueryErrors.MixedCurrenciesCode, "metrics.0");

        Assert.True(_policy.Check(Query(metrics: [new ReportMetricSelection("total")], groupBy: [new ReportGrouping("currency")])).IsSuccess);
        Assert.True(_policy.Check(Query(metrics: [new ReportMetricSelection("total")],
            filters: [new ReportFilter("currency", ReportFilterOperator.Eq, Value: "ARS")])).IsSuccess);
        Assert.True(_policy.Check(Query(metrics: [new ReportMetricSelection("total")],
            filters: [new ReportFilter("currency", ReportFilterOperator.In, Values: ["USD"])])).IsSuccess);
    }

    [Fact]
    public void A_resolved_schema_validates_canonical_decimals_and_civil_dates_without_changing_the_catalog()
    {
        const ReportDimensionType decimalType = ReportDimensionType.Number;
        const ReportDimensionType civilDate = ReportDimensionType.CivilDate;
        var definition = Sales with
        {
            Dimensions = [.. Sales.Dimensions,
                new ReportDimension("amount", decimalType, [ReportFilterOperator.Between], Groupable: false, Sortable: false),
                new ReportDimension("day", civilDate, [ReportFilterOperator.Between], Groupable: true, Sortable: true)],
        };
        var query = Query(filters:
            [new("amount", ReportFilterOperator.Between, From: "-7.50", To: "1000.05"),
                new("day", ReportFilterOperator.Between, From: "2026-11-02", To: "2026-11-03")],
            groupBy: [new("day", ReportDateBucket.Week)]);
        Assert.True(new ReportQueryPolicy([new Source(definition)]).Check(query).IsSuccess);
        AssertRejected(_policy.Check(query), ReportQueryErrors.UnknownDimensionCode, "filters.0", "filters.1", "groupBy.0");

        var reversed = query with { Filters = [query.Filters[0] with { From = "1000.06" }] };
        AssertRejected(new ReportQueryPolicy([new Source(definition)]).Check(reversed), ReportQueryErrors.InvalidValueCode, "filters.0");
        Assert.Null(ReportFilterValue.Read(decimalType, "1,500"));
        Assert.Null(ReportFilterValue.Read(decimalType, "1e10"));
    }

    [Fact]
    public void Json_can_preserve_the_decimal_text_without_changing_the_typed_excel_values()
    {
        var report = new ReportResult([new("total", ReportColumnType.Number, "total")],
            [[12_345_678_901_234_567.89m], [0.0000000000000000001234m]], 2, false, []);
        var exact = report.RowsForJson(Sales with { CanonicalNumericValues = true });

        Assert.Equal("12345678901234567.89", exact[0][0]);
        Assert.Equal("0.0000000000000000001234", exact[1][0]);
        Assert.Same(report.Rows, report.RowsForJson(Sales));
        Assert.IsType<decimal>(report.Rows[0][0]);
    }

    [Fact]
    public void More_than_the_limits_is_TooComplex()
    {
        var filters = Enumerable.Range(0, ReportQueryLimits.MaxFilters + 1)
            .Select(_ => new ReportFilter("status", ReportFilterOperator.Eq, Value: "Active")).ToArray();
        AssertRejected(_policy.Check(Query(filters: filters)), ReportQueryErrors.TooComplexCode, "query");
        AssertRejected(_policy.Check(Query(groupBy: [new("status"), new("company"), new("paid"), new("currency")])),
            ReportQueryErrors.TooComplexCode, "query");
        AssertRejected(_policy.Check(Query(sort: [new("count"), new("count"), new("count"), new("count")])),
            ReportQueryErrors.TooComplexCode, "query");
        AssertRejected(_policy.Check(Query(filters: [new ReportFilter("status", ReportFilterOperator.In,
                Values: [.. Enumerable.Repeat("Active", ReportQueryLimits.MaxFilterValues + 1)])])),
            ReportQueryErrors.TooComplexCode, "filters.0");
        AssertRejected(_policy.Check(Query(metrics: [])), ReportQueryErrors.TooComplexCode, "metrics");
    }

    [Fact]
    public void A_null_list_or_item_is_InvalidValue_and_not_a_crash()
    {
        AssertRejected(_policy.Check(Query() with { Filters = null! }), ReportQueryErrors.InvalidValueCode, "query");
        AssertRejected(_policy.Check(Query(sort: [null!])), ReportQueryErrors.InvalidValueCode, "query");
    }

    private static ReportQuery Query(IReadOnlyList<ReportFilter>? filters = null, IReadOnlyList<ReportGrouping>? groupBy = null,
        IReadOnlyList<ReportMetricSelection>? metrics = null, IReadOnlyList<ReportSort>? sort = null) =>
        new("sales", 1, filters ?? [], groupBy ?? [], metrics ?? [new ReportMetricSelection("count")], sort ?? []);

    private static void AssertRejected(Result<ReportDatasetDefinition> result, string code, params string[] paths)
    {
        Assert.True(result.IsFailure);
        var error = Assert.IsType<ValidationError>(result.Error);
        Assert.Equal(code, error.Code);
        Assert.Equal(paths.Order(StringComparer.Ordinal), error.Errors.Keys.Order(StringComparer.Ordinal));
    }

    private sealed class Source(ReportDatasetDefinition? definition = null) : IReportDatasetSource
    {
        public IReadOnlyList<ReportDatasetDefinition> Datasets { get; } = [definition ?? Sales];
    }
}
