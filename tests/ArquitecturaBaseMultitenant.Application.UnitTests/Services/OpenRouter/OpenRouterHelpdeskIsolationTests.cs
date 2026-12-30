using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Services.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter;

/// <summary>Ensayo B5 sin Asistente. Solo la política y la guarda son reales. Soporte, credenciales y uso son dobles.</summary>
public sealed class OpenRouterHelpdeskIsolationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly OpenRouterUsageRequest Classification =
        new("test.helpdesk.classification", "test-model", OpenRouterOwner.Organization);

    [Fact]
    public async Task Simulated_helpdesk_keeps_each_call_and_charge_with_its_original_organization_without_assistant()
    {
        var user = Guid.CreateVersion7();
        var a = new Balance(Guid.CreateVersion7(), 2);
        var b = new Balance(Guid.CreateVersion7(), 3);
        var platform = new Balance(null, 4);
        var provider = new Provider(a, b, platform);
        var first = new Helpdesk(user, a);
        var second = new Helpdesk(user, b);
        var other = await second.SelectAsync();

        await CheckAuthorityAndIdentityAsync(first, provider);
        await CheckRevocationAndRetryAsync(first, provider);
        Assert.Empty(provider.Sent);
        Assert.Equal((2, 3, 4), (a.Remaining, b.Remaining, platform.Remaining));

        Assert.Equal("classified", (await second.ClassifyAsync(other, provider)).Value);
        Assert.Equal(other, Assert.Single(provider.Sent));
        Assert.Equal((2, 2, 4), (a.Remaining, b.Remaining, platform.Remaining));

        var original = await first.SelectAsync();
        provider.AfterSend = () => first.UseAuthorized = false;
        var denied = await first.ClassifyAsync(original, provider);
        Assert.Equal(AccessErrors.Wrong, denied.Error);
        Assert.Throws<InvalidOperationException>(() => denied.Value);
        Assert.Equal((1, 2, 4), (a.Remaining, b.Remaining, platform.Remaining));

        provider.AfterSend = null;
        first.UseAuthorized = true;
        a.Remaining = 0;
        Assert.Equal(AccessErrors.Wrong, (await first.Guard.ResolveAsync(Classification, Ct)).Error);
        Assert.Equal("classified", (await second.ClassifyAsync(await second.SelectAsync(), provider)).Value);
        Assert.Equal([other, original, other], provider.Sent);
        Assert.Equal((0, 1, 4), (a.Remaining, b.Remaining, platform.Remaining));
    }

    private static async Task CheckAuthorityAndIdentityAsync(Helpdesk first, Provider provider)
    {
        first.UseAuthorized = false;
        Assert.Contains(Permissions.Helpdesk.Request, first.PermissionsGranted);
        Assert.Equal(AccessErrors.Wrong, (await first.Guard.ResolveAsync(Classification, Ct)).Error);
        first.UseAuthorized = true;
        var selected = await first.SelectAsync();
        first.PermissionsGranted.Clear();
        Assert.Equal(AccessErrors.Wrong, (await first.ClassifyAsync(selected, provider)).Error);
        first.PermissionsGranted.Add(Permissions.Helpdesk.Request);

        first.UserId = Guid.CreateVersion7();
        var replacement = await first.SelectAsync();
        Assert.NotEqual(selected.Actor.UserId, replacement.Actor.UserId);
        Assert.Equal(selected.Account, replacement.Account);
        Assert.Equal(AccessErrors.Wrong, (await first.ClassifyAsync(selected, provider)).Error);
        first.UserId = selected.Actor.UserId;
        Assert.Empty(provider.Attempts);
    }

    private static async Task CheckRevocationAndRetryAsync(Helpdesk first, Provider provider)
    {
        var selected = await first.SelectAsync();
        var key = first.Balance.Connection;
        first.Balance.Connection = key with { CanInfer = false };
        Assert.Equal(AccessErrors.Wrong, (await first.ClassifyAsync(selected, provider)).Error);
        Assert.Empty(provider.Attempts);

        first.Balance.Connection = key with { Version = key.Version + 1 };
        var next = await first.SelectAsync();
        Assert.Equal(selected.ConnectionId, next.ConnectionId);
        Assert.NotEqual(selected.ConnectionVersion, next.ConnectionVersion);
        Assert.Equal(AccessErrors.Wrong, (await first.ClassifyAsync(selected, provider)).Error);
        Assert.Empty(provider.Attempts);

        provider.ConfirmNonSend = true;
        Assert.Equal(RequestErrors.ConcurrencyConflict, (await first.ClassifyAsync(next, provider)).Error);
        Assert.Empty(provider.Sent);
        provider.ConfirmNonSend = false;
        first.Balance.Connection = first.Balance.Connection with { CanInfer = false };
        Assert.Equal(AccessErrors.Wrong, (await first.ClassifyAsync(next, provider)).Error);
        Assert.Equal(next, Assert.Single(provider.Attempts));
        first.Balance.Connection = key with { Id = Guid.CreateVersion7() };
        Assert.Equal(AccessErrors.Wrong, (await first.ClassifyAsync(selected, provider)).Error);
        Assert.Equal(next, Assert.Single(provider.Attempts));
    }

    private sealed class Helpdesk(Guid user, Balance balance) : IOpenRouterUsageSource
    {
        private readonly Guid _period = Guid.CreateVersion7();
        public Guid UserId { get; set; } = user;
        public Balance Balance { get; } = balance;
        public HashSet<string> PermissionsGranted { get; } = [Permissions.Helpdesk.Request];
        public bool UseAuthorized { get; set; } = true;
        public OpenRouterUsageGuard Guard => new(this);

        public async Task<OpenRouterUsageBinding> SelectAsync() =>
            (await Guard.ResolveAsync(Classification, Ct)).Value;

        public Task<Result<string>> ClassifyAsync(OpenRouterUsageBinding selected, Provider provider) =>
            Guard.ExecuteAsync(selected, provider.AttemptAsync, Ct);

        public Task<OpenRouterUsageScope?> ReadAsync(OpenRouterUsageRequest request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var canAsk = PermissionsGranted.Contains(Permissions.Helpdesk.Request);
            return Task.FromResult<OpenRouterUsageScope?>(new(
                new(UserId, Access.Business, Balance.Account.OrganizationId, _period, "web"),
                Classification, canAsk && UseAuthorized, true, true, Balance.Connection,
                new(Balance.Account, UserId, Balance.LimitsVersion, true, Balance.Remaining > 0)));
        }
    }

    private sealed class Balance(Guid? organization, int units)
    {
        public OpenRouterUsageAccount Account { get; } =
            new(organization, organization.HasValue ? OpenRouterOwner.Organization : OpenRouterOwner.Platform);
        public OpenRouterUsageConnection Connection { get; set; } = new(Guid.CreateVersion7(), organization, 1, true);
        public uint LimitsVersion { get; } = 1;
        public int Remaining { get; set; } = units;
    }

    private sealed class Provider(params Balance[] accounts)
    {
        public List<OpenRouterUsageBinding> Attempts { get; } = [];
        public List<OpenRouterUsageBinding> Sent { get; } = [];
        public bool ConfirmNonSend { get; set; }
        public Action? AfterSend { get; set; }

        public Task<Result<string>> AttemptAsync(OpenRouterUsageBinding binding, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Attempts.Add(binding);
            var original = accounts.Single(x => x.Connection.Id == binding.ConnectionId);
            Assert.Equal(original.Account, binding.Account);
            Assert.Equal(original.Connection.Version, binding.ConnectionVersion);
            Assert.Equal(original.LimitsVersion, binding.LimitsVersion);
            Assert.True(original.Connection.CanInfer && original.Remaining > 0);
            if (ConfirmNonSend) return Task.FromResult<Result<string>>(RequestErrors.ConcurrencyConflict);

            Sent.Add(binding);
            AfterSend?.Invoke();
            original.Remaining--;
            return Task.FromResult<Result<string>>("classified");
        }
    }
}
