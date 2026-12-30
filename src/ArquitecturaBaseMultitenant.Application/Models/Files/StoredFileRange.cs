using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Models.Files;

/// <summary>Una lectura del original. El permiso temporal del llamador se suma a la política vigente del uso.</summary>
public sealed record StoredFileRange(string Use, StoredFileReadTarget Target,
    Func<CancellationToken, Task<bool>> HasGrantAsync, Error NotFound)
{
    public override string ToString() => nameof(StoredFileRange);
}
