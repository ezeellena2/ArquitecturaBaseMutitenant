using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Services.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter;

/// <summary>Los cambios entre selección, intentos y entrega deben verse aunque la consulta siga en curso.</summary>
public sealed class OpenRouterUsageGuardTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly OpenRouterUsageRequest Request = new("helpdesk.summary", "model-a", OpenRouterOwner.Organization);

    [Fact]
    public async Task Revoking_one_connection_before_use_leaves_the_other_organization_and_platform_independent()
    {
        var user = Guid.CreateVersion7();
        var a = new Source(Organization(user));
        var b = new Source(Organization(user));
        var platform = new Source(Platform());
        var provider = new Provider();
        var first = (await a.Guard.ResolveAsync(Request, Ct)).Value;
        var second = (await b.Guard.ResolveAsync(Request, Ct)).Value;
        var own = (await platform.Guard.ResolveAsync(platform.Current!.Allowed, Ct)).Value;
        Assert.NotEqual(first.Account, second.Account);
        a.Current = a.Current! with { Connection = null };

        Assert.Equal(AccessErrors.Wrong, (await a.Guard.ExecuteAsync(first, provider.RunAsync, Ct)).Error);
        Assert.Equal(AccessErrors.Wrong, (await a.Guard.ResolveAsync(Request, Ct)).Error);
        Assert.Empty(provider.Calls);
        Assert.True((await b.Guard.ExecuteAsync(second, provider.RunAsync, Ct)).IsSuccess);
        Assert.True((await platform.Guard.ExecuteAsync(own, provider.RunAsync, Ct)).IsSuccess);
        Assert.Equal([second, own], provider.Calls);
        Assert.Equal([Request, Request, Request], a.Reads);
        Assert.Equal(3, b.Reads.Count);
        Assert.Equal(3, platform.Reads.Count);
    }

    [Fact]
    public async Task Each_explicit_attempt_rechecks_the_original_binding_and_never_falls_back()
    {
        var current = Organization(Guid.CreateVersion7());
        var source = new Source(current);
        var provider = new Provider { Outcome = RequestErrors.InProgress };
        var guard = source.Guard;
        var binding = (await guard.ResolveAsync(Request, Ct)).Value;
        var result = await guard.ExecuteAsync(binding, provider.RunAsync, Ct);
        Assert.Equal(RequestErrors.InProgress, result.Error);
        Assert.Equal(binding, Assert.Single(provider.Calls));

        var platform = Platform();
        var shared = current with
        {
            Allowed = platform.Allowed,
            Connection = platform.Connection,
            Limits = current.Limits! with { Account = new(current.Actor.OrganizationId, OpenRouterOwner.Platform) },
        };
        Assert.True(OpenRouterUsagePolicy.Resolve(shared.Allowed, shared).IsSuccess);
        foreach (var changed in new OpenRouterUsageScope?[]
        {
            null, shared, platform, Organization(current.Actor.UserId),
            current with { OperationAllowed = false },
            current with { OwnerAllowed = false },
            current with { ChannelAllowed = false },
            current with { Actor = current.Actor with { PeriodId = Guid.CreateVersion7() } },
            current with { Connection = current.Connection! with { Version = 2 } },
            current with { Limits = current.Limits! with { DailyQuotaAvailable = false } },
            current with { Limits = current.Limits! with { BudgetAvailable = false } },
        })
        {
            source.Current = changed;
            var before = source.Reads.Count;
            Assert.Equal(AccessErrors.Wrong, (await guard.ExecuteAsync(binding, provider.RunAsync, Ct)).Error);
            Assert.Equal(before + 1, source.Reads.Count);
            Assert.Equal(Request, source.Reads[^1]);
            Assert.Single(provider.Calls);
        }
    }

    [Fact]
    public async Task A_new_attempt_after_a_confirmed_non_send_checks_again_and_keeps_the_same_connection()
    {
        var source = new Source(Organization(Guid.CreateVersion7()));
        var guard = source.Guard;
        var binding = (await guard.ResolveAsync(Request, Ct)).Value;
        var provider = new Provider();
        var notSent = await guard.ExecuteAsync<string>(binding, (_, _) =>
            Task.FromResult<Result<string>>(RequestErrors.ConcurrencyConflict), Ct);
        Assert.Equal(RequestErrors.ConcurrencyConflict, notSent.Error);
        Assert.Empty(provider.Calls);
        var reads = source.Reads.Count;
        Assert.True((await guard.ExecuteAsync(binding, provider.RunAsync, Ct)).IsSuccess);
        Assert.Equal(reads + 2, source.Reads.Count);
        Assert.Equal(binding, Assert.Single(provider.Calls));
    }

    [Theory]
    [InlineData("account")]
    [InlineData("permission")]
    [InlineData("rotation")]
    [InlineData("limits")]
    [InlineData("organization")]
    public async Task A_change_while_waiting_for_the_answer_blocks_delivery_without_moving_usage(string change)
    {
        var current = Organization(Guid.CreateVersion7());
        var source = new Source(current);
        var guard = source.Guard;
        var binding = (await guard.ResolveAsync(Request, Ct)).Value;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var usage = new List<OpenRouterUsageAccount>();
        var pending = guard.ExecuteAsync<string>(binding, async (original, ct) =>
        {
            usage.Add(original.Account);
            started.SetResult();
            await resume.Task.WaitAsync(ct);
            return "Contenido privado";
        }, Ct);
        Assert.Same(started.Task, await Task.WhenAny(started.Task, pending).WaitAsync(Ct));
        source.Current = change switch
        {
            "account" => null,
            "permission" => current with { OperationAllowed = false },
            "rotation" => current with { Connection = current.Connection! with { Id = Guid.CreateVersion7() } },
            "limits" => current with { Limits = current.Limits! with { Version = 2 } },
            "organization" => Organization(current.Actor.UserId),
            _ => throw new ArgumentOutOfRangeException(nameof(change)),
        };
        resume.SetResult();
        var result = await pending;
        Assert.Equal(AccessErrors.Wrong, result.Error);
        Assert.Throws<InvalidOperationException>(() => result.Value);
        Assert.Equal(binding.Account, Assert.Single(usage));
        Assert.Equal([Request, Request, Request], source.Reads);
    }

    [Fact]
    public async Task A_later_delivery_requires_fresh_access_and_missing_context_denies_discovery()
    {
        var source = new Source(Organization(Guid.CreateVersion7()));
        var guard = source.Guard;
        var provider = new Provider();
        var binding = (await guard.ResolveAsync(Request, Ct)).Value;
        Assert.True((await guard.ExecuteAsync(binding, provider.RunAsync, Ct)).IsSuccess);
        source.Current = null;
        Assert.Equal(AccessErrors.Wrong, (await guard.RevalidateAsync(binding, Ct)).Error);
        Assert.Equal(AccessErrors.Wrong, (await guard.ResolveAsync(Request, Ct)).Error);
        Assert.Single(provider.Calls);
    }

    [Fact]
    public async Task Cancellation_during_a_read_prevents_the_attempt_even_if_the_source_returns_an_authorization()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var source = new Source(Organization(Guid.CreateVersion7()));
        var guard = source.Guard;
        var provider = new Provider();
        var binding = (await guard.ResolveAsync(Request, Ct)).Value;
        source.OnRead = token =>
        {
            Assert.Equal(cancellation.Token, token);
            cancellation.Cancel();
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            guard.ExecuteAsync(binding, provider.RunAsync, cancellation.Token));
        Assert.Empty(provider.Calls);
    }

    private static OpenRouterUsageScope Organization(Guid user)
    {
        var tenant = Guid.CreateVersion7();
        return new(new(user, Access.Business, tenant, Guid.CreateVersion7(), "web"), Request, true, true, true,
            new(Guid.CreateVersion7(), tenant, 1, true), new(new(tenant, Request.Owner), user, 1, true, true));
    }

    private static OpenRouterUsageScope Platform()
    {
        var user = Guid.CreateVersion7();
        return new(new(user, Access.Platform, null, null, "web"), Request with { Owner = OpenRouterOwner.Platform },
            true, true, true, new(Guid.CreateVersion7(), null, 1, true),
            new(new(null, OpenRouterOwner.Platform), user, 1, true, true));
    }

    private sealed class Source(OpenRouterUsageScope initial) : IOpenRouterUsageSource
    {
        public OpenRouterUsageGuard Guard => new(this);
        public OpenRouterUsageScope? Current { get; set; } = initial;
        public Action<CancellationToken>? OnRead { get; set; }
        public List<OpenRouterUsageRequest> Reads { get; } = [];

        public Task<OpenRouterUsageScope?> ReadAsync(OpenRouterUsageRequest request, CancellationToken ct)
        {
            Reads.Add(request);
            OnRead?.Invoke(ct);
            return Task.FromResult(Current);
        }
    }

    private sealed class Provider
    {
        public Result<string> Outcome { get; init; } = "Respuesta";
        public List<OpenRouterUsageBinding> Calls { get; } = [];

        public Task<Result<string>> RunAsync(OpenRouterUsageBinding binding, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Calls.Add(binding);
            return Task.FromResult(Outcome);
        }
    }
}
