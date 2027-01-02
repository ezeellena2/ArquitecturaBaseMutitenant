using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;

internal sealed class AssistantOptionsValidator(IHostEnvironment environment) : IValidateOptions<AssistantOptions>
{
    public ValidateOptionsResult Validate(string? name, AssistantOptions options) =>
        options.UseFakeChatClient && !(environment.IsEnvironment("Testing") || environment.IsEnvironment("E2E") && options.IsolatedE2E)
            ? ValidateOptionsResult.Fail("Assistant:UseFakeChatClient requires Testing or an explicitly isolated E2E environment.")
            : Durations(options).Any(value => value <= TimeSpan.Zero || value.TotalMilliseconds > uint.MaxValue - 1)
                ? ValidateOptionsResult.Fail("Assistant durations must be positive and supported by timers.")
                : options.LeaseHeartbeatInterval >= options.LeaseDuration || options.ReservationLeaseDuration > options.LeaseDuration
                    ? ValidateOptionsResult.Fail("Assistant lease heartbeat must precede lease expiration, and a reservation cannot outlast the lease.")
                    : !ValidUploads(options.Uploads)
                        ? ValidateOptionsResult.Fail("Assistant:Uploads needs at least one upload at once, no negative queue and one queued place per organization.")
                        : options.Channel is { PersonActionsEnabled: true, PersonActionsAllowedSinceUtc: null }
                            ? ValidateOptionsResult.Fail("Assistant:Channel:PersonActionsEnabled needs PersonActionsAllowedSinceUtc, the time since which the permission screen announces changes.")
                            : ValidateOptionsResult.Success;

    private static bool ValidUploads(AssistantUploadOptions uploads) =>
        uploads is { ConcurrencyLimit: >= 1 and <= 1000, QueueLimit: >= 0 and <= 10_000, QueuePerOrganization: >= 1 and <= 10_000 };

    private static IEnumerable<TimeSpan> Durations(AssistantOptions options) =>
        [options.TurnTimeout, options.LeaseDuration, options.ReservationLeaseDuration,
            options.LeaseHeartbeatInterval, options.FinalizationTimeout, options.ProviderTimeout,
            options.StreamHeartbeatInterval, options.UnconfirmedFileGrace,
            options.Uploads.BodyTimeout];
}
