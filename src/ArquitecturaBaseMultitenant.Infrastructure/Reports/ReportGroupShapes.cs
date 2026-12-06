namespace ArquitecturaBaseMultitenant.Infrastructure.Reports;

// Las formas que arma SemanticReportExecutor para que EF agrupe y proyecte en SQL: una clave de una a tres dimensiones y una
// fila con tres claves y cinco métricas. EF las trata como un tipo anónimo porque se construyen con NewExpression y sus
// miembros; las métricas que no se piden van en null.

/// <summary>Una fila agrupada leída: sus valores en el orden de las columnas.</summary>
internal interface IReportGroupRow
{
    object?[] Values(int keys, int metrics);
}

internal sealed class ReportKey<T1>(T1 k1)
{
    public T1 K1 { get; } = k1;
}

internal sealed class ReportKey<T1, T2>(T1 k1, T2 k2)
{
    public T1 K1 { get; } = k1;
    public T2 K2 { get; } = k2;
}

internal sealed class ReportKey<T1, T2, T3>(T1 k1, T2 k2, T3 k3)
{
    public T1 K1 { get; } = k1;
    public T2 K2 { get; } = k2;
    public T3 K3 { get; } = k3;
}

/// <summary>
/// Una fila agrupada: hasta tres claves (las que no se agrupan van en null, como <see cref="object"/>) y cinco métricas (las que
/// no se piden, en null). EF solo agrupa por la clave; la fila es la proyección.
/// </summary>
internal sealed class ReportRow<T1, T2, T3>(T1 k1, T2 k2, T3 k3, decimal? m1, decimal? m2, decimal? m3, decimal? m4, decimal? m5)
    : IReportGroupRow
{
    public T1 K1 { get; } = k1;
    public T2 K2 { get; } = k2;
    public T3 K3 { get; } = k3;
    public decimal? M1 { get; } = m1;
    public decimal? M2 { get; } = m2;
    public decimal? M3 { get; } = m3;
    public decimal? M4 { get; } = m4;
    public decimal? M5 { get; } = m5;

    public object?[] Values(int keys, int metrics) =>
        [.. new object?[] { K1, K2, K3 }.Take(keys), .. new object?[] { M1, M2, M3, M4, M5 }.Take(metrics)];
}
