using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// Los turnos de descarga de los archivos del chat en la cola <c>whatsapp</c> (ADR 0080), leídos del sobre: en las pruebas
/// la cola no se consume sola, así que cada prueba corre el turno encolado con su id, como lo haría la cola, y con él su
/// marca de turno vigente.
/// </summary>
internal static class ChatMediaTurns
{
    internal const string Identity = "whatsapp.download-chat-media";

    private static readonly OrganizationTurnEnvelopes Envelopes = new("whatsapp", Identity);

    /// <summary>Los turnos encolados de la organización, inmediatos y agendados (en la cola o en los sobres de entrada): el id de su sobre y el del turno.</summary>
    internal static async Task<IReadOnlyList<QueuedTurn>> QueuedAsync(WebApplicationFactory<Program> host, Guid? tenantId,
        CancellationToken ct) =>
        [.. (await Envelopes.QueuedAsync(host, tenantId, ct)).Select(turn => new QueuedTurn(turn.EnvelopeId, turn.Scheduled, turn.TenantId, turn.TurnId))];

    /// <summary>
    /// Corre el turno encolado de la organización como la cola: lo saca y lo consume con su id. Si no hay ninguno en la cola,
    /// corre uno nuevo, como el rescate.
    /// </summary>
    internal static async Task<Result> RunQueuedAsync(WebApplicationFactory<Program> host, Guid tenantId, CancellationToken ct)
    {
        var queued = await QueuedAsync(host, tenantId, ct);
        Assert.True(queued.Count <= 1, "An organization has at most one queued chat media turn.");
        var turn = queued.Count == 1 ? queued[0] : null;
        if (turn is not null) await RemoveAsync(host, turn, ct);
        return await RunAsync(host, new DownloadChatMedia(tenantId, turn?.TurnId ?? Guid.NewGuid()), ct);
    }

    /// <summary>Consume <paramref name="turn"/> en el alcance de su organización, sin pasar por la cola.</summary>
    internal static async Task<Result> RunAsync(WebApplicationFactory<Program> host, DownloadChatMedia turn, CancellationToken ct)
    {
        await using var scope = host.Services.CreateAsyncScope();
        using var enter = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(turn.TenantId!.Value);
        return await scope.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<DownloadChatMedia>>().ConsumeAsync(turn, ct);
    }

    /// <summary>
    /// Saca de la cola los turnos de la organización y suelta sus marcas, como si se hubieran perdido y sus marcas hubieran
    /// vencido.
    /// </summary>
    internal static async Task LoseAsync(WebApplicationFactory<Program> host, Guid tenantId, CancellationToken ct)
    {
        foreach (var turn in await QueuedAsync(host, tenantId, ct))
        {
            await RemoveAsync(host, turn, ct);
            await using var scope = host.Services.CreateAsyncScope();
            using var enter = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            await scope.ServiceProvider.GetRequiredService<IOrganizationTurnQueue>()
                .ReleaseAsync(new DownloadChatMedia(tenantId, turn.TurnId), ct);
        }
    }

    private static Task RemoveAsync(WebApplicationFactory<Program> host, QueuedTurn turn, CancellationToken ct) =>
        Envelopes.RemoveAsync(host, new(turn.EnvelopeId, turn.Scheduled, null, turn.TenantId, turn.TurnId), ct);

    internal sealed record QueuedTurn(Guid EnvelopeId, bool Scheduled, Guid? TenantId, Guid? TurnId);
}
