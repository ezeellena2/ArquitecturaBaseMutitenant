using ArquitecturaBaseMultitenant.Application.Models.Files;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Conserva la versión ensamblada para compararla bajo el bloqueo antes de confirmar el archivo y su vínculo.</summary>
internal sealed record HelpdeskPreparedVideo(VideoUploadParts Source, HelpdeskVideoLimits Limits, VerifiedFile File)
{
    internal bool Matches(FileUploadGrant current, HelpdeskVideoLimits limits, IReadOnlyList<FileUploadBlock> blocks, DateTime nowUtc) =>
        current == Source.Grant && !current.CompletedFileId.HasValue && current.ExpiresAtUtc > nowUtc
        && limits == Limits && Source.Blocks.SequenceEqual(blocks);

    public override string ToString() => nameof(HelpdeskPreparedVideo);
}
