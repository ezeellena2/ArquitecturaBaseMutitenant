using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

namespace ArquitecturaBaseMultitenant.Application.Services.Messaging;

/// <summary>
/// Lee las vigencias de Plataforma cuando el emisor calcula el vencimiento de una fila nueva.
/// </summary>
internal sealed class OutboxValidityPolicy : IOutboxValidityPolicy
{
    private readonly IPlatformSettingsReader? settings;

    public OutboxValidityPolicy(IPlatformSettingsReader settings) =>
        this.settings = settings ?? throw new ArgumentNullException(nameof(settings));

    private OutboxValidityPolicy() { }

    /// <summary>Los valores iniciales en pruebas unitarias de emisores, sin abrir una base.</summary>
    internal static IOutboxValidityPolicy Default { get; } = new OutboxValidityPolicy();

    public async ValueTask<OutboxValidityPeriods> GetPeriodsAsync(CancellationToken cancellationToken) =>
        settings is null ? OutboxValidityPeriods.Default
            : OutboxValidityPeriods.From(await settings.FindOutboxValidityAsync(cancellationToken));
}
