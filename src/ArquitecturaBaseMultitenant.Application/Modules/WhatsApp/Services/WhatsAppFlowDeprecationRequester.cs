using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Le pide a Meta el retiro de un Flow con el token de un número de su cuenta, fuera de toda transacción (E17, B9). Lo que quedó en duda
/// se consulta antes de repetirlo, y nunca se pide el de un Flow que no es el del vínculo.
/// </summary>
internal sealed partial class WhatsAppFlowDeprecationRequester(
    IWhatsAppChannelReader channels,
    IWhatsAppTokenProtector protector,
    IWhatsAppFlowClient client,
    TimeProvider clock,
    ILogger<WhatsAppFlowDeprecationRequester> logger)
{
    /// <summary>
    /// Lo que puede esperar un turno a Meta, con la consulta, el pedido y el listado de una cuenta grande: menos que su reserva, así
    /// lo que no contestó a tiempo se guarda «Sin confirmar» con el turno vigente.
    /// </summary>
    internal static readonly TimeSpan MetaBudget = TimeSpan.FromSeconds(150);

    internal async Task<WhatsAppFlowDeprecationOutcome> RequestAsync(WhatsAppFlowDeprecationWork work, CancellationToken ct)
    {
        var token = await ResolveTokenAsync(work.WabaId, ct);
        if (token is null)
        {
            LogNoTokenForWaba(logger, work.BindingId);
            return WhatsAppFlowDeprecationOutcome.Rejected;
        }

        using var timeout = new CancellationTokenSource(MetaBudget, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
        try
        {
            // Lo incierto nunca se repite a ciegas: se consulta por id, nombre y WABA, y solo un Flow todavía publicado se vuelve a pedir.
            var check = work.CheckFirst
                ? await client.CheckDeprecationAsync(work.WabaId, work.MetaFlowId, work.FlowName, token, linked.Token)
                : WhatsAppFlowDeprecationCheck.Published;
            return check switch
            {
                WhatsAppFlowDeprecationCheck.Published =>
                    await client.DeprecateAsync(work.WabaId, work.MetaFlowId, work.FlowName, token, linked.Token),
                WhatsAppFlowDeprecationCheck.Deprecated or WhatsAppFlowDeprecationCheck.Missing => WhatsAppFlowDeprecationOutcome.Deprecated,
                // El de una publicación que falló o se descartó sin saber si salió: en borrador nadie lo puede abrir, no hay nada que
                // retirar. Uno que se confirmó publicado no vuelve a borrador: eso es otro Flow, un rechazo.
                WhatsAppFlowDeprecationCheck.Draft when !work.ConfirmedPublished => WhatsAppFlowDeprecationOutcome.Deprecated,
                WhatsAppFlowDeprecationCheck.Uncertain => WhatsAppFlowDeprecationOutcome.Uncertain,
                _ => WhatsAppFlowDeprecationOutcome.Rejected,
            };
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return WhatsAppFlowDeprecationOutcome.Uncertain;
        }
    }

    // El token de un número de esa WABA: el primero que se puede abrir, entre los conectados primero. Un token ilegible, o el de un
    // número que pide reconectarse, no frena la deprecación si otro número de la misma cuenta tiene uno bueno.
    private async Task<string?> ResolveTokenAsync(string wabaId, CancellationToken ct)
    {
        foreach (var number in await channels.ListAccountNumbersAsync(wabaId, ct))
        {
            if (protector.TryUnprotect(number.ChannelId, number.EncryptedToken) is { Length: > 0 } token) return token;
        }

        return null;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "WhatsApp Flow binding {BindingId} has no number with a readable token in its account.")]
    private static partial void LogNoTokenForWaba(ILogger logger, Guid bindingId);
}
