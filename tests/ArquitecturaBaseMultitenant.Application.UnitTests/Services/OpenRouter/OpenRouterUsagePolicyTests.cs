using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Services.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter;

/// <summary>La autorización del módulo y los límites se vuelven a leer sin sustituir la cuenta que originó el consumo.</summary>
public sealed class OpenRouterUsagePolicyTests
{
    private readonly Guid user = Guid.CreateVersion7();
    private readonly Guid platformOperator = Guid.CreateVersion7();
    private readonly Guid first = Guid.CreateVersion7();
    private readonly Guid second = Guid.CreateVersion7();

    [Fact]
    public void Two_organizations_and_the_operator_keep_separate_limits_even_with_the_same_platform_connection()
    {
        var a = Scope(first, OpenRouterOwner.Platform);
        var b = Scope(second, OpenRouterOwner.Platform) with { Connection = a.Connection };
        var platform = Scope(null, OpenRouterOwner.Platform) with { Connection = a.Connection };
        var own = Scope(first, OpenRouterOwner.Organization);
        var bindings = new[] { Bind(a), Bind(b), Bind(platform), Bind(own) };
        Assert.Equal(4, bindings.Select(item => item.Account).Distinct().Count());
        Assert.Equal(new OpenRouterUsageAccount(first, OpenRouterOwner.Platform), bindings[0].Account);
        Assert.Equal(new OpenRouterUsageAccount(null, OpenRouterOwner.Platform), bindings[2].Account);
        Denied(a with { Limits = b.Limits });
        Denied(a with { Limits = platform.Limits });
        Denied(a with { Limits = own.Limits });
        Denied(a with { Limits = a.Limits! with { BudgetAvailable = false } });
        Assert.True(OpenRouterUsagePolicy.Revalidate(bindings[1], b).IsSuccess);
        Assert.True(OpenRouterUsagePolicy.Revalidate(bindings[2], platform).IsSuccess);
        Assert.True(OpenRouterUsagePolicy.Revalidate(bindings[3], own).IsSuccess);
    }

    [Fact]
    public void Only_the_explicit_server_authorized_option_is_available()
    {
        var a = Scope(first, OpenRouterOwner.Organization);
        var b = Scope(second, OpenRouterOwner.Organization);
        var platform = Scope(null, OpenRouterOwner.Platform);
        Denied(a with { Connection = b.Connection });
        Denied(a with { Connection = platform.Connection });
        Denied(platform with { Connection = a.Connection });
        Denied(Scope(null, OpenRouterOwner.Organization));
        Denied(a with { Connection = null });
        Denied(a with { Connection = a.Connection! with { CanInfer = false } });
        Denied(a with { OwnerAllowed = false });
        Denied(a with { Limits = null });
        Denied(a with { Limits = a.Limits! with { DailyQuotaAvailable = false } });
        Denied(a with { Limits = a.Limits! with { BudgetAvailable = false } });
        foreach (var request in new[]
        {
            a.Allowed with { Owner = OpenRouterOwner.Platform },
            a.Allowed with { Purpose = "assistant.title" },
            a.Allowed with { Model = "other" },
        })
            Assert.Equal(AccessErrors.Wrong, OpenRouterUsagePolicy.Resolve(request, a).Error);
        Assert.Equal(first, Bind(a).Account.OrganizationId);
    }

    [Fact]
    public void Missing_or_mixed_identity_and_undefined_options_never_select_a_connection()
    {
        var a = Scope(first, OpenRouterOwner.Organization);
        var platform = Scope(null, OpenRouterOwner.Platform);
        Denied(a with { Actor = a.Actor with { UserId = Guid.Empty } });
        Denied(a with { Actor = a.Actor with { Channel = " " } });
        Denied(a with { Actor = a.Actor with { Access = Access.Consumer } });
        Denied(a with { Actor = a.Actor with { PeriodId = null } });
        Denied(a with { Actor = a.Actor with { OrganizationId = null } });
        Denied(a with { Actor = a.Actor with { Access = Access.Platform } });
        Denied(platform with { Actor = platform.Actor with { PeriodId = Guid.CreateVersion7() } });
        Denied(platform with { Actor = platform.Actor with { Access = Access.Business } });
        Denied(a with { Allowed = a.Allowed with { Model = "" } });
        Denied(a with { Allowed = a.Allowed with { Purpose = "" } });
        Denied(a with { Allowed = a.Allowed with { Owner = default } });
        Denied(a with { Connection = a.Connection! with { Id = Guid.Empty } });
        Denied(a with { Connection = a.Connection! with { Version = 0 } });
        Denied(a with { Limits = a.Limits! with { Version = 0 } });
        Denied(a with { Limits = a.Limits! with { UserId = Guid.CreateVersion7() } });
    }

    [Fact]
    public void A_change_before_retry_or_delivery_invalidates_the_binding_even_if_the_new_scope_is_valid()
    {
        var a = Scope(first, OpenRouterOwner.Organization);
        var binding = Bind(a);
        Assert.True(OpenRouterUsagePolicy.Revalidate(binding, a).IsSuccess);
        foreach (var change in new[]
        {
            a with { OperationAllowed = false },
            a with { ChannelAllowed = false },
            a with { OwnerAllowed = false },
            a with { Actor = a.Actor with { Channel = "whatsapp" } },
            a with { Actor = a.Actor with { PeriodId = Guid.CreateVersion7() } },
            a with { Actor = a.Actor with { UserId = Guid.CreateVersion7() } },
            a with { Allowed = a.Allowed with { Purpose = "assistant.summary" } },
            a with { Allowed = a.Allowed with { Model = "model-b" } },
            a with { Connection = a.Connection! with { Id = Guid.CreateVersion7() } },
            a with { Connection = a.Connection! with { Version = 3 } },
            a with { Connection = null },
            a with { Limits = a.Limits! with { Version = 5 } },
            a with { Limits = a.Limits! with { BudgetAvailable = false } },
            Scope(second, OpenRouterOwner.Organization),
            Scope(first, OpenRouterOwner.Platform),
            Scope(null, OpenRouterOwner.Platform),
        })
            Assert.Equal(AccessErrors.Wrong, OpenRouterUsagePolicy.Revalidate(binding, change).Error);
    }

    [Fact]
    public void Losing_access_after_the_call_discards_the_answer_and_preserves_the_original_account()
    {
        var a = Scope(first, OpenRouterOwner.Organization);
        var b = Scope(second, OpenRouterOwner.Organization);
        var platform = Scope(null, OpenRouterOwner.Platform);
        var provider = new Provider();
        var binding = Bind(a);
        Assert.False(provider.Call(binding, a with { OperationAllowed = false }, a));
        Assert.Empty(provider.Usage);
        Assert.False(provider.Call(binding, a, a with { OperationAllowed = false }));
        Assert.False(provider.Call(binding, a with { Connection = null }, platform));
        Assert.Equal(binding.Account, Assert.Single(provider.Usage));
        Assert.True(provider.Call(Bind(b), b, b));
        Assert.True(provider.Call(Bind(platform), platform, platform));
        Assert.Equal([binding.Account, Bind(b).Account, Bind(platform).Account], provider.Usage);
        Assert.DoesNotContain(first.ToString(), binding.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    private OpenRouterUsageScope Scope(Guid? organization, OpenRouterOwner owner)
    {
        var actor = new OpenRouterUsageActor(organization is null ? platformOperator : user,
            organization is null ? Access.Platform : Access.Business,
            organization, organization is null ? null : Guid.CreateVersion7(), "web");
        return new(actor, new("helpdesk.summary", "model-a", owner), OperationAllowed: true, ChannelAllowed: true,
            OwnerAllowed: true, new(Guid.CreateVersion7(), owner == OpenRouterOwner.Organization ? organization : null, 2, true),
            new(new(organization, owner), actor.UserId, 4, DailyQuotaAvailable: true, BudgetAvailable: true));
    }

    private static OpenRouterUsageBinding Bind(OpenRouterUsageScope scope) =>
        OpenRouterUsagePolicy.Resolve(scope.Allowed, scope).Value;

    private static void Denied(OpenRouterUsageScope scope) =>
        Assert.Equal(AccessErrors.Wrong, OpenRouterUsagePolicy.Resolve(scope.Allowed, scope).Error);

    private sealed class Provider
    {
        public List<OpenRouterUsageAccount> Usage { get; } = [];

        public bool Call(OpenRouterUsageBinding binding, OpenRouterUsageScope before, OpenRouterUsageScope after)
        {
            if (OpenRouterUsagePolicy.Revalidate(binding, before).IsFailure) return false;
            Usage.Add(binding.Account);
            return OpenRouterUsagePolicy.Revalidate(binding, after).IsSuccess;
        }
    }
}
