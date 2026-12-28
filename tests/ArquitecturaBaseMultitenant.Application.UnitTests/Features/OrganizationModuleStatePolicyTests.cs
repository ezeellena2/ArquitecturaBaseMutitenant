using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Domain.Features;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Features;

/// <summary>Qué ve y qué puede pedir una organización con varias vías, oferta retirada o un corte temporal.</summary>
public sealed class OrganizationModuleStatePolicyTests
{
    private static readonly DateTime NowUtc = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly FeatureDefinition Module = new("widgets", FeatureScope.Business, false);
    private static readonly DateOnly LastDay = new(2026, 12, 31);

    [Fact]
    public void On_wins_over_a_rejected_extension_until_the_later_expiry_and_only_offered_modules_can_continue()
    {
        var data = Sample() with
        {
            Grants =
            [
                new(Module.Key, true, TenantFeatureSource.Manual, NowUtc.AddDays(15), 1, LastDay.AddDays(-16)),
                new(Module.Key, true, TenantFeatureSource.Approved, NowUtc.AddDays(31), 1, LastDay),
            ],
            Request = new(Guid.NewGuid(), ModuleRequestState.Rejected, NowUtc, NowUtc.AddDays(1), "Motivo", 2),
        };
        var first = View(data, NowUtc.AddDays(2));
        Assert.Equal(OrganizationModuleState.On, first.State);
        Assert.Equal(LastDay, first.EndsOn);
        Assert.Equal(2, first.Sources.Count);
        Assert.Equal(["request"], first.Can);
        var second = View(data with { Emergency = true, Offered = false }, NowUtc.AddDays(16));
        Assert.False(second.Available);
        Assert.Equal(OrganizationModuleState.On, second.State);
        Assert.Empty(second.Can);
        Assert.Equal(ModuleSource.Request, Assert.Single(second.Sources).Source);
        var ended = View(data, NowUtc.AddDays(31));
        Assert.Equal(OrganizationModuleState.Off, ended.State);
        Assert.Equal(ModuleEndReason.Date, ended.EndedBy);
        Assert.Equal(LastDay, ended.EndedOn);
        Assert.Equal("Motivo", ended.Request!.PublicReason);
    }

    [Fact]
    public void A_manual_cut_is_local_a_recent_rejection_is_visible_and_a_pending_request_can_be_canceled_without_an_offer()
    {
        var cutoff = NowUtc.AddHours(-11);
        var data = Sample() with
        {
            Offered = false,
            Grants = [new(Module.Key, false, TenantFeatureSource.Approved, NowUtc.AddDays(31), 1, LastDay, null, cutoff)],
            Request = new(Guid.NewGuid(), ModuleRequestState.Rejected, cutoff, NowUtc, "Público", 1),
        };
        var row = View(data, NowUtc);
        Assert.Equal(ModuleEndReason.Platform, row.EndedBy);
        Assert.Equal(new DateOnly(2026, 11, 30), row.EndedOn);
        Assert.Equal(OrganizationModuleState.Rejected, row.State);
        Assert.Equal(ModuleRequestErrors.NotAllowed, OrganizationModuleStatePolicy.RequestError(row));
        var pending = data with { Request = data.Request with { State = ModuleRequestState.Pending } };
        Assert.Equal(["cancelRequest"], View(pending, NowUtc).Can);
        Assert.Empty(View(pending, NowUtc, manage: false).Can);
    }

    [Fact]
    public void Unknown_hidden_and_indefinite_are_not_requestable()
    {
        var hidden = Sample() with { Offered = false };
        Assert.Null(OrganizationModuleStatePolicy.Describe(hidden, NowUtc, true, Local));
        var active = Sample() with { Grants = [new(Module.Key, true, TenantFeatureSource.Approved, null, 1)] };
        var row = View(active, NowUtc);
        Assert.Empty(row.Can);
        Assert.Equal(ModuleRequestErrors.AlreadyOn, OrganizationModuleStatePolicy.RequestError(row));
        Assert.Empty(View(Sample(), NowUtc, manage: false).Can);
    }

    private static OrganizationModuleStateRow Sample() => new(Module, "Módulo", "Uso", "Corte", true, false, [], null, "Taller");
    private static DateOnly Local(DateTime instantUtc, string _) => DateOnly.FromDateTime(instantUtc.AddHours(-3));

    private static OrganizationModuleResponse View(OrganizationModuleStateRow data, DateTime instantUtc, bool manage = true) =>
        OrganizationModuleStatePolicy.Describe(data, instantUtc, manage, Local)!;
}
