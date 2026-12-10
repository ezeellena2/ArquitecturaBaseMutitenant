using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

public static class FormFileLimits
{
    public const int MaxFilesPerResponse = StructuredRecordFileLimits.Count;
    public const int MinFileMiB = 1;
    public const int MaxFileMiB = 25;
    public const int DefaultFileMiB = 25;
    public const int BytesPerMiB = 1024 * 1024;
}
