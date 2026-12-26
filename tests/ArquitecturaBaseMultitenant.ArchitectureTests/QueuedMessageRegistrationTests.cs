using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// Un mensaje nuevo se da de alta en todos sus lugares en el mismo cambio (docs/rules/rabbitmq.md). Si falta en la tabla de trabajos de
/// fondo, nadie sabe que existe. Si falta en el inventario, no vuelve al recuperar una cola perdida; si está de más, se repite algo que
/// pudo haber salido. La ruta de la base la compara <c>MessagingSchemaDriftTests</c>.
/// </summary>
public sealed partial class QueuedMessageRegistrationTests
{
    [Fact]
    public void Every_message_has_its_row_in_the_background_work_table()
    {
        var table = Read("docs", "architecture", "trabajos-de-fondo.md");

        var missing = Definitions().Select(definition => definition.Identity)
            .Where(identity => !table.Contains($"| `{identity}` |", StringComparison.Ordinal))
            .ToArray();

        Assert.Empty(missing);
    }

    [Fact]
    public void The_queue_recovery_script_replays_exactly_what_the_receiver_can_repeat()
    {
        var script = Read("scripts", "despliegue", "recuperar-colas.sql");
        var start = script.IndexOf("lease_expires_at<=statement_timestamp()", StringComparison.Ordinal);
        Assert.True(start >= 0, "recuperar-colas.sql ya no separa los intentos cortados a la mitad.");
        var end = script.IndexOf("FOR UPDATE OF e NOWAIT", start, StringComparison.Ordinal);
        Assert.True(end > start, "recuperar-colas.sql cambió de forma: no se encuentra el final de la lista.");

        Assert.Equal(
            Definitions().Where(CanRepeat).Select(definition => definition.Identity).Order(StringComparer.Ordinal),
            ContractName().Matches(script[start..end]).Select(match => match.Groups[1].Value).Order(StringComparer.Ordinal));
    }

    /// <summary>El criterio de <c>DispatchReceiver.CanRepeat</c>. El borrado de archivos tiene su propia recuperación.</summary>
    private static bool CanRepeat(QueuedMessageDefinition definition) => definition.IsDrainSignal
        || typeof(IOrganizationTurnMessage).IsAssignableFrom(definition.MessageType)
        || definition.OnInterruption is QueuedMessageInterruption.Retry or QueuedMessageInterruption.RetryThenClose;

    private static QueuedMessageDefinition[] Definitions()
    {
        using var provider = QueuedMessageShapeTests.BuildApplicationAndModuleServices().BuildServiceProvider();
        var catalog = new QueuedMessageCatalog(provider.GetServices<IQueuedMessageContributor>());
        Assert.NotEmpty(catalog.All);
        return [.. catalog.All];
    }

    private static string Read(params string[] path) => File.ReadAllText(Path.Combine([SolutionRoot.FullPath, .. path]));

    [GeneratedRegex("'([a-z]+\\.[a-z0-9-]+)'")]
    private static partial Regex ContractName();
}
