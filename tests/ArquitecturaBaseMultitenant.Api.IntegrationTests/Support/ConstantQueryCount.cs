using System.Text.Json;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// Cantidad constante de consultas SQL por pedido (<c>docs/rules/rendimiento.md</c>, punto 2): una ruta que lista hace
/// las mismas consultas con N filas que con 10·N. Primero calienta (permisos, módulos y caché), después mide las dos
/// páginas con <see cref="RequestSqlRecorder"/>. El test que lo usa declara su ruta con
/// <see cref="ConstantQueryRouteAttribute"/>, y <c>ConstantQueryRouteInventoryTests</c> exige que toda ruta paginada lo tenga.
/// Sobre las mismas consultas, <see cref="GrowingTablePaging"/> frena el conteo total o el salto de filas en una tabla que crece
/// sin fin (KAN-726), y <see cref="GrowingTableIndexPlan"/>, que esas tablas se lean por un índice (KAN-724).
/// </summary>
internal static class ConstantQueryCount
{
    /// <summary>Las filas de la página chica; la grande pide diez veces más, el máximo de <c>PagedRequest</c>.</summary>
    internal const int Rows = 10;

    /// <summary>Pide <paramref name="page"/> con <see cref="Rows"/> y con 10·<see cref="Rows"/> filas.</summary>
    internal static Task<(RequestSqlRecorder.Command[] Small, RequestSqlRecorder.Command[] Large)> AssertAsync(
        RequestSqlRecorder recorder, string route, Func<int, Task> page) =>
        AssertAsync(recorder, route, () => page(Rows), () => page(Rows * 10));

    /// <summary>Lo mismo con dos pedidos armados a mano, por ejemplo un formulario con una pregunta y otro con doce.</summary>
    internal static async Task<(RequestSqlRecorder.Command[] Small, RequestSqlRecorder.Command[] Large)> AssertAsync(
        RequestSqlRecorder recorder, string route, Func<Task> small, Func<Task> large)
    {
        await small();
        recorder.Take();

        await small();
        var smallCommands = recorder.Take();
        recorder.ExplainPlans = true;
        try
        {
            await large();
        }
        finally
        {
            recorder.ExplainPlans = false;
        }
        var largeCommands = recorder.Take();

        Assert.True(smallCommands.Length > 0 && smallCommands.Length == largeCommands.Length,
            $"{route}: la página chica hizo {smallCommands.Length} consultas y la grande {largeCommands.Length}.{Repeated(smallCommands, largeCommands)}");
        GrowingTablePaging.Assert(route, largeCommands.Select(command => command.Sql), recorder.GrowingTables);
        GrowingTableIndexPlan.Assert(route, largeCommands, recorder.GrowingTables, recorder.IndexedColumns);
        return (smallCommands, largeCommands);
    }

    /// <summary>
    /// Una ruta instalada cuyo origen es un módulo que se quitó: con 10 y con 100 responde la página vacía, sin consultas de
    /// más. Lo piden las guías para quitar módulos, así la línea base del inventario no crece.
    /// </summary>
    internal static Task<(RequestSqlRecorder.Command[] Small, RequestSqlRecorder.Command[] Large)> AssertEmptyAsync(
        RequestSqlRecorder recorder, string route, HttpClient client, string path, CancellationToken ct) =>
        AssertAsync(recorder, route, size => GetPageAsync(client, path, size, ct, rows: 0));

    /// <summary>
    /// Pide una página por GET con <c>pageSize</c> (o <c>limit</c>, si es un cursor) y exige que vuelvan justo esas filas,
    /// o <paramref name="rows"/> cuando no son las pedidas.
    /// </summary>
    internal static async Task GetPageAsync(HttpClient client, string path, int size, CancellationToken ct,
        string sizeParameter = "pageSize", int? rows = null)
    {
        var separator = path.Contains('?', StringComparison.Ordinal) ? '&' : '?';
        using var response = await client.GetAsync($"{path}{separator}{sizeParameter}={size}", ct);
        Assert.True(response.IsSuccessStatusCode, $"{path}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(ct)}");
        using var result = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
        var returned = result.RootElement.GetProperty("items").GetArrayLength();
        Assert.True(returned == (rows ?? size),
            $"{path}: pidió {size} filas, esperaba {rows ?? size} y volvieron {returned}; revisá los datos sembrados.");
    }

    // La consulta que más creció de una página a la otra: casi siempre, la del N+1.
    private static string Repeated(RequestSqlRecorder.Command[] small, RequestSqlRecorder.Command[] large)
    {
        var before = small.GroupBy(command => command.Sql).ToDictionary(group => group.Key, group => group.Count());
        var grown = large.GroupBy(command => command.Sql)
            .Select(group => (Sql: group.Key, Extra: group.Count() - before.GetValueOrDefault(group.Key)))
            .Where(item => item.Extra > 0).OrderByDescending(item => item.Extra).FirstOrDefault();
        return grown.Sql is null ? string.Empty
            : $" Se repite {grown.Extra} veces más: {grown.Sql[..Math.Min(grown.Sql.Length, 600)]}";
    }
}

/// <summary>
/// La ruta paginada (<c>MÉTODO /camino</c>, como en <c>docs/contracts/openapi.json</c>) cuyo número de consultas mide este
/// test con <see cref="ConstantQueryCount"/>. La lee <c>ConstantQueryRouteInventoryTests</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
internal sealed class ConstantQueryRouteAttribute(string route) : Attribute
{
    public string Route { get; } = route;
}
