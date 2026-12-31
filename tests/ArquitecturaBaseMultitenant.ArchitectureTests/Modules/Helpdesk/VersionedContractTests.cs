using System.Reflection;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Controllers;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>Sumarse crea una participación única. La versión protege al pedido sin editarlo.</summary>
public sealed partial class VersionedContractTests
{
    private static readonly MethodInfo Join = typeof(HelpdeskParticipationController)
        .GetMethod(nameof(HelpdeskParticipationController.Join))!;

    static partial void CheckHelpdeskParticipation(MethodInfo method, ProducesResponseTypeAttribute[] success, ref bool accepted)
    {
        accepted = method == Join && method.GetCustomAttribute<HttpPostAttribute>()?.Template == "requests/{id:guid}/joins"
            && method.IsDefined(typeof(IdempotencyDurableAttribute))
            && method.GetCustomAttribute<IdempotentAttribute>()?.Mode == IdempotencyMode.DurableReference
            && success is [{ StatusCode: StatusCodes.Status202Accepted, Type: var response }]
            && response == typeof(HelpdeskMessageResponse);
    }

    [Fact]
    public void Join_requires_the_request_version_and_accepts_only_one_durable_message()
    {
        Assert.True(IsVersionedSave(Join));
        Assert.True(CompletesWithoutNewVersion(Join));
        var accepted = false;
        CheckHelpdeskParticipation(Join, [new ProducesResponseTypeAttribute(typeof(object), 202)], ref accepted);
        Assert.False(accepted);
        CheckHelpdeskParticipation(Join, [new ProducesResponseTypeAttribute(typeof(HelpdeskMessageResponse), 200)], ref accepted);
        Assert.False(accepted);
    }
}
