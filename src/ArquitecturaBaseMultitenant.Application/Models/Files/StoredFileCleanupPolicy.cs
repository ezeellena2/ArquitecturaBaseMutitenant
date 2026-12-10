namespace ArquitecturaBaseMultitenant.Application.Models.Files;

public static class StoredFileCleanupPolicy
{
    public const int BatchSize = 100;

    public static readonly TimeSpan JournalGrace = TimeSpan.FromHours(24);
    public static readonly TimeSpan ReleasedGrace = TimeSpan.FromHours(1);
}
