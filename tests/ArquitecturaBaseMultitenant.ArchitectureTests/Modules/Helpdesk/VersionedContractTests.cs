using System.Reflection;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Controllers;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>Acciones de Soporte que cierran el diálogo y requieren releer antes de otra decisión.</summary>
public sealed partial class VersionedContractTests
{
    private static readonly MethodInfo Join = typeof(HelpdeskParticipationController)
        .GetMethod(nameof(HelpdeskParticipationController.Join))!;
    private static readonly MethodInfo Mute = typeof(HelpdeskNoticeSettingsController)
        .GetMethod(nameof(HelpdeskNoticeSettingsController.Mute))!;
    private static readonly MethodInfo Intervention = typeof(PlatformHelpdeskInterventionController)
        .GetMethod(nameof(PlatformHelpdeskInterventionController.Apply))!;

    static partial void CheckHelpdeskParticipation(MethodInfo method, ProducesResponseTypeAttribute[] success, ref bool accepted)
    {
        // Al vincular o reanudar se consume la oferta. Otra decisión exige consultar la ficha de nuevo.
        if (method == Intervention)
        {
            accepted = method.GetCustomAttribute<HttpPutAttribute>() is { Template: null }
                && method.DeclaringType?.GetCustomAttribute<RouteAttribute>()?.Template
                    == "api/platform/helpdesk/requests/{id:guid}/intervention"
                && success is [{ StatusCode: StatusCodes.Status204NoContent, Type: var type }] && type == typeof(void);
            return;
        }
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
    public void Intervention_requires_a_version_and_ends_with_only_an_empty_204()
    {
        Assert.True(IsVersionedSave(Intervention));
        Assert.True(CompletesWithoutNewVersion(Intervention));
        var accepted = false;
        CheckHelpdeskParticipation(Intervention, [new ProducesResponseTypeAttribute(typeof(object), 204)], ref accepted);
        Assert.False(accepted);
        CheckHelpdeskParticipation(Intervention, [new ProducesResponseTypeAttribute(200)], ref accepted);
        Assert.False(accepted);
        CheckHelpdeskParticipation(Intervention,
            [new ProducesResponseTypeAttribute(204), new ProducesResponseTypeAttribute(202)], ref accepted);
        Assert.False(accepted);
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
