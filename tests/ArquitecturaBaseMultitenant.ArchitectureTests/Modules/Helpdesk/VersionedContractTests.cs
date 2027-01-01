using System.Reflection;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Controllers;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>Sumarse y silenciar son acciones puntuales del participante. No editan la versión del pedido.</summary>
public sealed partial class VersionedContractTests
{
    private static readonly MethodInfo Join = typeof(HelpdeskParticipationController)
        .GetMethod(nameof(HelpdeskParticipationController.Join))!;
    private static readonly MethodInfo Mute = typeof(HelpdeskNoticeSettingsController)
        .GetMethod(nameof(HelpdeskNoticeSettingsController.Mute))!;

    static partial void CheckHelpdeskParticipation(MethodInfo method, ProducesResponseTypeAttribute[] success, ref bool accepted)
    {
        // El diálogo se cierra y exige una nueva lectura con requestId para obtener la versión del silencio.
        if (method == Mute)
        {
            accepted = method.GetCustomAttribute<HttpPutAttribute>()?.Template == "requests/{id:guid}/mute"
                && success is [{ StatusCode: StatusCodes.Status204NoContent, Type: var type }] && type == typeof(void);
            return;
        }
        accepted = method == Join && method.GetCustomAttribute<HttpPostAttribute>()?.Template == "requests/{id:guid}/joins"
            && method.IsDefined(typeof(IdempotencyDurableAttribute))
            && method.GetCustomAttribute<IdempotentAttribute>()?.Mode == IdempotencyMode.DurableReference
            && success is [{ StatusCode: StatusCodes.Status202Accepted, Type: var response }]
            && response == typeof(HelpdeskMessageResponse);
    }

    [Fact]
    public void Only_the_mute_action_finishes_without_returning_a_version_of_the_editable_preferences()
    {
        Assert.True(IsVersionedSave(Mute));
        Assert.True(CompletesWithoutNewVersion(Mute));
        var update = typeof(HelpdeskNoticeSettingsController).GetMethod(nameof(HelpdeskNoticeSettingsController.Update))!;
        Assert.True(IsVersionedSave(update));
        Assert.True(AnswersTheNewVersion(update));
        Assert.False(CompletesWithoutNewVersion(update));
        var accepted = false;
        CheckHelpdeskParticipation(Mute, [new ProducesResponseTypeAttribute(typeof(object), 204)], ref accepted);
        Assert.False(accepted);
        CheckHelpdeskParticipation(Mute, [new ProducesResponseTypeAttribute(200)], ref accepted);
        Assert.False(accepted);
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
