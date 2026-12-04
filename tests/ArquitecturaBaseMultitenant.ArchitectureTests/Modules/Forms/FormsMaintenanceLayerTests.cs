using System.Reflection;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.ArchitectureTests.Support;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.ArchitectureTests.Modules.Forms;

public sealed class FormsMaintenanceLayerTests
{
    [Fact]
    public void Account_deletion_policy_lives_in_application_and_infrastructure_only_cleans_ef()
    {
        var application = Assembly.Load("ArquitecturaBaseMultitenant.Application");
        var participant = application.GetType("ArquitecturaBaseMultitenant.Application.Modules.Forms.Services.FormsAccountDeletionParticipant");
        Assert.NotNull(participant);
        Assert.False(participant.IsPublic);
        Assert.Contains(typeof(IAccountDeletionParticipant), participant.GetInterfaces());
        Assert.Null(Assembly.Load("ArquitecturaBaseMultitenant.Infrastructure").GetType(
            "ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.FormsAccountDeletionParticipant"));
    }

    [Fact]
    public void Retention_and_deletion_cleanup_adapters_do_not_decide_domain_state_changes()
    {
        var infrastructure = Assembly.Load("ArquitecturaBaseMultitenant.Infrastructure");
        var repository = infrastructure.GetType(
            "ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories.FormsAccountDeletionCleanupRepository");
        Assert.NotNull(repository);
        Assert.False(repository.IsPublic);

        var calls = CallSites.Calls(infrastructure);
        var adapters = new[]
        {
            repository.FullName!,
        };
        var mutationMethods = new[]
        {
            nameof(FormRecord.ForgetRespondent),
            nameof(FormPublication.Fail),
            nameof(FormPublication.Discard),
            nameof(FormPublicationWork.Fail),
            nameof(FormPublicationWork.Complete),
        };
        Assert.DoesNotContain(calls, call => adapters.Contains(call.Owner, StringComparer.Ordinal)
            && mutationMethods.Contains(call.Method, StringComparer.Ordinal)
            && call.DeclaringType.StartsWith("ArquitecturaBaseMultitenant.Domain.Forms.", StringComparison.Ordinal));
    }
}
