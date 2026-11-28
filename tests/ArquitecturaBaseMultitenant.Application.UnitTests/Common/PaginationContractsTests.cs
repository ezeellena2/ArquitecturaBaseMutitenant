using ArquitecturaBaseMultitenant.Application.Common.Pagination;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Common;

/// <summary>
/// Comprueba el cálculo de navegación, totales y páginas del contrato paginado. Conserva la página
/// solicitada aunque quede fuera del rango.
/// </summary>
public sealed class PaginationContractsTests
{
    private sealed record SamplePagedRequest : PagedRequest;

    private sealed record SampleCursorRequest : CursorRequest;

    [Fact]
    public void Page_request_starts_on_page_one_with_ten_rows()
    {
        var request = new SamplePagedRequest();

        Assert.Equal(1, request.Page);
        Assert.Equal(10, request.PageSize);
        Assert.Null(request.Sort);
        Assert.Null(request.Search);
        Assert.Equal(100, PagedRequest.MaxPageSize);
        Assert.Equal(100, PagedRequest.MaxSearchLength);
    }

    [Theory]
    [InlineData(1, 10, 0, 0, false, false)]
    [InlineData(1, 10, 10, 1, false, false)]
    [InlineData(1, 10, 11, 2, false, true)]
    [InlineData(2, 10, 25, 3, true, true)]
    [InlineData(3, 10, 25, 3, true, false)]
    [InlineData(8, 10, 25, 3, true, false)]
    public void Paged_result_calculates_navigation_without_rewriting_an_out_of_range_page(
        int page, int pageSize, int totalCount, int totalPages, bool hasPrevious, bool hasNext)
    {
        var result = new PagedResult<string>([], page, pageSize, totalCount);

        Assert.Equal(page, result.Page);
        Assert.Equal(totalCount, result.TotalCount);
        Assert.Equal(totalPages, result.TotalPages);
        Assert.Equal(hasPrevious, result.HasPrevious);
        Assert.Equal(hasNext, result.HasNext);
    }

    [Theory]
    [InlineData("name", "name", false)]
    [InlineData("-createdAtUtc", "createdAtUtc", true)]
    [InlineData("  -name  ", "name", true)]
    public void Sort_descriptor_parses_field_and_direction(string sort, string field, bool descending)
    {
        Assert.Equal(new SortDescriptor(field, descending), SortDescriptor.Parse(sort));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("-")]
    public void Sort_descriptor_treats_missing_fields_as_no_sort(string? sort)
    {
        Assert.Null(SortDescriptor.Parse(sort));
    }

    [Fact]
    public void Cursor_contract_has_no_total_count()
    {
        var request = new SampleCursorRequest { After = "opaque", Limit = 20 };
        var result = new CursorResult<string>(["item"], "next", true);

        Assert.Equal("opaque", request.After);
        Assert.Equal(20, request.Limit);
        Assert.Equal(100, CursorRequest.MaxLimit);
        Assert.Equal(["item"], result.Items);
        Assert.Equal("next", result.NextCursor);
        Assert.True(result.HasMore);
        Assert.Null(typeof(CursorResult<string>).GetProperty("TotalCount"));
    }

    [Fact]
    public void Map_and_WithItems_preserve_pagination_metadata()
    {
        var page = new PagedResult<int>([1, 2, 3], Page: 2, PageSize: 3, TotalCount: 10);

        var mapped = page.Map(number => number * 10);
        Assert.Equal([10, 20, 30], mapped.Items);
        Assert.Equal((2, 3, 10, 4, true, true), (mapped.Page, mapped.PageSize, mapped.TotalCount, mapped.TotalPages, mapped.HasPrevious, mapped.HasNext));

        var replaced = page.WithItems<string>(["a"]);
        Assert.Equal(["a"], replaced.Items);
        Assert.Equal((2, 3, 10), (replaced.Page, replaced.PageSize, replaced.TotalCount));
    }

    [Fact]
    public void Empty_uses_request_page_and_size_with_zero_total()
    {
        var request = new SamplePagedRequest { Page = 3, PageSize = 25 };

        var empty = PagedResult.Empty<string>(request);

        Assert.Empty(empty.Items);
        Assert.Equal((3, 25, 0, 0, true, false), (empty.Page, empty.PageSize, empty.TotalCount, empty.TotalPages, empty.HasPrevious, empty.HasNext));
    }

    [Fact]
    public void Slice_paginates_in_memory_and_enforces_range_and_overflow_guards()
    {
        string[] source = ["a", "b", "c", "d", "e"];

        var page1 = PagedResult.Slice(source, 1, 2);
        Assert.Equal(["a", "b"], page1.Items);
        Assert.Equal((1, 2, 5, true), (page1.Page, page1.PageSize, page1.TotalCount, page1.HasNext));

        var page3 = PagedResult.Slice(source, new SamplePagedRequest { Page = 3, PageSize = 2 });
        Assert.Equal(["e"], page3.Items);
        Assert.Equal((3, 2, 5, false), (page3.Page, page3.PageSize, page3.TotalCount, page3.HasNext));

        var outOfRange = PagedResult.Slice(source, 4, 2);
        Assert.Empty(outOfRange.Items);
        Assert.Equal((4, 2, 5), (outOfRange.Page, outOfRange.PageSize, outOfRange.TotalCount));

        Assert.Throws<ArgumentOutOfRangeException>(() => PagedResult.Slice(source, 0, 10));
        Assert.Throws<ArgumentOutOfRangeException>(() => PagedResult.Slice(source, 1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => PagedResult.Slice(source, int.MaxValue, 2));
    }
}
