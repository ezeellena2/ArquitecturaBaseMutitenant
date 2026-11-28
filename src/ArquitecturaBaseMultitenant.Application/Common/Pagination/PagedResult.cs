namespace ArquitecturaBaseMultitenant.Application.Common.Pagination;

/// <summary>Representa una página y el total de resultados para que el consumidor pueda mostrar navegación anterior y siguiente.</summary>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);

    public bool HasPrevious => Page > 1;

    public bool HasNext => Page < TotalPages;

    /// <summary>Transforma los elementos conservando <see cref="Page"/>, <see cref="PageSize"/> y <see cref="TotalCount"/>.</summary>
    public PagedResult<TOut> Map<TOut>(Func<T, TOut> map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return new([.. Items.Select(map)], Page, PageSize, TotalCount);
    }

    /// <summary>Reemplaza los elementos conservando <see cref="Page"/>, <see cref="PageSize"/> y <see cref="TotalCount"/>.</summary>
    public PagedResult<TOut> WithItems<TOut>(IReadOnlyList<TOut> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        return new(items, Page, PageSize, TotalCount);
    }
}

/// <summary>Fábricas estáticas para construir páginas vacías o paginar colecciones en memoria sin repetir el cálculo de <c>Skip/Take</c>.</summary>
public static class PagedResult
{
    /// <summary>Una página vacía con total cero para los parámetros de <paramref name="request"/>.</summary>
    public static PagedResult<T> Empty<T>(PagedRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new([], request.Page, request.PageSize, 0);
    }

    /// <summary>Pagina una colección en memoria con las mismas guardas de rango y overflow que <c>ToPagedResultAsync</c>.</summary>
    public static PagedResult<T> Slice<T>(IReadOnlyCollection<T> source, int page, int pageSize)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(page, int.MaxValue / pageSize);
        return new([.. source.Skip((page - 1) * pageSize).Take(pageSize)], page, pageSize, source.Count);
    }

    /// <summary>Pagina una colección en memoria usando la página y el tamaño de <paramref name="request"/>.</summary>
    public static PagedResult<T> Slice<T>(IReadOnlyCollection<T> source, PagedRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Slice(source, request.Page, request.PageSize);
    }
}
