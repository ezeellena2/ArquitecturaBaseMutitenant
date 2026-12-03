using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>
/// Los datos persistidos de un formulario para armar <see cref="FormDetailResponse"/> sin exponer entidades de EF en Application.
/// </summary>
public sealed record FormStoredDetailRow(Guid Id, string Name, string Prefix, bool PrefixLocked, FormAudience Audience,
    string DraftJson, FormStoredActiveVersionRow? ActiveVersion, FormStoredPublicationRow? Publication, DateTime ModifiedAtUtc,
    Guid? ModifiedBy, uint Version)
{
    public override string ToString() => nameof(FormStoredDetailRow);
}

/// <summary>La versión activa persistida de un formulario.</summary>
public sealed record FormStoredActiveVersionRow(Guid Id, int Number, DateTime PublishedAtUtc);

/// <summary>La última publicación persistida de un formulario.</summary>
public sealed record FormStoredPublicationRow(Guid Id, FormPublicationState State, int VersionNumber, string? FlowName,
    string? ErrorCode, string? IssuesJson, Guid RequestedByUserId)
{
    public override string ToString() => nameof(FormStoredPublicationRow);
}
