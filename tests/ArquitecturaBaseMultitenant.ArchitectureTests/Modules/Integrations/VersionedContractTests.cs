using System.Reflection;
using ArquitecturaBaseMultitenant.Api.Modules.Integrations.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

public sealed partial class VersionedContractTests
{
    static partial void ContributeIntegrationRevocations(HashSet<MethodInfo> actions)
    {
        actions.Add(typeof(BusinessIntegrationsController).GetMethod(nameof(BusinessIntegrationsController.Revoke))!);
        actions.Add(typeof(PlatformIntegrationsController).GetMethod(nameof(PlatformIntegrationsController.Revoke))!);
    }

    [Fact]
    public void Integration_revocations_require_a_version_and_finish_with_no_content()
    {
        var revocations = new HashSet<MethodInfo>();
        ContributeIntegrationRevocations(revocations);
        Assert.Equal(2, revocations.Count);
        Assert.All(revocations, method =>
        {
            Assert.Equal("{id:guid}/revoke", method.GetCustomAttribute<HttpPostAttribute>()?.Template);
            Assert.True(IsVersionedSave(method));
            Assert.True(CompletesWithoutNewVersion(method));
        });
    }
}
