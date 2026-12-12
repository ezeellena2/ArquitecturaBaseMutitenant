namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

/// <summary>La página y la búsqueda por nombre entre quienes mandaron documentos visibles.</summary>
public sealed record FormDocumentSenderOptionsHttpRequest(int? Page, int? PageSize, string? Search)
{
    public override string ToString() => nameof(FormDocumentSenderOptionsHttpRequest);
}
