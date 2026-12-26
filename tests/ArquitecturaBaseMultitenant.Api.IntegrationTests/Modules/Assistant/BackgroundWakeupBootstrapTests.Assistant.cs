using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>El rescate de los avisos del tope del Asistente, que se deja guardada su vuelta de una hora después.</summary>
public sealed partial class BackgroundWakeupBootstrapTests
{
    [Fact]
    public Task The_budget_notices_look_once_more_an_hour_later_and_not_twice() =>
        AssertKeepsItsOwnLaterSignalAsync<AssistantBudgetSafetyNetParticipant, RecheckAssistantBudgetAlerts>();
}
